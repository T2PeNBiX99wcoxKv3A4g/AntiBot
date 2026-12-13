import {useEffect, useState} from "react";
import styled from "styled-components";
import {
    Native,
    ResizeHandles,
    type ThemeMode,
    useTheme,
    useTranslation,
    useWindowCorners
} from "@t2penbix99wcoxkv3a4g/photino-net-utils";
import {getSettings, markNoticeSeen, normalizeTheme} from "./api/settings";
import {type AppInfo, getAppInfo, getUpdateStatus, type UpdateCheck} from "./api/system";
import {AnnouncementDialog, NOTICE_VERSION} from "./components/AnnouncementDialog";
import {Sidebar} from "./components/Sidebar";
import {XIcon} from "./components/Icons";
import {TitleBar} from "./components/TitleBar";
import {ContextMenu} from "./components/ContextMenu";
import {useVrchatLog} from "./hooks/useVrchatLog";
import {useAuth} from "./hooks/useAuth";
import {AccountPage} from "./pages/AccountPage";
import {BatchPage} from "./pages/BatchPage";
import {BotsPage} from "./pages/BotsPage";
import {DebugPage} from "./pages/DebugPage";
import {HomePage} from "./pages/HomePage";
import {InstancePage} from "./pages/InstancePage";
import {LogViewerPage} from "./pages/LogViewerPage";
import {OperationsPage} from "./pages/OperationsPage";
import {RequestsPage} from "./pages/RequestsPage";
import {SettingsPage} from "./pages/SettingsPage";
import {type Page, pageMeta} from "./pages";

export default function App() {
    const t = useTranslation();
    const [page, setPage] = useState<Page>("home");
    const [info, setInfo] = useState<AppInfo | null>(null);
    const [update, setUpdate] = useState<UpdateCheck | null>(null);
    const [authExpired, setAuthExpired] = useState(false);
    const [noticeDismissed, setNoticeDismissed] = useState(false);
    const [pendingSettingsSection, setPendingSettingsSection] = useState<string | null>(null);
    const [theme, setTheme] = useState<ThemeMode>("system");
    // null until the settings answer; an id other than the current notice keeps the dialog closed.
    const [noticeSeen, setNoticeSeen] = useState<string | null>(null);
    // The debug page can ask for the notice again; true shows it whatever the settings say.
    const [noticeOpen, setNoticeOpen] = useState(false);
    const corners = useWindowCorners();
    // The log is only read while its page is on screen: the viewer would otherwise fetch and render
    // thousands of lines on every start, which is the first thing a home page avoids.
    const log = useVrchatLog(page === "logs");
    const {auth, ready} = useAuth();
    const signedIn = auth.state === "loggedIn";
    useTheme(theme);

    // A successful sign-in makes the expiry notice obsolete.
    useEffect(() => {
        if (signedIn) setAuthExpired(false);
    }, [signedIn]);

    // A new sign-in state is a new reason to show the notice, even if the last one was dismissed.
    useEffect(() => setNoticeDismissed(false), [signedIn]);

    useEffect(() => {
        void getAppInfo().then(setInfo, () => setInfo(null));
    }, []);

    // The theme lives in the settings; the host pushes settings.changed after every save.
    useEffect(() => {
        void getSettings().then((settings) => {
            setTheme(normalizeTheme(settings.theme));
            setNoticeSeen(settings.seenNotice ?? "");
        }, () => setNoticeSeen(""));

        return Native.on((message) => {
            if (message.type === "settings.changed")
                setTheme(normalizeTheme((message.data as { theme?: string } | undefined)?.theme));
        });
    }, []);

    // The backend caches the published version, so this normally answers at once.
    useEffect(() => {
        void getUpdateStatus().then(setUpdate, () => undefined);
    }, []);

    // A footer click asks for the settings page and one of its sections in the same action.
    useEffect(() => {
        if (page !== "settings" || !pendingSettingsSection)
            return;

        const frame = window.requestAnimationFrame(() => {
            document.getElementById(pendingSettingsSection)?.scrollIntoView({behavior: "smooth", block: "start"});
            setPendingSettingsSection(null);
        });

        return () => window.cancelAnimationFrame(frame);
    }, [page, pendingSettingsSection]);

    // The host waits for this before pushing events; sending to a web view that is still loading
    // would abort it.
    useEffect(() => {
        const timer = window.setTimeout(() => Native.send({type: "app.ready"}), 200);
        return () => window.clearTimeout(timer);
    }, []);

    // The tray can ask for a page (for example "settings") while the window is hidden.
    useEffect(() => {
        return Native.on((message) => {
            if (message.type === "auth.expired") {
                setAuthExpired(true);
                setPage("account");
                return;
            }

            if (message.type === "app.update" || message.type === "update.checked") {
                setUpdate((message.data as UpdateCheck | undefined) ?? null);
                return;
            }

            if (message.type === "app.resume") {
                // The host holds its pushes until this arrives: the frozen page answers at once, a
                // dropped one has just mounted and is about to report ready.
                window.setTimeout(() => Native.send({type: "app.ready"}), 200);
                return;
            }

            if (message.type !== "app.navigate")
                return;

            const page = (message.data as { page?: Page } | undefined)?.page;
            if (page) setPage(page);
        });
    }, []);

    const {title, subtitle} = pageMeta[page];

    return (
        <Root $rounded={corners}>
            <TitleBar/>

            <Shell>
                <Sidebar debug={info?.debug ?? false} onNavigate={setPage} page={page} status={log.status}/>

                <Main>
                    <Header>
                        <HeaderText className="anim-page-enter" key={page}>
                            <h1 className="page-title">{t(title)}</h1>
                            <p className="page-subtitle">{t(subtitle)}</p>
                        </HeaderText>
                        <HeaderMeta>
                            {!signedIn && !noticeDismissed && (
                                <SignInPill>
                                    <SignInPillText onClick={() => setPage("account")} type="button">
                                        {authExpired
                                            ? t("session_expired_automatic_protection_is_off")
                                            : t("not_signed_in_detection_accuracy_and_automatic_actions_are_unavailable")}
                                    </SignInPillText>
                                    <DismissButton
                                        aria-label={t("dismiss")}
                                        onClick={() => setNoticeDismissed(true)}
                                        title={t("dismiss")}
                                        type="button"
                                    >
                                        <XIcon size={11}/>
                                    </DismissButton>
                                </SignInPill>
                            )}
                        </HeaderMeta>
                    </Header>

                    <Content $flush={page !== "settings"} className="anim-page-enter" key={page}>
                        {page === "home"
                            ? <HomePage debug={info?.debug ?? false} onNavigate={setPage}/>
                            : page === "logs"
                                ? <LogViewerPage log={log}/>
                                : page === "instance"
                                    ? <InstancePage signedIn={signedIn} onSignIn={() => setPage("account")}/>
                                    : page === "batch"
                                        ? <BatchPage signedIn={signedIn} onSignIn={() => setPage("account")}/>
                                        : page === "requests"
                                            ? <RequestsPage signedIn={signedIn} onSignIn={() => setPage("account")}/>
                                            : page === "operations"
                                                ? <OperationsPage/>
                                                : page === "bots"
                                                    ? <BotsPage debug={info?.debug ?? false} signedIn={signedIn}/>
                                                    : page === "account"
                                                        ? <AccountPage initial={auth} ready={ready}
                                                                       expired={authExpired}/>
                                                        : page === "debug"
                                                            ? <DebugPage/>
                                                            : <SettingsPage info={info} onShowNotice={() => setNoticeOpen(true)}/>}
                    </Content>

                    <Footer>
                        <Version>
                            <span className="truncate">
                                {info ? `v${info.version} · ${info.platform}` : t("browser_preview")}
                            </span>
                            {info?.debug && <DebugBadge title={t("debug")}>{t("debug")}</DebugBadge>}
                            {update?.available && (
                                <UpdateDot
                                    aria-label={t("version_version_is_available", {version: update.latest})}
                                    onClick={() => {
                                        setPage("settings");
                                        setPendingSettingsSection("settings-build");
                                    }}
                                    title={t("version_version_is_available", {version: update.latest})}
                                    type="button"
                                />
                            )}
                        </Version>
                    </Footer>
                </Main>
            </Shell>

            <ResizeHandles/>
            <ContextMenu/>

            {(noticeOpen || (noticeSeen !== null && noticeSeen !== NOTICE_VERSION)) && (
                <AnnouncementDialog
                    onClose={() => {
                        setNoticeOpen(false);
                        setNoticeSeen(NOTICE_VERSION);
                        void markNoticeSeen(NOTICE_VERSION).catch(() => undefined);
                    }}
                />
            )}
        </Root>
    );
}

const Root = styled.div<{ $rounded: boolean }>`
    display: flex;
    flex-direction: column;
    height: 100%;
    overflow: hidden;
    background: var(--bg-primary);

    /* An undecorated window gets no frame from the compositor, so the corners are drawn here. */
    border-radius: ${({$rounded}) => ($rounded ? "var(--radius-md)" : "0")};
    box-shadow: ${({$rounded}) => ($rounded ? "inset 0 0 0 1px var(--border-color)" : "none")};
`;

const Shell = styled.div`
    display: flex;
    flex: 1;
    min-height: 0;
    background: radial-gradient(1100px 620px at 18% -10%, rgba(139, 92, 246, 0.12), transparent 60%),
    radial-gradient(900px 500px at 110% 15%, rgba(99, 102, 241, 0.12), transparent 55%),
    var(--bg-primary);
`;

const Main = styled.main`
    display: flex;
    flex-direction: column;
    flex: 1;
    min-width: 0;
`;

const Header = styled.header`
    display: flex;
    align-items: flex-start;
    justify-content: space-between;
    gap: 20px;
    padding: 22px 26px 16px;
    border-bottom: 1px solid var(--border-color);
`;

const HeaderText = styled.div`
    display: flex;
    flex-direction: column;
    gap: 3px;
`;

const HeaderMeta = styled.div`
    display: flex;
    align-items: center;
    gap: 8px;
    padding-top: 4px;
`;

// The shared badge is flat, but this pill sits in the header next to the title, so it keeps an
// outline in its own tone to stay a warning rather than a label.
const SignInPill = styled.div.attrs({className: "badge badge--warning"})`
    gap: 2px;
    padding: 3px 4px 3px 10px;
    border: 1px solid var(--warning-line-hover);
    font-size: 10px;
`;

const SignInPillText = styled.button`
    padding: 2px 0;
    border: 0;
    background: transparent;
    color: inherit;
    font: inherit;
    cursor: pointer;

    &:hover {
        text-decoration: underline;
    }
`;

// Not `.btn--icon`: that button paints its glyph `--text-muted` and hovers into a card fill, while
// this cross belongs to the warning tone of the pill around it.
const DismissButton = styled.button`
    display: flex;
    align-items: center;
    justify-content: center;
    width: 18px;
    height: 18px;
    padding: 0;
    border: 0;
    border-radius: var(--radius-pill);
    background: transparent;
    color: inherit;
    opacity: 0.7;
    cursor: pointer;

    &:hover {
        background: var(--warning-tint-hover);
        opacity: 1;
    }
`;

const Content = styled.div<{ $flush: boolean }>`
    display: flex;
    flex: 1;
    flex-direction: column;
    min-height: 0;
    padding: ${({$flush}) => $flush ? "16px 26px 18px" : "22px 30px 30px"};
    overflow: ${({$flush}) => $flush ? "hidden" : "auto"};
`;

const Footer = styled.footer`
    display: flex;
    justify-content: flex-end;
    gap: 16px;
    padding: 7px 26px;
    border-top: 1px solid var(--border-color);
    font-family: var(--font-mono);
    font-size: 10px;
    color: var(--text-muted);
`;

const Version = styled.span`
    display: inline-flex;
    align-items: center;
    gap: 7px;
    min-width: 0;
`;

/** Marks a build that was compiled with Debug, which is the only one with the debug page. */
const DebugBadge = styled.span.attrs({className: "badge badge--warning badge--caps"})`
    flex-shrink: 0;
`;

/** Shown next to the version only when the published build is newer than this one. */
const UpdateDot = styled.button.attrs({className: "dot dot--active"})`
    padding: 0;
    border: 0;
    cursor: pointer;
    transition: transform 120ms ease;

    &:hover {
        transform: scale(1.25);
    }

    &:focus-visible {
        outline: 2px solid var(--border-color-focus);
        outline-offset: 2px;
    }
`;

import {useEffect, useState} from "react";
import styled from "styled-components";
import {useTranslation} from "@t2penbix99wcoxkv3a4g/photino-net-utils";
import {getSettings, setHomeHiddenPages} from "../api/settings";
import {CheckIcon, PencilIcon} from "../components/Icons";
import {type Page, pageMeta, pageOrder} from "../pages";

interface HomePageProps {
    /** Only a debug build has a card for the debug page. */
    debug: boolean;
    onNavigate: (page: Page) => void;
}

/**
 * The first page: every other page as a card that opens it. Edit mode chooses which cards are
 * kept; the choice is stored in the settings, so it survives an update.
 */
export function HomePage({debug, onNavigate}: HomePageProps) {
    const t = useTranslation();
    const [hidden, setHidden] = useState<string[]>([]);
    const [editing, setEditing] = useState(false);

    useEffect(() => {
        void getSettings().then((settings) => setHidden(settings.homeHiddenPages ?? []), () => undefined);
    }, []);

    const cards = (debug ? [...pageOrder, "debug" as Page] : pageOrder).filter((page) => page !== "home");
    const shown = cards.filter((page) => !hidden.includes(page));

    /** Cards hidden from the home page stay on screen while editing, so they can come back. */
    const toggle = (page: Page) => {
        const next = hidden.includes(page) ? hidden.filter((id) => id !== page) : [...hidden, page];
        setHidden(next);
        void setHomeHiddenPages(next).catch(() => undefined);
    };

    return (
        <Page>
            <Top>
                <Hint>{editing ? t("choose_which_pages_the_home_page_shows") : null}</Hint>

                <Actions>
                    {editing
                        ? <Action onClick={() => setEditing(false)} type="button">{t("done")}</Action>
                        : (
                            <Action onClick={() => setEditing(true)} type="button">
                                <PencilIcon size={13}/>
                                {t("edit")}
                            </Action>
                        )}
                </Actions>
            </Top>

            {shown.length === 0 && !editing
                ? <Empty>{t("no_cards_are_shown_on_the_home_page")}</Empty>
                : (
                    <Grid>
                        {(editing ? cards : shown).map((page) => {
                            const {icon: Icon, title, subtitle} = pageMeta[page];
                            const visible = !hidden.includes(page);

                            return (
                                <Card
                                    $editing={editing}
                                    $hidden={editing && !visible}
                                    aria-pressed={editing ? visible : undefined}
                                    key={page}
                                    onClick={() => editing ? toggle(page) : onNavigate(page)}
                                    type="button"
                                >
                                    <CardIcon><Icon size={19}/></CardIcon>
                                    <CardBody>
                                        <CardTitle>{t(title)}</CardTitle>
                                        <CardDescription>{t(subtitle)}</CardDescription>
                                    </CardBody>
                                    {editing && (
                                        <Marker $on={visible}>{visible && <CheckIcon size={11}/>}</Marker>
                                    )}
                                </Card>
                            );
                        })}
                    </Grid>
                )}
        </Page>
    );
}

const Page = styled.div`
    display: flex;
    flex: 1;
    flex-direction: column;
    gap: 14px;
    width: 100%;
    max-width: 980px;
    min-height: 0;
    padding-bottom: 8px;
`;

const Top = styled.div`
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 16px;
    min-height: 28px;
`;

const Actions = styled.div`
    display: flex;
    align-items: center;
    gap: 8px;
`;

const Action = styled.button`
    display: inline-flex;
    align-items: center;
    gap: 6px;
    padding: 6px 11px;
    border: 1px solid var(--border-color);
    border-radius: var(--radius-sm);
    background: var(--bg-card);
    color: var(--text-secondary);
    font: inherit;
    font-size: 12px;
    cursor: pointer;
    transition: background 120ms ease, color 120ms ease, border-color 120ms ease;

    &:hover {
        border-color: rgba(167, 139, 250, 0.45);
        background: var(--bg-card-hover);
        color: var(--text-primary);
    }

    &:focus-visible {
        outline: 2px solid var(--border-color-focus);
        outline-offset: 2px;
    }
`;

const Hint = styled.p`
    font-size: 11px;
    color: var(--text-muted);
`;

const Grid = styled.div`
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(250px, 1fr));
    gap: 12px;
    align-content: start;
`;

const Card = styled.button<{ $editing: boolean; $hidden: boolean }>`
    position: relative;
    display: flex;
    align-items: flex-start;
    gap: 12px;
    padding: 14px ${({$editing}) => ($editing ? "34px" : "14px")} 14px 14px;
    border: 1px ${({$hidden}) => ($hidden ? "dashed" : "solid")} var(--border-color);
    border-radius: var(--radius-md);
    background: var(--bg-card);
    color: inherit;
    font: inherit;
    text-align: left;
    cursor: pointer;
    opacity: ${({$hidden}) => ($hidden ? 0.45 : 1)};
    transition: transform 140ms cubic-bezier(0.22, 1, 0.36, 1), border-color 120ms ease,
    background 120ms ease, opacity 120ms ease;

    &:hover {
        transform: translateY(-1px);
        border-color: rgba(167, 139, 250, 0.45);
        background: var(--bg-card-hover);
        opacity: 1;
    }

    &:active {
        transform: translateY(0);
    }

    &:focus-visible {
        outline: 2px solid var(--border-color-focus);
        outline-offset: 2px;
    }
`;

const CardIcon = styled.span`
    display: grid;
    place-items: center;
    width: 34px;
    height: 34px;
    flex-shrink: 0;
    border-radius: 9px;
    background: rgba(167, 139, 250, 0.12);
    color: var(--accent-primary);
`;

const CardBody = styled.span`
    display: flex;
    flex-direction: column;
    gap: 3px;
    min-width: 0;
`;

const CardTitle = styled.span`
    font-size: 13px;
    font-weight: 600;
    color: var(--text-primary);
`;

const CardDescription = styled.span`
    display: -webkit-box;
    overflow: hidden;
    font-size: 11.5px;
    line-height: 1.45;
    color: var(--text-secondary);
    -webkit-box-orient: vertical;
    -webkit-line-clamp: 2;
`;

const Marker = styled.span<{ $on: boolean }>`
    position: absolute;
    top: 10px;
    right: 10px;
    display: grid;
    place-items: center;
    width: 16px;
    height: 16px;
    border: 1px solid ${({$on}) => ($on ? "transparent" : "var(--border-color)")};
    border-radius: 50%;
    background: ${({$on}) => ($on ? "var(--accent-primary)" : "transparent")};
    color: #fff;
`;

const Empty = styled.div`
    display: grid;
    place-items: center;
    padding: 34px 20px;
    border: 1px dashed var(--border-color);
    border-radius: var(--radius-md);
    font-size: 12px;
    color: var(--text-muted);
`;

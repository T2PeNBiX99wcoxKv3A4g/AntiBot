import {useEffect, useRef, useState} from "react";
import styled from "styled-components";
import {type Translate, useLocale, useTranslation} from "@t2penbix99wcoxkv3a4g/photino-net-utils";
import {addTestBot, type BotEntry, exportBots, getBots, onBotsChanged, removeBot} from "../api/bots";
import type {InstanceUser, ThreatReason} from "../api/instance";
import {TrashIcon} from "../components/Icons";
import {platformLabel, PlayerDialog} from "./InstancePage";

/** Every account AntiBot has called a bot, one row per user id. */
export function BotsPage({signedIn, debug}: { signedIn: boolean; debug: boolean }) {
    const t = useTranslation();
    const locale = useLocale();
    const [bots, setBots] = useState<BotEntry[]>([]);
    const [editing, setEditing] = useState(false);
    const [selected, setSelected] = useState<InstanceUser | null>(null);
    const [busy, setBusy] = useState(false);
    const [notice, setNotice] = useState<{ ok: boolean; text: string } | null>(null);
    const received = useRef(false);

    useEffect(() => {
        let cancelled = false;

        const unsubscribe = onBotsChanged((next) => {
            if (cancelled) return;

            received.current = true;
            setBots(next);
        });

        void getBots().then((next) => {
            if (!cancelled && !received.current) setBots(next);
        }, () => {
            // The host failed to answer; the empty state already covers it.
        });

        return () => {
            cancelled = true;
            unsubscribe();
        };
    }, []);

    const runExport = (format: "json" | "csv") => {
        setBusy(true);
        setNotice(null);

        void exportBots(format).then((result) => {
            setNotice({
                ok: result.saved,
                text: result.saved
                    ? t("exported_count_bots_to_path", {count: result.count, path: result.path ?? ""})
                    : t("error.bots_export"),
            });
        }, (reason) => {
            setNotice({ok: false, text: reason instanceof Error ? reason.message : String(reason)});
        }).finally(() => {
            setBusy(false);
            window.setTimeout(() => setNotice(null), 6000);
        });
    };

    const remove = (bot: BotEntry) => {
        setBots((current) => current.filter((item) => item.userId !== bot.userId));

        void removeBot(bot.userId).then(() => undefined, () => {
            // The host refused; put the row back from the source of truth.
            void getBots().then(setBots, () => undefined);
        });
    };

    const add = () => {
        setNotice(null);

        void addTestBot().catch((reason) => {
            setNotice({ok: false, text: reason instanceof Error ? reason.message : String(reason)});
        });
    };

    return (
        <div className="page">
            <Card>
                <div className="card-head">
                    <div>
                        <h2>{t("bot_list")}</h2>
                        <p>{t("every_account_anti_bot_has_detected_as_a_bot_newest_first_and_repeats_are_merged")}</p>
                        {!signedIn && (
                            <Hint>
                                {t("bots_are_found_from_the_name_avatar_and_profile_while_signed_out_only_the_log_based_checks_run")}
                            </Hint>
                        )}
                    </div>
                    <HeadActions>
                        {debug && (
                            <DebugButton onClick={add} type="button">
                                {t("add_test_bot")}
                            </DebugButton>
                        )}
                        <Count>{t("count_bot_s", {count: bots.length})}</Count>
                        <ActionButton
                            disabled={bots.length === 0 || busy}
                            onClick={() => runExport("json")}
                            type="button"
                        >
                            {t("export_as_json")}
                        </ActionButton>
                        <ActionButton
                            disabled={bots.length === 0 || busy}
                            onClick={() => runExport("csv")}
                            type="button"
                        >
                            {t("export_as_csv")}
                        </ActionButton>
                        <EditButton $editing={editing} onClick={() => setEditing((value) => !value)} type="button">
                            {editing ? t("done") : t("edit")}
                        </EditButton>
                    </HeadActions>
                </div>

                {editing && (
                    <EditHint>{t("edit_mode_is_on")}</EditHint>
                )}

                {notice && <Notice $ok={notice.ok}>{notice.text}</Notice>}

                <ListHeader $editing={editing}>
                    <span/>
                    <span>{t("user")}</span>
                    <span>{t("threat")}</span>
                    <span>{t("trust")}</span>
                    <span>{t("platform")}</span>
                    <span>{t("last_seen")}</span>
                    <span>{t("times_seen")}</span>
                    {editing && <span/>}
                </ListHeader>

                <div className="scroll-y">
                    {bots.length === 0 ? (
                        <p className="empty empty--compact">{t("no_bots_detected_yet")}</p>
                    ) : bots.map((bot) => (
                        <Item
                            $editing={editing}
                            data-user-id={bot.userId}
                            key={bot.userId}
                            onClick={() => {
                                if (!editing) setSelected(asUser(bot));
                            }}
                        >
                            <AvatarCell>
                                {bot.avatarUrl
                                    ? <Avatar $src={bot.avatarUrl}/>
                                    : <Avatar>{bot.displayName.slice(0, 1)}</Avatar>}
                            </AvatarCell>
                            <Name>
                                <NameText title={bot.dateJoined
                                    ? t("joined_vr_chat_date", {date: bot.dateJoined})
                                    : undefined}>
                                    {bot.displayName || t("unknown_user")}
                                </NameText>
                                <Reasons title={`${t("reasons")}: ${reasonTooltip(bot.reasons, t)}`}>
                                    {reasonSummary(bot.reasons, t)}
                                </Reasons>
                            </Name>
                            <Threat $score={bot.threat}>{bot.threat}</Threat>
                            <Cell>{bot.trust || "—"}</Cell>
                            <Cell>{platformLabel(bot.platform, t)}</Cell>
                            <Cell title={`${t("first_seen")}: ${formatTime(bot.firstSeen, locale)}`}>
                                {formatTime(bot.lastSeen, locale)}
                            </Cell>
                            <Cell>{bot.sightings}</Cell>
                            {editing && (
                                <RemoveButton
                                    onClick={(event) => {
                                        event.stopPropagation();
                                        remove(bot);
                                    }}
                                    title={t("remove")}
                                    type="button"
                                >
                                    <TrashIcon size={12}/>
                                    {t("remove")}
                                </RemoveButton>
                            )}
                        </Item>
                    ))}
                </div>
            </Card>

            {selected && <PlayerDialog user={selected} now={Date.now()} onClose={() => setSelected(null)}/>}
        </div>
    );
}

/** The bot list needs only the fields the player panel reads. */
function asUser(bot: BotEntry): InstanceUser {
    return {
        userId: bot.userId,
        name: bot.displayName,
        local: false,
        joinedAt: "",
        avatarUrl: bot.avatarUrl,
        iconUrl: bot.avatarUrl,
        trust: bot.trust,
        platform: bot.platform,
        dateJoined: bot.dateJoined,
        threat: bot.threat,
        threatReasons: bot.reasons,
        profileLoaded: true,
        avatarLoaded: true,
    };
}

function reasonTooltip(reasons: ThreatReason[], t: Translate): string {
    return reasons.map((reason) => `${reasonText(reason, t)} ${reason.weight > 0 ? "+" : ""}${reason.weight}`)
        .join(" · ");
}

function reasonSummary(reasons: ThreatReason[], t: Translate): string {
    return reasons.map((reason) => t(reason.text, reason.detail ? {
        days: reason.detail,
        years: Math.floor(Number(reason.detail) / 365),
    } : undefined)).join(" · ");
}

function reasonText(reason: ThreatReason, t: Translate): string {
    return t(reason.text, reason.detail ? {
        days: reason.detail,
        years: Math.floor(Number(reason.detail) / 365),
    } : undefined);
}

function formatTime(at: number, locale: string): string {
    return new Date(at).toLocaleString(locale, {
        year: "numeric",
        month: "short",
        day: "numeric",
        hour: "2-digit",
        minute: "2-digit",
    });
}

const Card = styled.div.attrs({className: "card card--static"})`
    display: flex;
    flex: 1;
    flex-direction: column;
    min-height: 0;
    padding: 0;
`;

/** The signed-out line follows the card head's subtitle, so it has to win over that rule. */
const Hint = styled.p`
    margin-top: 5px !important;
    color: var(--text-muted) !important;
`;

const HeadActions = styled.div`
    display: flex;
    align-items: center;
    gap: 8px;
    flex-shrink: 0;
`;

const Count = styled.span.attrs({className: "caption caption--mono"})`
    flex-shrink: 0;
    font-size: 9.5px;
`;

const DebugButton = styled.button`
    padding: 5px 9px;
    border: 1px dashed var(--warning-line-strong);
    border-radius: var(--radius-sm);
    background: var(--warning-tint-strong);
    color: var(--warning);
    font: inherit;
    font-size: 10px;
    white-space: nowrap;
    cursor: pointer;

    &:hover {
        background: var(--warning-tint-hover);
    }
`;

const ActionButton = styled.button.attrs({className: "btn btn--ghost"})`
    padding: 5px 9px;
    font-size: 10px;
`;

/** The edit toggle turns destructive while it is on, because it exposes the remove buttons. */
const EditButton = styled.button.attrs<{ $editing: boolean }>((props) => ({
    className: props.$editing ? "btn btn--danger is-armed" : "btn btn--ghost",
}))`
    padding: 5px 10px;
    font-size: 10px;
`;

const EditHint = styled.p`
    margin: 0;
    padding: 7px 16px;
    border-bottom: 1px solid var(--border-color);
    font-size: 10px;
    color: var(--danger);
`;

const Notice = styled.div.attrs<{ $ok: boolean }>((props) => ({
    className: props.$ok ? "banner banner--success" : "banner banner--danger",
}))`
    margin: 10px 16px 0;
    padding: 8px 12px;
    border-radius: var(--radius-sm);
`;

const ListHeader = styled.div<{ $editing: boolean }>`
    display: grid;
    grid-template-columns: ${({$editing}) => $editing
            ? "32px minmax(0, 1.4fr) 56px 92px 96px 138px 64px 92px"
            : "32px minmax(0, 1.4fr) 56px 92px 96px 138px 64px"};
    gap: 10px;
    align-items: center;
    padding: 7px 16px;
    border-bottom: 1px solid var(--border-color);
    font-size: 9.5px;
    color: var(--text-muted);
`;

const Item = styled.div<{ $editing: boolean }>`
    display: grid;
    grid-template-columns: ${({$editing}) => $editing
            ? "32px minmax(0, 1.4fr) 56px 92px 96px 138px 64px 92px"
            : "32px minmax(0, 1.4fr) 56px 92px 96px 138px 64px"};
    gap: 10px;
    align-items: center;
    padding: 8px 16px;
    border-bottom: 1px solid var(--border-color);
    cursor: ${({$editing}) => $editing ? "default" : "pointer"};

    &:last-child {
        border-bottom: 0;
    }

    &:hover {
        background: ${({$editing}) => $editing ? "transparent" : "var(--accent-faint)"};
    }
`;

const AvatarCell = styled.span`
    display: flex;
    align-items: center;
    justify-content: center;
`;

/** No shared avatar size is 28px, so the shape is shared and the size is this row's. */
const Avatar = styled.span.attrs<{ $src?: string }>(() => ({className: "avatar"}))`
    width: 28px;
    height: 28px;
    font-size: 11px;
    background-image: ${({$src}) => $src ? `url("${$src}")` : "none"};
`;

const Name = styled.span`
    display: flex;
    flex-direction: column;
    gap: 2px;
    min-width: 0;
`;

const NameText = styled.span.attrs({className: "truncate"})`
    font-size: 11.5px;
`;

const Reasons = styled.span.attrs({className: "truncate"})`
    font-size: 9.5px;
    color: var(--text-muted);
`;

const Threat = styled.span.attrs<{ $score: number }>((props) => ({
    className: props.$score >= 100 ? "badge badge--danger" : "badge badge--warning",
}))`
    justify-self: start;
`;

const Cell = styled.span.attrs({className: "truncate"})`
    font-size: 10px;
    color: var(--text-secondary);
`;

const RemoveButton = styled.button.attrs({className: "btn btn--danger"})`
    gap: 4px;
    padding: 3px 7px;
    font-size: 9.5px;
`;

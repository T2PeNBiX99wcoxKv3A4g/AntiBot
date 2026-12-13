import {useEffect, useRef, useState} from "react";
import styled from "styled-components";
import type {LocalizationKey} from "@t2penbix99wcoxkv3a4g/photino-net-utils";
import {useLocale, useTranslation} from "@t2penbix99wcoxkv3a4g/photino-net-utils";
import {
    clearOperations,
    getOperations,
    onOperationsChanged,
    type OperationEntry,
    undoOperation
} from "../api/operations";
import {describeUser, type InstanceUser} from "../api/instance";
import {openUrl} from "../api/system";
import {ExternalIcon} from "../components/Icons";
import {PlayerDialog} from "./InstancePage";

/** Every automatic action AntiBot took, newest first. */
export function OperationsPage() {
    const t = useTranslation();
    const locale = useLocale();
    const [entries, setEntries] = useState<OperationEntry[]>([]);
    const [selected, setSelected] = useState<InstanceUser | null>(null);
    const [confirming, setConfirming] = useState(false);
    const [undoing, setUndoing] = useState<number | null>(null);
    const [notice, setNotice] = useState<{ ok: boolean; text: string } | null>(null);
    const received = useRef(false);

    useEffect(() => {
        let cancelled = false;

        const unsubscribe = onOperationsChanged((next) => {
            if (cancelled) return;

            received.current = true;
            setEntries(next);
        });

        void getOperations().then((next) => {
            if (!cancelled && !received.current) setEntries(next);
        }, () => {
            // The host failed to answer; the empty state already covers it.
        });

        return () => {
            cancelled = true;
            unsubscribe();
        };
    }, []);

    const clear = () => {
        if (!confirming) {
            setConfirming(true);
            return;
        }

        setConfirming(false);
        void clearOperations().then(() => setEntries([]), () => {
            // The host failed to answer; the next snapshot will show the real state.
        });
    };

    const openUser = (entry: OperationEntry) => {
        if (entry.userId.length === 0) return;

        void describeUser(entry.userId, entry.displayName).then(setSelected, () => {
            // The host failed to answer; the row still shows the stored name.
        });
    };

    const undo = (entry: OperationEntry) => {
        setUndoing(entry.id);

        void undoOperation(entry.id).then((result) => {
            setNotice({ok: result.ok, text: result.message});
        }, () => {
            setNotice({ok: false, text: t("the_host_did_not_answer")});
        }).finally(() => {
            setUndoing(null);
            window.setTimeout(() => setNotice(null), 6000);
        });
    };

    return (
        <div className="page">
            <Card>
                <div className="card-head">
                    <div>
                        <h2>{t("operation_history")}</h2>
                        <p>{t("every_block_chat_box_mute_and_avatar_interaction_change_as_it_happened")}</p>
                    </div>
                    <HeadActions>
                        <Count>{t("count_action_s", {count: entries.length})}</Count>
                        <ClearButton
                            $confirming={confirming}
                            disabled={entries.length === 0}
                            onBlur={() => setConfirming(false)}
                            onClick={clear}
                            type="button"
                        >
                            {confirming ? t("confirm_clear") : t("clear_history")}
                        </ClearButton>
                    </HeadActions>
                </div>

                {notice && <Notice $ok={notice.ok}>{notice.text}</Notice>}

                <div className="scroll-y">
                    {entries.length === 0 ? (
                        <p className="empty empty--compact">{t("anti_bot_has_not_taken_an_automatic_action_yet")}</p>
                    ) : entries.map((entry) => (
                        <Item data-user-id={entry.userId || undefined} key={entry.id} onClick={() => openUser(entry)}>
                            <Avatar $src={entry.avatarUrl}/>
                            <Time>{formatTime(entry.at, locale)}</Time>
                            <Kind $kind={entry.kind}>{t(kindKey(entry.kind))}</Kind>
                            <Who>{entry.displayName || t("unknown_user")}</Who>
                            <Detail title={entry.detail}>{entry.detail}</Detail>
                            <Actions>
                                {canUndo(entry) && (
                                    <UndoButton
                                        disabled={undoing === entry.id}
                                        onClick={(event) => {
                                            event.stopPropagation();
                                            undo(entry);
                                        }}
                                        type="button"
                                    >
                                        {undoing === entry.id ? t("undoing") : t("undo")}
                                    </UndoButton>
                                )}
                                <ProfileButton
                                    disabled={entry.userId.length === 0}
                                    onClick={(event) => {
                                        event.stopPropagation();
                                        void openUrl(`https://vrchat.com/home/user/${entry.userId}`);
                                    }}
                                    title={t("open_the_vr_chat_profile")}
                                    type="button"
                                >
                                    <ExternalIcon size={11}/>
                                    {t("profile")}
                                </ProfileButton>
                            </Actions>
                        </Item>
                    ))}
                </div>
            </Card>

            {selected && <PlayerDialog user={selected} now={Date.now()} onClose={() => setSelected(null)}/>}
        </div>
    );
}

function formatTime(at: number, locale: string): string {
    return new Date(at).toLocaleString(locale, {
        year: "numeric",
        month: "short",
        day: "numeric",
        hour: "2-digit",
        minute: "2-digit",
        second: "2-digit",
    });
}

/** The English label is also the translation key. */
function kindKey(kind: string): LocalizationKey {
    switch (kind) {
        case "block":
            return "blocked";
        case "avatarInteractionOff":
            return "avatar_interactions_off";
        case "chatBoxHidden":
            return "chat_box_hidden";
        case "report":
            return "reported";
        case "closeVrchat":
            return "closed_vr_chat";
        case "safeMode":
            return "safe_mode_on";
        case "switchedAvatar":
            return "switched_avatar";
        case "returnHome":
            return "returned_home";
        case "rejectRequest":
            return "request_rejected";
        case "undoReject":
            return "rejection_undone";
        case "unblock":
            return "unblocked";
        case "avatarInteractionOn":
            return "avatar_interactions_on";
        case "chatBoxShown":
            return "chat_box_shown";
        default:
            return kind as LocalizationKey;
    }
}

function canUndo(entry: OperationEntry): boolean {
    if (entry.undone) return false;

    return entry.kind === "block" || entry.kind === "avatarInteractionOff" || entry.kind === "chatBoxHidden";
}

/** Undo/restore actions are good news; keep the automatic actions themselves red. */
function kindColor(kind: string): string {
    switch (kind) {
        case "unblock":
        case "avatarInteractionOn":
        case "chatBoxShown":
        case "undoReject":
            return "var(--success)";
        default:
            return "var(--danger)";
    }
}

const Card = styled.div.attrs({className: "card card--static"})`
    display: flex;
    flex: 1;
    flex-direction: column;
    min-height: 0;
    padding: 0;
`;

const Count = styled.span.attrs({className: "caption caption--mono"})`
    flex-shrink: 0;
    font-size: 9.5px;
`;

const HeadActions = styled.div`
    display: flex;
    align-items: center;
    gap: 12px;
    flex-shrink: 0;
`;

/** Clearing everything is destructive, so the first press only arms it. */
const ClearButton = styled.button.attrs<{ $confirming: boolean }>((props) => ({
    className: props.$confirming ? "btn btn--danger is-armed" : "btn btn--ghost",
}))`
    padding: 5px 10px;
    font-size: 10px;
`;

const Notice = styled.div.attrs<{ $ok: boolean }>((props) => ({
    className: props.$ok ? "banner banner--success" : "banner banner--danger",
}))`
    margin: 10px 16px 0;
    padding: 8px 12px;
    border-radius: var(--radius-sm);
`;

const Item = styled.div`
    display: grid;
    grid-template-columns: 26px 160px 140px minmax(0, 150px) minmax(0, 1fr) 150px;
    gap: 12px;
    align-items: center;
    padding: 8px 16px;
    border-bottom: 1px solid var(--border-color);
    cursor: pointer;

    &:last-child {
        border-bottom: 0;
    }

    &:hover {
        background: var(--accent-faint);
    }
`;

const Avatar = styled.span.attrs<{ $src?: string }>(() => ({className: "avatar avatar--sm"}))`
    background-image: ${({$src}) => $src ? `url("${$src}")` : "none"};
`;

const Time = styled.span.attrs({className: "caption caption--mono"})`
    font-size: 9.5px;
    white-space: nowrap;
`;

const Kind = styled.span<{ $kind: string }>`
    font-size: 10.5px;
    color: ${({$kind}) => kindColor($kind)};
    white-space: nowrap;
`;

const Who = styled.span.attrs({className: "truncate"})`
    font-size: 11.5px;
`;

const Detail = styled.span.attrs({className: "caption caption--mono truncate"})`
    font-size: 9.5px;
`;

const Actions = styled.div`
    display: flex;
    justify-content: flex-end;
    gap: 6px;
`;

const UndoButton = styled.button.attrs({className: "btn btn--danger"})`
    padding: 3px 8px;
    font-size: 9.5px;
`;

const ProfileButton = styled.button.attrs({className: "btn btn--ghost"})`
    gap: 5px;
    padding: 3px 7px;
    font-size: 9.5px;
`;

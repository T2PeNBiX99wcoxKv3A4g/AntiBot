import {useEffect, useRef, useState} from "react";
import styled from "styled-components";
import {type Translate, useLocale, useTranslation} from "@t2penbix99wcoxkv3a4g/photino-net-utils";
import {
    clearFriendRequests,
    type FriendRequest,
    getFriendRequests,
    onFriendRequestsChanged,
    undoFriendRequest
} from "../api/friendRequests";
import type {InstanceUser} from "../api/instance";
import {PlayerDialog, userGridColumns, UserRow} from "./InstancePage";

/** Every friend request AntiBot has recorded, newest first, kept as history. */
export function RequestsPage({signedIn, onSignIn}: { signedIn: boolean; onSignIn: () => void }) {
    const t = useTranslation();
    const locale = useLocale();
    const [requests, setRequests] = useState<FriendRequest[]>([]);
    const [selected, setSelected] = useState<InstanceUser | null>(null);
    const [confirming, setConfirming] = useState(false);
    const received = useRef(false);

    useEffect(() => {
        let cancelled = false;

        const unsubscribe = onFriendRequestsChanged((next) => {
            if (cancelled) return;

            received.current = true;
            setRequests(next);
        });

        void getFriendRequests().then((next) => {
            if (!cancelled && !received.current) setRequests(next);
        }, () => {
            // The host failed to answer; the empty state already covers it.
        });

        return () => {
            cancelled = true;
            unsubscribe();
        };
    }, []);

    const pending = requests.filter((request) => request.active).length;

    const clear = () => {
        if (!confirming) {
            setConfirming(true);
            return;
        }

        setConfirming(false);
        void clearFriendRequests().then(() => setRequests([]), () => {
            // The host failed to answer; the next snapshot will show the real state.
        });
    };

    const undo = (request: FriendRequest) => {
        void undoFriendRequest(request.id);
    };

    return (
        <div className="page">
            {!signedIn && (
                <div className="banner banner--warning">
                    <div className="banner__text">
                        <strong>{t("not_signed_in")}</strong>
                        <span>{t("sign_in_to_record_the_friend_requests_vr_chat_receives")}</span>
                    </div>
                    <button className="banner__action" onClick={onSignIn} type="button">{t("sign_in")}</button>
                </div>
            )}

            <Card>
                <div className="card-head">
                    <div>
                        <h2>{t("friend_requests")}</h2>
                        <p>
                            {requests.length === 0
                                ? t("every_incoming_request_is_recorded_here_with_the_sender_s_profile")
                                : t("count_recorded_pending_still_pending", {
                                    count: requests.length,
                                    pending,
                                })}
                        </p>
                    </div>
                    <CardActions>
                        <Legend>{t("faded_rows_are_no_longer_pending")}</Legend>
                        <button
                            className={`btn btn--sm ${confirming ? "btn--danger is-armed" : "btn--ghost"}`}
                            disabled={requests.length === 0}
                            onBlur={() => setConfirming(false)}
                            onClick={clear}
                            type="button"
                        >
                            {confirming ? t("confirm_clear") : t("clear_history")}
                        </button>
                    </CardActions>
                </div>

                <ListHeader>
                    <span/>
                    <span>{t("user")}</span>
                    <span>{t("trust")}</span>
                    <span>{t("pronouns")}</span>
                    <span>{t("status")}</span>
                    <span>{t("platform")}</span>
                    <span>{t("received")}</span>
                </ListHeader>

                <div className="scroll-y">
                    {requests.length === 0 ? (
                        <p className="empty empty--compact">{t("no_friend_requests_recorded_yet")}</p>
                    ) : groupByDay(requests, t, locale).map((group) => (
                        <section key={group.day}>
                            <Day>{group.day}</Day>
                            {group.items.map((request) => (
                                <UserRow
                                    badge={request.rejected
                                        ? <span className="badge badge--danger">{t("rejected")}</span>
                                        : undefined}
                                    dim={!request.active}
                                    key={request.id}
                                    now={request.firstSeen}
                                    onSelect={setSelected}
                                    timeLabel={timeLabel(request.firstSeen, locale)}
                                    trailing={request.rejected ? (
                                        <button
                                            className="btn btn--ghost btn--xs"
                                            onClick={(event) => {
                                                event.stopPropagation();
                                                undo(request);
                                            }}
                                            type="button"
                                        >
                                            {t("undo")}
                                        </button>
                                    ) : undefined}
                                    user={request.user}
                                />
                            ))}
                        </section>
                    ))}
                </div>
            </Card>

            {selected && <PlayerDialog user={selected} now={Date.now()} onClose={() => setSelected(null)}/>}
        </div>
    );
}

function groupByDay(requests: FriendRequest[],
                    t: Translate,
                    locale: string): { day: string; items: FriendRequest[] }[] {
    const groups = new Map<string, FriendRequest[]>();

    for (const request of requests) {
        const day = dayLabel(request.firstSeen, t, locale);
        const items = groups.get(day) ?? [];
        items.push(request);
        groups.set(day, items);
    }

    return [...groups].map(([day, items]) => ({day, items}));
}

function dayLabel(ms: number,
                  t: Translate,
                  locale: string): string {
    const date = new Date(ms);

    return date.toDateString() === new Date().toDateString()
        ? t("today")
        : date.toLocaleDateString(locale, {year: "numeric", month: "short", day: "numeric"});
}

function timeLabel(ms: number, locale: string): string {
    return new Date(ms).toLocaleTimeString(locale, {hour: "2-digit", minute: "2-digit"});
}

const Card = styled.div.attrs({className: "card card--flush card--static"})`
    display: flex;
    flex: 1;
    flex-direction: column;
    min-height: 0;
`;

const CardActions = styled.div`
    display: flex;
    align-items: center;
    gap: 10px;
    flex-shrink: 0;
`;

const Legend = styled.span`
    flex-shrink: 0;
    font-family: var(--font-mono);
    font-size: 9.5px;
    color: var(--text-muted);
`;

const ListHeader = styled.div.attrs({className: "list-head"})`
    display: grid;
    grid-template-columns: ${userGridColumns(true)};
    gap: 8px;
    padding: 8px 16px;
    border-bottom: 1px solid var(--border-color);

    span:nth-last-child(2) {
        text-align: center;
    }

    span:last-child {
        text-align: right;
    }
`;

const Day = styled.h3`
    position: sticky;
    top: 0;
    z-index: 1;
    padding: 6px 16px;
    border-bottom: 1px solid var(--border-color);
    background: var(--bg-secondary);
    color: var(--text-muted);
    font-family: var(--font-mono);
    font-size: 9.5px;
    font-weight: 600;
    letter-spacing: 0.08em;
    text-transform: uppercase;
`;

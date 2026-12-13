import {useEffect, useState} from "react";
import styled from "styled-components";
import type {LocalizationKey} from "@t2penbix99wcoxkv3a4g/photino-net-utils";
import {useTranslation} from "@t2penbix99wcoxkv3a4g/photino-net-utils";
import {
    addBatchToBotList,
    type BatchFinished,
    getBatchState,
    onBatchFinished,
    onBatchProgress,
    parseLinks,
    startBatch,
    stopBatch,
} from "../api/batch";
import type {InstanceUser} from "../api/instance";
import {AlertIcon, BatchIcon} from "../components/Icons";
import {PlayerDialog, userGridColumns, UserRow} from "./InstancePage";

/** Apply the configured moderation actions to a pasted list of VRChat links. */
export function BatchPage({signedIn, onSignIn}: { signedIn: boolean; onSignIn: () => void }) {
    const t = useTranslation();
    const [text, setText] = useState("");
    const [users, setUsers] = useState<InstanceUser[]>([]);
    const [invalid, setInvalid] = useState<string[]>([]);
    const [error, setError] = useState("");
    const [parsing, setParsing] = useState(false);
    const [adding, setAdding] = useState(false);
    const [stopping, setStopping] = useState(false);
    const [notice, setNotice] = useState("");
    const [running, setRunning] = useState(false);
    const [done, setDone] = useState(0);
    const [total, setTotal] = useState(0);
    const [failed, setFailed] = useState(0);
    const [actions, setActions] = useState<LocalizationKey[]>([]);
    const [finished, setFinished] = useState<BatchFinished | null>(null);
    const [selected, setSelected] = useState<InstanceUser | null>(null);
    const now = Date.now();

    useEffect(() => {
        let cancelled = false;

        void getBatchState().then((state) => {
            if (cancelled) return;

            setRunning(state.running);
            setDone(state.done);
            setTotal(state.total);
            setFailed(state.failed);
            setActions(state.actions ?? []);

            if (!state.running && state.total > 0)
                setFinished({
                    cancelled: state.cancelled,
                    done: state.done,
                    total: state.total,
                    failed: state.failed,
                    error: state.error,
                    outcomes: state.outcomes ?? [],
                });
        }, () => {
            // The host failed to answer; the page still works from the events.
        });

        const offProgress = onBatchProgress((progress) => {
            setRunning(progress.running);
            setDone(progress.done);
            setTotal(progress.total);
            setFailed(progress.failed);
        });

        const offFinished = onBatchFinished((result) => {
            setRunning(false);
            setStopping(false);
            setDone(result.done);
            setTotal(result.total);
            setFailed(result.failed);
            setFinished(result);
        });

        return () => {
            cancelled = true;
            offProgress();
            offFinished();
        };
    }, []);

    const parse = async () => {
        setParsing(true);
        setError("");
        setNotice("");
        setFinished(null);
        setUsers([]);
        setInvalid([]);
        setDone(0);
        setTotal(0);
        setFailed(0);
        setActions([]);

        try {
            const preview = await parseLinks(text);
            setUsers(preview.users);
            setInvalid(preview.invalid);

            if (preview.error)
                setError(preview.error);
            else if (preview.users.length === 0)
                setError(t("no_valid_user_links_were_found"));
        } catch (reason) {
            setError(reason instanceof Error ? reason.message : String(reason));
        } finally {
            setParsing(false);
        }
    };

    const run = async () => {
        setError("");
        setNotice("");
        setFinished(null);

        try {
            const start = await startBatch(users.map((user) => user.userId));

            if (!start.started) {
                setError(start.error ?? "");
                return;
            }

            setRunning(true);
            setDone(0);
            setTotal(start.total);
            setFailed(0);
            setActions(start.actions ?? []);
        } catch (reason) {
            setError(reason instanceof Error ? reason.message : String(reason));
        }
    };

    const stop = async () => {
        setStopping(true);

        try {
            await stopBatch();
        } catch (reason) {
            setError(reason instanceof Error ? reason.message : String(reason));
            setStopping(false);
        }
    };

    const add = async () => {
        setAdding(true);
        setError("");
        setNotice("");

        try {
            const count = await addBatchToBotList(users.map((user) => user.userId));
            setNotice(t("added_count_bots_to_the_bot_list", {count}));
        } catch (reason) {
            setError(reason instanceof Error ? reason.message : String(reason));
        } finally {
            setAdding(false);
        }
    };

    const percent = total > 0 ? Math.min(100, Math.round((done / total) * 100)) : 0;

    return (
        <div className="page">
            {!signedIn && (
                <div className="banner banner--warning">
                    <div className="banner__text">
                        <strong>{t("not_signed_in")}</strong>
                        <span>{t("sign_in_first")}</span>
                    </div>
                    <button className="banner__action" onClick={onSignIn} type="button">{t("sign_in")}</button>
                </div>
            )}

            <Card>
                <CardHead>
                    <BatchIcon size={20}/>
                    <div>
                        <h2>{t("batch_actions")}</h2>
                        <p>{t("apply_the_moderation_actions_enabled_under_automatic_protection_to_a_list_of_vr_chat_users")}</p>
                    </div>
                </CardHead>

                <textarea
                    className="input input--area"
                    disabled={parsing || running}
                    onChange={(event) => {
                        setText(event.target.value);
                        setUsers([]);
                        setInvalid([]);
                        setFinished(null);
                        setError("");
                        setNotice("");
                    }}
                    placeholder={"https://vrchat.com/home/user/usr_…\nusr_…"}
                    spellCheck={false}
                    value={text}
                />

                <Actions>
                    <Primary
                        disabled={parsing || running || text.trim().length === 0 || !signedIn}
                        onClick={() => void parse()}
                        type="button"
                    >
                        {parsing ? t("parsing") : t("parse_links")}
                    </Primary>
                    <Secondary
                        disabled={running || parsing || users.length === 0 || !signedIn}
                        onClick={() => void run()}
                        type="button"
                    >
                        {t("batch_block")}
                    </Secondary>
                    <Secondary
                        disabled={running || parsing || adding || users.length === 0 || !signedIn}
                        onClick={() => void add()}
                        type="button"
                    >
                        {adding ? t("working") : t("add_to_bot_list")}
                    </Secondary>
                    {running && (
                        <Secondary disabled={stopping} onClick={() => void stop()} type="button">
                            {t("stop")}
                        </Secondary>
                    )}
                    <span className="caption">{t("actions_follow_the_switches_under_automatic_protection")}</span>
                </Actions>

                {error && <p className="note note--danger">{error}</p>}
                {notice && <p className="note note--success">{notice}</p>}
            </Card>

            {invalid.length > 0 && (
                <Card>
                    <CardHead>
                        <AlertIcon size={18}/>
                        <div>
                            <h2>{t("invalid_lines")}</h2>
                            <p>{t("these_lines_did_not_contain_a_user_link")}</p>
                        </div>
                    </CardHead>
                    <InvalidList>
                        {invalid.map((line, index) => (
                            <li key={`${index}-${line}`} title={line}>{line}</li>
                        ))}
                    </InvalidList>
                </Card>
            )}

            {(running || total > 0) && (
                <Card>
                    <ProgressHead>
                        <span>{t("progress")}</span>
                        <span>
                            {done} / {total}
                            {failed > 0 && ` · ${failed} ${t("failed")}`}
                        </span>
                    </ProgressHead>
                    <div className="progress">
                        <Fill $percent={percent}/>
                    </div>
                    <ProgressMeta>
                        {actions.length > 0 && <span>{actions.map((action) => t(action)).join(" · ")}</span>}
                        {finished && !running && (
                            <span>
                                {finished.cancelled ? t("stopped") : t("done")}
                                {finished.error && ` · ${finished.error}`}
                            </span>
                        )}
                    </ProgressMeta>
                </Card>
            )}

            {users.length > 0 && (
                <ListCard>
                    <ListHeader>
                        <span/>
                        <span>{t("user")}</span>
                        <span>{t("trust")}</span>
                        <span>{t("pronouns")}</span>
                        <span>{t("status")}</span>
                        <span>{t("platform")}</span>
                    </ListHeader>

                    <div className="scroll-y">
                        {users.map((user) => (
                            <UserRow key={user.userId} now={now} onSelect={setSelected} showTime={false} user={user}/>
                        ))}
                    </div>
                </ListCard>
            )}

            {selected && <PlayerDialog now={now} onClose={() => setSelected(null)} user={selected}/>}
        </div>
    );
}

const Card = styled.section.attrs({className: "card card--static"})`
    display: flex;
    flex-direction: column;
    gap: 12px;
    padding: 16px;
`;

const CardHead = styled.div`
    display: flex;
    align-items: flex-start;
    gap: 10px;

    svg {
        flex-shrink: 0;
        margin-top: 2px;
        color: var(--accent-primary);
    }

    h2 {
        font-size: 14px;
        font-weight: 600;
    }

    p {
        margin-top: 3px;
        font-size: 11px;
        line-height: 1.5;
        color: var(--text-secondary);
    }
`;

const Actions = styled.div`
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 8px;
`;

const InvalidList = styled.ul`
    max-height: 130px;
    margin: 0;
    padding: 0;
    overflow-y: auto;
    list-style: none;
    font-family: var(--font-mono);
    font-size: 11px;
    color: var(--text-secondary);

    li {
        overflow: hidden;
        padding: 3px 0;
        text-overflow: ellipsis;
        white-space: nowrap;
    }
`;

const ProgressHead = styled.div`
    display: flex;
    justify-content: space-between;
    gap: 12px;
    font-family: var(--font-mono);
    font-size: 11px;
    color: var(--text-secondary);
`;

const Fill = styled.div.attrs<{ $percent: number }>(() => ({className: "progress__fill"}))`
    width: ${({$percent}) => `${$percent}%`};
`;

const ProgressMeta = styled.div.attrs({className: "caption"})`
    display: flex;
    flex-wrap: wrap;
    justify-content: space-between;
    gap: 8px;
`;

const ListCard = styled.section.attrs({className: "card card--flush card--static"})`
    display: flex;
    flex-direction: column;
    max-height: 48vh;
    min-height: 140px;
`;

const ListHeader = styled.div.attrs({className: "list-head"})`
    display: grid;
    grid-template-columns: ${userGridColumns(false)};
    gap: 8px;
    padding: 10px 16px;
    border-bottom: 1px solid var(--border-color);
`;

const Primary = styled.button.attrs({className: "btn btn--primary"})`
    padding: 8px 14px;
`;

const Secondary = styled.button.attrs({className: "btn btn--ghost"})`
    padding: 8px 14px;
`;

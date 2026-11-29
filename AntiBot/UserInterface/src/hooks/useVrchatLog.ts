import {useEffect, useRef, useState} from "react";
import {
    emptyStatus,
    getLogSnapshot,
    getLogStatus,
    type LogBatch,
    type LogLine,
    type LogStatus,
    onLogLines,
} from "../api/logs";

/** How many lines the page keeps. Older ones are dropped; the log itself is untouched. */
const MAX_LINES = 3000;

export interface VrchatLog {
    status: LogStatus;
    lines: LogLine[];
    /** Drops what was received so far; the follower keeps reading the log. */
    clear: () => void;
}

/**
 * Follows the live log: the snapshots and every line the host pushes.
 *
 * Only the status is kept while `visible` is false, because that is all the sidebar shows: a viewer
 * that is not on screen must not fetch and keep thousands of lines it would never draw. Opening it
 * loads the log, and keeps following from there.
 */
export function useVrchatLog(visible: boolean): VrchatLog {
    const [status, setStatus] = useState<LogStatus>(emptyStatus);
    const [lines, setLines] = useState<LogLine[]>([]);

    /** Ceiling set by "clear", so lines the host already buffered do not come back. */
    const clearedUpTo = useRef(0);

    /** Whether a live batch already arrived; its state is newer than the snapshot's. */
    const receivedBatch = useRef(false);

    /** Whether the lines have been fetched for a viewer that was shown at least once. */
    const loaded = useRef(false);

    /** The page the callbacks consult, so the subscription itself never has to be replaced. */
    const shown = useRef(visible);
    shown.current = visible;

    const apply = (next: LogStatus, received = false) => {
        if (!next.exists && !next.running && !received) return;

        setStatus(next);
    };

    const load = (snapshot: Awaited<ReturnType<typeof getLogSnapshot>>) => {
        loaded.current = true;

        if (!receivedBatch.current)
            apply({exists: snapshot.exists ?? false, running: snapshot.running ?? false}, true);

        setLines((current) => mergeSnapshot(current, snapshot.lines, clearedUpTo.current));
    };

    useEffect(() => {
        let cancelled = false;

        // Subscribe first, so a line written between the snapshot request and its reply is not lost.
        const unsubscribe = onLogLines((batch: LogBatch) => {
            if (cancelled) return;

            if (!shown.current) {
                // The viewer is not on screen; its status is what the sidebar shows.
                void getLogStatus().then((next) => {
                    if (!cancelled) apply(next, true);
                });
                return;
            }

            receivedBatch.current = true;
            apply({exists: batch.exists ?? false, running: batch.running ?? false}, true);
            setLines((current) => appendBatch(current, batch, clearedUpTo.current));
        });

        if (shown.current) {
            void getLogSnapshot().then(
                (snapshot) => {
                    if (!cancelled) load(snapshot);
                },
                () => {
                    // The host is older than the page or failed to answer; the empty state already says so.
                },
            );
        } else {
            void getLogStatus().then((next) => {
                if (!cancelled) apply(next, true);
            });
        }

        return () => {
            cancelled = true;
            unsubscribe();
        };
    }, []);

    // The viewer came on screen for the first time: fetch what it has not drawn yet.
    useEffect(() => {
        if (!visible || loaded.current) return;

        loaded.current = true;

        void getLogSnapshot().then(load, () => undefined);
    }, [visible]);

    const clear = () => {
        clearedUpTo.current = lines.at(-1)?.id ?? clearedUpTo.current;
        setLines([]);
    };

    return {status, lines, clear};
}

function appendBatch(current: LogLine[], batch: LogBatch, clearedUpTo: number): LogLine[] {
    if (batch.reset) return batch.lines.filter((line) => line.id > clearedUpTo).slice(-MAX_LINES);

    // Ids only grow, so anything at or below the last line is already on screen. A fetch that
    // overlapped another one would otherwise add the same line twice.
    const newest = current.at(-1)?.id ?? 0;
    const incoming = batch.lines.filter((line) => line.id > newest && line.id > clearedUpTo);

    if (incoming.length === 0) return current;

    const merged = [...current, ...incoming];
    return merged.length > MAX_LINES ? merged.slice(-MAX_LINES) : merged;
}

/** Combines the snapshot with anything already pushed, so no line is lost to the reply order. */
function mergeSnapshot(current: LogLine[], incoming: LogLine[], clearedUpTo: number): LogLine[] {
    const newest = current.at(-1)?.id ?? 0;

    const merged = [...current, ...incoming.filter((line) => line.id > newest && line.id > clearedUpTo)];
    return merged.length > MAX_LINES ? merged.slice(-MAX_LINES) : merged;
}

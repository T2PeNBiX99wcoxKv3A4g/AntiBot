import {Log, Native} from "@t2penbix99wcoxkv3a4g/photino-net-utils";
import {readBlock} from "./data";

/** Failures of the viewer go into the host's log, so a report can show what the page saw. */
const log = Log.child("logs");

/** One line of the VRChat log, already split into the parts the viewer renders. */
export interface LogLine {
    id: number;
    /** Wall-clock time of the line, or an empty string for a continuation line. */
    time: string;
    /** Lower-case level, or an empty string for a continuation line. */
    level: string;
    message: string;
}

export interface LogStatus {
    /** Whether the configured log folder exists. */
    exists: boolean;
    /** Whether VRChat is running. Nothing is read while it is not. */
    running: boolean;
}

export interface LogSnapshot extends LogStatus {
    lines: LogLine[];
}

/** Body of a push; `reset` means the viewer should drop its current lines. */
export interface LogBatch extends LogStatus {
    reset: boolean;
    lines: LogLine[];
}

export const desktopAvailable = Native.available;

export const emptyStatus: LogStatus = {exists: false, running: false};

/** How many lines one request asks for. */
const SnapshotLines = 5_000;
const PushLines = 3_000;

/** The newest line the page has been given, and the buffer it belongs to. */
let newest = 0;
let generation = -1;
let knownStatus: LogStatus = {...emptyStatus};

/** One fetch at a time: a transfer can ping faster than a request settles. */
let fetching = false;
let queued = false;
let queuedHandler: ((batch: LogBatch) => void) | null = null;

/**
 * A busy log pings every poll, and redrawing the whole list that often makes the window feel frozen.
 * Pings are coalesced to at most one fetch per interval; the queued one always runs, so the last
 * lines still arrive.
 */
const PullInterval = 1000;
let lastPullAt = 0;
let pullTimer = 0;

/** Reads what the follower has buffered, plus whether VRChat is running right now. */
export async function getLogSnapshot(): Promise<LogSnapshot> {
    if (!Native.available) return {...emptyStatus, lines: []};

    try {
        lastPullAt = Date.now();
        const page = await fetchLog(0, SnapshotLines);
        generation = page.generation;
        newest = page.lines.at(-1)?.id ?? newest;
        knownStatus = {exists: page.exists, running: page.running};

        return {exists: page.exists, running: page.running, lines: page.lines};
    } catch (error) {
        log.warn("the log snapshot failed", {error: String(error)});
        throw error;
    }
}

/** Reads only whether the log is there and running, for a viewer that is not on screen. */
export async function getLogStatus(): Promise<LogStatus> {
    if (!Native.available) return {...emptyStatus};

    try {
        // One line is enough: the block carries the status in its meta, and this keeps a hidden
        // viewer from fetching thousands of lines it would never draw.
        const page = await fetchLog(newest, 1);
        knownStatus = {exists: page.exists, running: page.running};

        return knownStatus;
    } catch (error) {
        log.debug("could not read the log status", {error: String(error)});
        return knownStatus;
    }
}

/** Subscribes to the ping that says new lines exist. Returns an unsubscribe function. */
export function onLogLines(handler: (batch: LogBatch) => void): () => void {
    return Native.on((message) => {
        if (message.type !== "log.changed") return;

        pull(handler);
    });
}

/**
 * Fetches what the page is missing, one request at a time. A ping that arrives while a request is
 * in flight only marks that another pass is needed, so the same lines are never fetched twice and
 * the view is not handed two overlapping batches.
 */
function pull(handler: (batch: LogBatch) => void): void {
    if (fetching) {
        schedulePull(handler);
        return;
    }

    const wait = PullInterval - (Date.now() - lastPullAt);
    if (wait > 0) {
        schedulePull(handler);
        return;
    }

    lastPullAt = Date.now();
    fetching = true;

    void fetchLog(newest, PushLines).then((page) => {
        // A new buffer (VRChat restarted, or the folder changed) starts the view over.
        const reset = generation >= 0 && page.generation !== generation;
        const status = {exists: page.exists, running: page.running};
        const statusChanged = status.exists !== knownStatus.exists || status.running !== knownStatus.running;

        generation = page.generation;
        knownStatus = status;
        newest = page.lines.at(-1)?.id ?? newest;

        // Nothing new and nothing changed: a state update would only redraw the same rows.
        if (!reset && !statusChanged && page.lines.length === 0) return;

        handler({...status, reset, lines: page.lines});
    }, (error) => {
        // The host did not answer; the next ping asks again, and the log says why.
        log.debug("could not read the log page", {error: String(error)});
    }).finally(() => {
        fetching = false;

        if (queued && queuedHandler) {
            const next = queuedHandler;

            queued = false;
            queuedHandler = null;
            schedulePull(next);
        }
    });
}

/** Runs the queued pull once the interval has passed; repeated pings keep only the newest handler. */
function schedulePull(handler: (batch: LogBatch) => void): void {
    queued = true;
    queuedHandler = handler;

    if (pullTimer) return;

    const wait = Math.max(0, PullInterval - (Date.now() - lastPullAt));

    pullTimer = window.setTimeout(() => {
        pullTimer = 0;

        if (!queued || !queuedHandler) return;

        const next = queuedHandler;

        queued = false;
        queuedHandler = null;
        pull(next);
    }, wait);
}

/** Asks the host to reveal the configured log folder in the file manager. */
export async function openLogFolder(): Promise<void> {
    if (!Native.available) return;

    await Native.request("log.openFolder");
}

export interface LogExport {
    saved: boolean;
    lines: number;
    path?: string;
}

/** Asks for a save location and writes every line read so far, in its original form. */
export async function exportLog(): Promise<LogExport> {
    if (!Native.available) return {saved: false, lines: 0};

    return await Native.request<LogExport>("log.export");
}

interface LogPage extends LogStatus {
    generation: number;
    lines: LogLine[];
}

/** One page of lines newer than the ones the page already has. */
async function fetchLog(after: number, limit: number): Promise<LogPage> {
    const block = await readBlock(`/log?after=${Math.max(0, after)}&limit=${limit}`);

    return {
        exists: block.meta.exists === "1",
        running: block.meta.running === "1",
        generation: Number(block.meta.generation ?? 0),
        lines: block.rows.map((row) => ({
            id: Number(row.id),
            time: String(row.time),
            level: String(row.level),
            message: String(row.message),
        })),
    };
}

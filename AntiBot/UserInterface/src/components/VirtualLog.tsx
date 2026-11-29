import {type ReactNode, useEffect, useMemo, useRef, useState} from "react";
import styled from "styled-components";

/** Rows rendered above and below the viewport, so a fast scroll does not show an empty gap. */
const Overscan = 8;

export interface VirtualLogProps {
    count: number;

    /**
     * Changes when the rows are a different list rather than more of the same one, so the measured
     * heights of the old list are dropped and the new one starts from estimates.
     */
    listKey: string;

    /** Height of a row that has not been on screen yet, in pixels. */
    estimate: (index: number, width: number) => number;

    renderRow: (index: number) => ReactNode;

    /** Whether the view follows the newest row. */
    follow: boolean;

    onFollowChange: (follow: boolean) => void;
}

/**
 * Renders only the rows that are inside the viewport.
 *
 * The scroll bar belongs to a spacer as tall as every row, so it still covers the whole list and can
 * be dragged to any part of it; the rows are placed at their measured height, so a wrapped line keeps
 * the height it really has. A row that has never been on screen is placed with the caller's estimate,
 * which is why the estimate should be close rather than constant.
 */
export function VirtualLog({count, listKey, estimate, renderRow, follow, onFollowChange}: VirtualLogProps) {
    const viewport = useRef<HTMLDivElement>(null);
    const heights = useRef<number[]>([]);
    const key = useRef(listKey);
    const pinning = useRef(false);

    const [size, setSize] = useState({width: 0, height: 0});
    const [scrollTop, setScrollTop] = useState(0);
    const [measured, setMeasured] = useState(0);

    // A different list starts from estimates; a longer one keeps the heights it already measured.
    if (key.current !== listKey || heights.current.length > count) {
        key.current = listKey;
        heights.current = [];
    }

    const layout = useMemo(() => {
        const offsets = new Array<number>(count + 1);
        let total = 0;

        for (let index = 0; index < count; index++) {
            offsets[index] = total;
            total += heights.current[index] ?? (size.width > 0 ? estimate(index, size.width) : 20);
        }

        offsets[count] = total;
        return {offsets, total};
        // `measured` is a counter: a corrected row height changes the layout this memo builds.
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [count, size.width, measured, listKey]);

    useEffect(() => {
        const element = viewport.current;
        if (!element) return;

        const observer = new ResizeObserver(() => setSize({
            width: element.clientWidth,
            height: element.clientHeight,
        }));

        observer.observe(element);
        setSize({width: element.clientWidth, height: element.clientHeight});

        return () => observer.disconnect();
    }, []);

    // Following means the newest row stays at the bottom; a corrected height can move that bottom, so
    // the pin is repeated once the browser has laid the rows out.
    useEffect(() => {
        const element = viewport.current;
        if (!element || !follow) return;

        pinning.current = true;
        element.scrollTop = layout.total;

        const timer = window.setTimeout(() => {
            element.scrollTop = layout.total;
            setScrollTop(element.scrollTop);
            pinning.current = false;
        }, 60);

        return () => {
            window.clearTimeout(timer);

            // Following stops here when the user scrolled away; leaving the flag set would make every
            // later scroll look like ours and the view could never follow again.
            pinning.current = false;
        };
    }, [follow, layout.total]);

    const handleScroll = () => {
        const element = viewport.current;
        if (!element) return;

        setScrollTop(element.scrollTop);

        // The scroll above is our own; reading it as the user's would turn following off.
        if (pinning.current) return;

        const atBottom = element.scrollHeight - element.scrollTop - element.clientHeight < 48;
        if (atBottom !== follow) onFollowChange(atBottom);
    };

    const measure = (index: number) => (node: HTMLDivElement | null) => {
        if (!node) return;

        const next = node.offsetHeight;
        const previous = heights.current[index];

        // A wrapper is measured after it is laid out; only a real difference is worth a re-render.
        if (previous === undefined || Math.abs(previous - next) > 0.5) {
            heights.current[index] = next;
            setMeasured((value) => value + 1);
        }
    };

    const first = findRow(layout.offsets, scrollTop);
    const last = Math.min(count, findRow(layout.offsets, scrollTop + size.height) + 1 + Overscan);

    const rows: ReactNode[] = [];

    for (let index = first; index < last; index++)
        rows.push(
            <Slot
                key={index}
                ref={measure(index)}
                style={{transform: `translateY(${layout.offsets[index]}px)`}}
            >
                {renderRow(index)}
            </Slot>,
        );

    return (
        <Viewport onScroll={handleScroll} ref={viewport}>
            <Canvas style={{height: layout.total}}>{rows}</Canvas>
        </Viewport>
    );
}

/** Index of the row that covers `offset`, by binary search over the offsets. */
function findRow(offsets: number[], offset: number): number {
    let low = 0;
    let high = offsets.length - 1;

    while (low < high) {
        const middle = (low + high + 1) >> 1;

        if (offsets[middle] <= offset)
            low = middle;
        else
            high = middle - 1;
    }

    return Math.min(low, Math.max(0, offsets.length - 2));
}

const Viewport = styled.div`
    flex: 1;
    min-height: 0;
    overflow: auto;
    /* The view is pinned to the bottom by script; the browser's own anchoring would fight it. */
    overflow-anchor: none;
    font-family: var(--font-mono);
    font-size: 11.5px;
`;

const Canvas = styled.div`
    position: relative;
    width: 100%;
`;

const Slot = styled.div`
    position: absolute;
    inset: 0 0 auto;
`;

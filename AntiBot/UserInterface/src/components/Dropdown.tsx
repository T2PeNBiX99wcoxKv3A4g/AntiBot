import {type CSSProperties, type RefObject, useEffect, useRef, useState} from "react";
import styled from "styled-components";

export interface DropdownOption {
    value: string;
    label: string;
}

/**
 * The menu surface. `.menu` owns the colours, border, radius, elevation, padding and the open
 * animation; anchoring it to the trigger and capping its height are this component's own.
 */
const Menu = styled.div.attrs<{ $up?: boolean }>((props) => ({
    className: props.$up ? "menu menu--up" : "menu menu--down",
}))`
    position: absolute;
    ${({$up}) => $up ? "bottom: calc(100% + 6px);" : "top: calc(100% + 5px);"}
    left: 0;
    max-height: 260px;
    overflow-y: auto;
    /* The blurred menu variant would repaint the fill as well; this menu keeps the card ink and
       the blur. */
    backdrop-filter: blur(16px);
    -webkit-backdrop-filter: blur(16px);
    z-index: 30;
`;

const Root = styled.div`
    position: relative;
    display: inline-flex;
`;

const Trigger = styled.button`
    display: inline-flex;
    align-items: center;
    justify-content: space-between;
    gap: 10px;
    min-width: 200px;
    padding: 8px 12px;
    border: 1px solid var(--border-color);
    border-radius: var(--radius-sm);
    background: var(--bg-input);
    backdrop-filter: blur(10px);
    -webkit-backdrop-filter: blur(10px);
    color: var(--text-primary);
    font: inherit;
    font-size: 12px;
    cursor: pointer;

    &:hover:not(:disabled) {
        border-color: var(--border-color-hover);
    }

    &:focus-visible {
        outline: none;
        border-color: var(--border-color-focus);
    }

    &:disabled {
        opacity: var(--disabled-opacity);
        cursor: not-allowed;
    }
`;

const Caret = styled.span<{ $open: boolean }>`
    flex-shrink: 0;
    font-size: 0.7em;
    opacity: 0.75;
    transform: rotate(${({$open}) => $open ? "180deg" : "0"});
    transition: transform 0.18s ease;
`;

/** Keeps an open menu inside the window by capping it to the space the anchor has. */
function useMenuFit(open: boolean, up: boolean | undefined, anchor: RefObject<HTMLElement | null>): CSSProperties {
    const [style, setStyle] = useState<CSSProperties>({});

    useEffect(() => {
        if (!open) return;

        const measure = () => {
            const rect = anchor.current?.getBoundingClientRect();
            if (!rect) return;

            const space = up ? rect.top : window.innerHeight - rect.bottom;
            setStyle({maxHeight: Math.max(120, Math.floor(space - 10))});
        };

        measure();
        window.addEventListener("resize", measure);
        return () => window.removeEventListener("resize", measure);
    }, [open, up, anchor]);

    return style;
}

interface DropdownProps {
    value: string;
    options: DropdownOption[];
    onChange: (value: string) => void;
    up?: boolean;
    disabled?: boolean;
    title?: string;
}

/** A custom dropdown, because the native select is laid out differently on every platform. */
export function Dropdown({value, options, onChange, up, disabled, title}: DropdownProps) {
    const [open, setOpen] = useState(false);
    const root = useRef<HTMLDivElement>(null);
    const menuStyle = useMenuFit(open, up, root);

    useEffect(() => {
        if (!open) return;

        const close = () => setOpen(false);
        const onPointerDown = (event: PointerEvent) => {
            if (!root.current?.contains(event.target as Node)) close();
        };
        const onKeyDown = (event: KeyboardEvent) => {
            if (event.key === "Escape") close();
        };
        // Clicking another window (or the desktop) never reaches the document, so the menu would
        // otherwise stay open until an option was picked.
        const onVisibility = () => {
            if (document.hidden) close();
        };

        document.addEventListener("pointerdown", onPointerDown);
        document.addEventListener("keydown", onKeyDown);
        window.addEventListener("blur", close);
        document.addEventListener("visibilitychange", onVisibility);

        return () => {
            document.removeEventListener("pointerdown", onPointerDown);
            document.removeEventListener("keydown", onKeyDown);
            window.removeEventListener("blur", close);
            document.removeEventListener("visibilitychange", onVisibility);
        };
    }, [open]);

    const selected = options.find((option) => option.value === value)?.label ?? value;

    return (
        <Root
            onBlur={(event) => {
                // Tabbing out of the dropdown, or clicking an element that takes focus, closes it too.
                if (!event.currentTarget.contains(event.relatedTarget as Node | null)) setOpen(false);
            }}
            ref={root}
        >
            <Trigger
                aria-expanded={open}
                aria-haspopup="listbox"
                disabled={disabled}
                onClick={() => setOpen((previous) => !previous)}
                title={title}
                type="button"
            >
                <span className="truncate">{selected}</span>
                <Caret $open={open}>▾</Caret>
            </Trigger>

            {open && (
                <Menu $up={up} role="listbox" style={menuStyle}>
                    {options.map((option) => (
                        <button
                            aria-selected={option.value === value}
                            className={option.value === value ? "menu-item is-active" : "menu-item"}
                            key={option.value}
                            onClick={() => {
                                setOpen(false);
                                onChange(option.value);
                            }}
                            role="option"
                            type="button"
                        >
                            {option.label}
                        </button>
                    ))}
                </Menu>
            )}
        </Root>
    );
}

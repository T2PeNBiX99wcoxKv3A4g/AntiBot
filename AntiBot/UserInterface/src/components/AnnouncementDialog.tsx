import {useEffect, useRef, useState} from "react";
import styled, {keyframes} from "styled-components";
import {Markdown, useLocale, useTranslation} from "@t2penbix99wcoxkv3a4g/photino-net-utils";
import noticeEn from "../../../Resources/i18n/Notice.en.md?raw";
import noticeJa from "../../../Resources/i18n/Notice.ja.md?raw";
import noticeZhCn from "../../../Resources/i18n/Notice.zh-CN.md?raw";
import noticeZhTw from "../../../Resources/i18n/Notice.zh-TW.md?raw";

/** The date in the notice's comment line; bumping it shows the notice once more. */
const NOTICE_DATE = /^<!--\s*notice:\s*(\d{4}-\d{2}-\d{2})\s*-->/;

/**
 * What the settings remember: the newest date among the four files, so bumping any language shows
 * the notice to everyone, and switching the interface language never brings a read notice back.
 * Without a date line the English text stands in, so an edit still shows it again.
 */
export const NOTICE_VERSION = [noticeEn, noticeJa, noticeZhCn, noticeZhTw]
    .map((source) => NOTICE_DATE.exec(source)?.[1])
    .filter((date): date is string => date !== undefined)
    .sort()
    .at(-1) ?? hash(noticeEn);

/** The Markdown without its comment line, which carries the date rather than text. */
function noticeBody(source: string): string {
    return source.replace(NOTICE_DATE, "").trimStart();
}

function hash(text: string): string {
    let value = 0x811c9dc5;
    for (let index = 0; index < text.length; index++) {
        value ^= text.charCodeAt(index);
        value = Math.imul(value, 0x01000193);
    }

    return (value >>> 0).toString(16);
}

/** The text per interface language; English covers anything without its own file. */
const notices: Record<string, string> = {
    en: noticeEn,
    ja: noticeJa,
    "zh-CN": noticeZhCn,
    "zh-TW": noticeZhTw,
};

/**
 * A startup notice the user has to read to the end. It has no close on Escape or on the backdrop:
 * the only way out is the button under the text, and it unlocks once the last line is on screen.
 */
export function AnnouncementDialog({onClose}: { onClose: () => void }) {
    const t = useTranslation();
    const locale = useLocale();
    const [read, setRead] = useState(false);
    const body = useRef<HTMLDivElement>(null);
    const end = useRef<HTMLSpanElement>(null);

    useEffect(() => {
        body.current?.focus();

        const target = end.current;
        if (!target) return;

        // The sentinel below the last paragraph is visible exactly when the text has been read.
        const observer = new IntersectionObserver((entries) => {
            if (entries.some((entry) => entry.isIntersecting)) setRead(true);
        }, {root: body.current});

        observer.observe(target);
        return () => observer.disconnect();
    }, []);

    return (
        <Overlay>
            <Panel aria-labelledby="notice-title" aria-modal="true" role="dialog">
                <Head>
                    <h2 id="notice-title">{t("notice_title")}</h2>
                </Head>

                <Body data-selectable="true" ref={body} tabIndex={0}>
                    <Prose source={noticeBody(notices[locale] ?? noticeEn)}/>
                    <End ref={end}/>
                </Body>

                <Foot>
                    {!read && <Hint>{t("scroll_to_the_end_to_close")}</Hint>}
                    <Close disabled={!read} onClick={onClose} type="button">
                        {t("close")}
                    </Close>
                </Foot>
            </Panel>
        </Overlay>
    );
}

const fade = keyframes`
    from {
        opacity: 0;
    }
    to {
        opacity: 1;
    }
`;

const rise = keyframes`
    from {
        opacity: 0;
        transform: translateY(10px) scale(0.99);
    }
    to {
        opacity: 1;
        transform: translateY(0) scale(1);
    }
`;

const Overlay = styled.div`
    position: fixed;
    inset: 0;
    z-index: 3000;
    display: flex;
    align-items: center;
    justify-content: center;
    padding: 32px;
    background: rgba(5, 3, 10, 0.78);
    backdrop-filter: blur(3px);
    animation: ${fade} 0.16s ease-out;
`;

const Panel = styled.div`
    display: flex;
    flex-direction: column;
    width: min(720px, 100%);
    max-height: min(82vh, 760px);
    border: 1px solid var(--border-color);
    border-radius: var(--radius-lg);
    background: var(--bg-card);
    box-shadow: 0 24px 70px rgba(0, 0, 0, 0.5);
    animation: ${rise} 0.2s cubic-bezier(0.22, 1, 0.36, 1);
`;

const Head = styled.div`
    padding: 18px 24px 14px;
    border-bottom: 1px solid var(--border-color);

    h2 {
        font-size: 16px;
        font-weight: 600;
        letter-spacing: -0.01em;
    }
`;

const Body = styled.div`
    flex: 1;
    min-height: 0;
    padding: 18px 24px 8px;
    overflow-y: auto;
    overscroll-behavior: contain;
    user-select: text;
    cursor: text;

    &:focus-visible {
        outline: 2px solid var(--border-color-focus);
        outline-offset: -2px;
    }
`;

/** Markdown from Resources/i18n, styled to sit in the dialog rather than in a page. */
const Prose = styled(Markdown)`
    font-size: 12.5px;
    line-height: 1.75;
    color: var(--text-secondary);

    h2 {
        margin: 0 0 10px;
        font-size: 13px;
        font-weight: 600;
        color: var(--text-primary);
    }

    p {
        margin: 0 0 12px;
    }

    p:last-child {
        margin-bottom: 0;
    }

    strong {
        color: var(--text-primary);
    }

    a {
        color: var(--accent-primary);
    }

    ul,
    ol {
        margin: 0 0 12px;
        padding-left: 18px;
    }

    li {
        margin-bottom: 4px;
    }

    code {
        font-family: var(--font-mono);
        font-size: 11.5px;
    }
`;

/** Placed after the last line, so the observer above knows when the text has been seen. */
const End = styled.span`
    display: block;
    height: 1px;
`;

const Foot = styled.div`
    display: flex;
    align-items: center;
    justify-content: flex-end;
    gap: 14px;
    padding: 14px 24px 18px;
`;

const Hint = styled.span`
    margin-right: auto;
    font-size: 10.5px;
    color: var(--text-muted);
`;

const Close = styled.button`
    padding: 8px 16px;
    border: 1px solid transparent;
    border-radius: var(--radius-sm);
    background: var(--accent-primary);
    color: #0b0714;
    font: inherit;
    font-size: 12px;
    font-weight: 600;
    cursor: pointer;

    &:hover:not(:disabled) {
        filter: brightness(1.06);
    }

    &:disabled {
        opacity: 0.45;
        cursor: default;
    }

    &:focus-visible {
        outline: 2px solid var(--border-color-focus);
        outline-offset: 2px;
    }
`;

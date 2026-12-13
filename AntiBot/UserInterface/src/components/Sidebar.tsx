import styled, {css} from "styled-components";
import {useTranslation} from "@t2penbix99wcoxkv3a4g/photino-net-utils";
import type {LogStatus} from "../api/logs";
import {type Page, pageMeta, pageOrder} from "../pages";

interface SidebarProps {
    page: Page;
    onNavigate: (page: Page) => void;
    status: LogStatus;
    /** Only a debug build shows the debug page. */
    debug: boolean;
}

export function Sidebar({page, onNavigate, status, debug}: SidebarProps) {
    const t = useTranslation();
    const nav = debug ? [...pageOrder, "debug" as Page] : pageOrder;

    return (
        <Aside>
            <Nav>
                {nav.map((id) => {
                    const {title, icon: Icon} = pageMeta[id];

                    return (
                        <Item key={id} $active={page === id} onClick={() => onNavigate(id)} type="button">
                            <Icon size={18}/>
                            <span>{t(title)}</span>
                        </Item>
                    );
                })}
            </Nav>

            <StatusCard>
                <span className="label">{t("vr_chat")}</span>
                <StatusValue $active={status.running}>
                    <span className={status.running ? "dot dot--active dot--pulse" : "dot"}/>
                    {status.running ? t("running") : t("not_running")}
                </StatusValue>
            </StatusCard>
        </Aside>
    );
}

const Aside = styled.aside.attrs({className: "glass glass--strong"})`
    display: flex;
    flex-direction: column;
    gap: 22px;
    width: 218px;
    flex-shrink: 0;
    padding: 16px 14px 18px;
    border-right: 1px solid var(--border-color);
`;

const Nav = styled.nav`
    display: flex;
    flex-direction: column;
    gap: 3px;
`;

const Item = styled.button.attrs<{ $active: boolean }>((props) => ({
    className: props.$active ? "nav-item is-active" : "nav-item",
}))`
    position: relative;

    /* A small bar grows beside the active item instead of the row jumping into place. */
    &::before {
        content: "";
        position: absolute;
        left: 0;
        top: 50%;
        width: 2px;
        height: 0;
        border-radius: var(--radius-pill);
        background: var(--accent-primary);
        transform: translateY(-50%);
        transition: height 160ms var(--ease-out);
    }

    ${({$active}) => $active && css`
        &::before {
            height: 55%;
        }
    `}

    svg {
        transform: scale(${({$active}) => $active ? 1.08 : 1});
        transition: transform 160ms var(--ease-out);
    }

    &:hover svg {
        transform: scale(1.08);
    }

    &:active {
        transform: scale(0.99);
    }

    &:focus-visible {
        outline: 2px solid var(--border-color-focus);
        outline-offset: 1px;
    }
`;

const StatusCard = styled.div.attrs({className: "card card--static"})`
    display: flex;
    flex-direction: column;
    gap: 5px;
    margin-top: auto;
    padding: 12px;
`;

const StatusValue = styled.div<{ $active: boolean }>`
    display: flex;
    align-items: center;
    gap: 7px;
    font-family: var(--font-mono);
    font-size: 12px;
    color: ${({$active}) => $active ? "var(--text-primary)" : "var(--text-muted)"};
`;

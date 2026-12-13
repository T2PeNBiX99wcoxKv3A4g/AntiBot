import styled from "styled-components";
import {useTranslation} from "@t2penbix99wcoxkv3a4g/photino-net-utils";
import {AttributionBrowser} from "./AttributionBrowser";

/** The open-source notices, shown as a page over the settings rather than in the settings flow. */
export function AttributionPage({onClose}: { onClose: () => void }) {
    const t = useTranslation();

    return (
        <Overlay onClick={onClose}>
            <Panel onClick={(event) => event.stopPropagation()}>
                <Header>
                    <h2>{t("open_source_attribution")}</h2>
                    <CloseButton onClick={onClose} title={t("close")} type="button">×</CloseButton>
                </Header>

                <p className="caption">{t("open_source_licenses_for_the_libraries_anti_bot_uses")}</p>
                <AttributionBrowser/>
            </Panel>
        </Overlay>
    );
}

const Overlay = styled.div.attrs({className: "overlay"})`
    /* It opens over the settings page, which keeps its own layers below this one. */
    z-index: 40;
`;

const Panel = styled.div.attrs({className: "card card--static card--stack"})`
    width: 100%;
    max-width: 1100px;
    height: min(80vh, 760px);
    max-height: 100%;
    gap: 12px;
    box-shadow: var(--elev-3);
`;

const Header = styled.header`
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 16px;

    h2 {
        font-size: 15px;
        font-weight: 600;
    }
`;

const CloseButton = styled.button.attrs({className: "btn btn--icon"})`
    width: 26px;
    height: 26px;
    border-radius: var(--radius-pill);
    font-size: 18px;
    line-height: 1;
`;

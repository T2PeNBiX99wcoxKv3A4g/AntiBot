import styled from "styled-components";
import {useTranslation} from "@photino-net-utils/bridge";
import {BrandMark} from "../components/Brand";

/**
 * The first page: the app's own mark and name, and nothing that could be read as a statistic.
 */
export function HomePage() {
    const t = useTranslation();

    return (
        <Stage>
            <Hero aria-hidden="false">
                <Glow aria-hidden="true"/>
                <BrandMark size={72}/>
                <Name>{t("anti_bot")}</Name>
            </Hero>
        </Stage>
    );
}

const Stage = styled.div`
    display: flex;
    flex: 1;
    align-items: center;
    justify-content: center;
    min-height: 0;
`;

const Hero = styled.div`
    position: relative;
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 14px;
    padding-bottom: 24px;
`;

/** A soft accent behind the mark, so the page reads as a home screen rather than an empty one. */
const Glow = styled.span`
    position: absolute;
    width: 260px;
    height: 260px;
    border-radius: 50%;
    background: radial-gradient(circle, rgba(167, 139, 250, 0.18), transparent 68%);
    pointer-events: none;
`;

const Name = styled.span`
    font-size: 17px;
    font-weight: 600;
    letter-spacing: -0.01em;
    color: var(--text-primary);
`;

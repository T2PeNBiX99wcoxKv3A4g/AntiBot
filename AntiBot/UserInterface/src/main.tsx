import {StrictMode} from "react";
import {createRoot} from "react-dom/client";
import {LocalizationProvider} from "@t2penbix99wcoxkv3a4g/photino-net-utils";
import "./globals.scss";
import "@fontsource/inter/latin-400.css";
import "@fontsource/inter/latin-500.css";
import "@fontsource/inter/latin-600.css";
import "@fontsource/inter/latin-700.css";
import "@fontsource/jetbrains-mono/latin-400.css";
import "@fontsource/jetbrains-mono/latin-500.css";
import App from "./App";
import {TooltipLayer} from "./components/TooltipLayer";

// Paint the OS theme before React mounts; the stored setting takes over after the first fetch.
document.documentElement.dataset.theme =
    window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";

const rootElement = document.getElementById("root");
if (rootElement)
    createRoot(rootElement).render(
        <StrictMode>
            <LocalizationProvider>
                <App/>
                {/* One window only (the tray has no window of its own), and it is never smaller than
                    the panel: the host enforces a 900x560 minimum, so there is nothing to exclude. */}
                <TooltipLayer/>
            </LocalizationProvider>
        </StrictMode>
    );

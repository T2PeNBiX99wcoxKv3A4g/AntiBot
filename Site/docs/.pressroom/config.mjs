/**
 * The site's configuration: a script, not a form. `defineSite` hands over what the build found on
 * disk, so anything that can be computed can be written down instead of repeated.
 *
 * The language list comes from `labels.mjs`; the first block is the default language.
 */
import {readFileSync} from "node:fs";
import {defineSite} from "@t2penbix99wcoxkv3a4g/pressroom";

// The release workflow writes the published version here before Pages builds the site.
const version = readFileSync(new URL("../../../.version", import.meta.url), "utf8").trim();

export default defineSite(() => ({
    name: "AntiBot",
    tagline: "Keep bots out of your VRChat instance.",
    description: "AntiBot watches VRChat's log, scores the users who join, and acts before their avatar loads.",
    url: "https://t2penbix99wcoxkv3a4g.github.io/AntiBot/",
    icon: "./icon.svg",
    repository: "https://github.com/T2PeNBiX99wcoxKv3A4g/AntiBot",
    version,
    defaultLanguage: "en-US",
    appearance: "system",
    search: true,
    // The file's last commit is the page's last update, and what the sitemap puts in `<lastmod>`.
    lastUpdated: true,

    screenshots: {
        main: "https://raw.githubusercontent.com/T2PeNBiX99wcoxKv3A4g/AntiBot/master/docs/instance.png",
        popup: "https://raw.githubusercontent.com/T2PeNBiX99wcoxKv3A4g/AntiBot/master/docs/account.png",
        gallery: [
            {
                src: "https://raw.githubusercontent.com/T2PeNBiX99wcoxKv3A4g/AntiBot/master/docs/operations.png",
                alt: "What the app can do about a threat",
            },
        ],
    },

    groups: [
        {id: "setup", docs: ["Getting-Started", "OSC", "Avatar"]},
        {id: "reference", docs: ["Threat-Scoring", "Automatic-Protection"]},
        {id: "history", docs: ["Changelog"]},
    ],

    // The changelog is written by the release workflow, so the page reads the file the repository
    // already holds instead of a copy under `docs/`.
    sources: {
        Changelog: {file: "../../CHANGELOG.md", remote: "master/CHANGELOG.md"},
    },

    theme: {preset: "midnight"},
}));

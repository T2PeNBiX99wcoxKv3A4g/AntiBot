import type {LocalizationKey} from "@photino-net-utils/bridge";
import {
    AlertIcon,
    BatchIcon,
    BellIcon,
    BotIcon,
    GlobeIcon,
    HomeIcon,
    LogIcon,
    ShieldIcon,
    SlidersIcon,
    UserIcon,
    UsersIcon
} from "./components/Icons";

export type Page = "home" | "logs" | "instance" | "batch" | "requests" | "operations" | "bots" | "community" | "account" | "settings" | "debug";

/** What the sidebar, the page header and the home cards say about a page. */
export interface PageMeta {
    title: LocalizationKey;
    subtitle: LocalizationKey;
    icon: typeof HomeIcon;
}

export const pageMeta: Record<Page, PageMeta> = {
    home: {title: "home", subtitle: "anti_bot_follows_your_vr_chat_log_and_acts_on_what_it_finds", icon: HomeIcon},
    instance: {
        title: "instance",
        subtitle: "players_in_your_vr_chat_instance_from_the_api_once_signed_in",
        icon: UsersIcon,
    },
    batch: {
        title: "batch_actions",
        subtitle: "apply_the_moderation_actions_enabled_under_automatic_protection_to_a_list_of_vr_chat_users",
        icon: BatchIcon,
    },
    requests: {
        title: "friend_requests",
        subtitle: "every_incoming_request_anti_bot_has_recorded_with_the_sender_s_profile",
        icon: BellIcon,
    },
    operations: {
        title: "operations",
        subtitle: "the_automatic_actions_anti_bot_has_taken_newest_first",
        icon: ShieldIcon,
    },
    bots: {
        title: "bot_list",
        subtitle: "every_account_anti_bot_has_detected_as_a_bot_newest_first_and_repeats_are_merged",
        icon: BotIcon,
    },
    community: {title: "community_list", subtitle: "community_list_description", icon: GlobeIcon},
    account: {title: "account", subtitle: "sign_in_to_vr_chat_so_the_instance_comes_from_the_api_not_the_log", icon: UserIcon},
    // The log is a busy page that reads its own data; it sits at the end so it is never the first
    // thing the window draws.
    logs: {title: "log_viewer", subtitle: "live_output_of_vr_chat_s_log_while_it_is_running", icon: LogIcon},
    settings: {title: "settings", subtitle: "where_the_log_comes_from_and_what_anti_bot_does_with_it", icon: SlidersIcon},
    debug: {title: "debug", subtitle: "tools_that_only_a_debug_build_shows", icon: AlertIcon},
};

/** Sidebar order, which is also the order the home cards are offered in. */
export const pageOrder: Page[] = [
    "home",
    "instance",
    "batch",
    "requests",
    "operations",
    "bots",
    "community",
    "account",
    "logs",
    "settings",
];

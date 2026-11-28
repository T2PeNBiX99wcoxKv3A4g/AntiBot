using System.Threading.Channels;
using AntiBot.Models;
using PhotinoNetUtils.Localization;
using Photino.NET;

namespace AntiBot.Services;

/// <summary>
///     Runs the automatic protection for a high-threat user. The local actions (closing the client,
///     Safe Mode, avatar switch) go first because they need no server; the moderation calls queue
///     behind each other because VRChat rate-limits them. Disabled actions are skipped and friends are
///     treated like whitelisted users.
/// </summary>
[Singleton]
internal partial class ThreatActionService
{
    private readonly HashSet<string> _acted = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();

    private readonly Channel<(string UserId, string Name)> _observations =
        Channel.CreateUnbounded<(string UserId, string Name)>(new()
        {
            SingleReader = true
        });

    private readonly HashSet<string> _rejecting = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _stop = new();
    private string _instance = "";

    private ThreatActionService()
    {
        InstanceService.Instance.Published += OnSnapshot;
        InstanceService.Instance.Observed += OnObserved;
        CommunityService.Instance.Changed += OnCommunityChanged;

        // Scoring has its own loop: a profile lookup must never hold up the log reader, and a bot
        // that only shows a leave line still gets scored before it is gone.
        _ = Task.Run(ScoreObservedAsync);
    }

    /// <summary>
    ///     The shared list arrived or changed. Sweep the current instance again, so someone already
    ///     inside is acted on once the download finishes.
    /// </summary>
    private void OnCommunityChanged() => _ = Task.Run(() => Sweep(InstanceService.Instance.DataSnapshot));

    private void OnObserved(string userId, string name) => _observations.Writer.TryWrite((userId, name));

    private async Task ScoreObservedAsync()
    {
        try
        {
            await foreach (var (userId, name) in _observations.Reader.ReadAllAsync(_stop.Token))
                try
                {
                    var user = InstanceService.Instance.Describe(userId, name);
                    ActIfNeeded(user, SettingsService.Instance.Current);
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, "Could not score {UserId}", userId);
                }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }

    private void OnSnapshot(InstanceSnapshot snapshot) =>
        // The sweep starts at once but never on the caller's thread: that thread is the log reader,
        // and parsing the next lines matters more than scanning the users already known.
        _ = Task.Run(() => Sweep(snapshot));

    private void Sweep(InstanceSnapshot snapshot)
    {
        var settings = SettingsService.Instance.Current;

        lock (_gate)
            if (snapshot.Instance != _instance)
            {
                _instance = snapshot.Instance;
                _acted.Clear();
            }

        foreach (var user in snapshot.Users)
            ActIfNeeded(user, settings);
    }

    private void ActIfNeeded(InstanceUser user, AppSettings settings)
    {
        // Friends are treated like whitelisted users: never act on someone already on the list.
        if (user.Local || user.IsFriend)
            return;

        if (settings.Whitelist.Contains(user.UserId, StringComparer.OrdinalIgnoreCase))
            return;

        // A row in the shared list is already a detection; the local score does not have to reach
        // the threshold again.
        var community = settings.UseCommunityList ? CommunityService.Instance.Get(user.UserId) : null;
        if (community is null && user.Threat < settings.ThreatThreshold)
            return;

        lock (_gate)
            if (!_acted.Add(user.UserId))
                return;

        WarnSignedOut(user, settings);
        _ = ActAsync(user, settings, community);
    }

    /// <summary>
    ///     A high-threat user was caught while the app is signed out, so the API actions cannot run.
    ///     This is the moment the user needs to know, not just when the session died.
    /// </summary>
    private static void WarnSignedOut(InstanceUser user, AppSettings settings)
    {
        if (AuthService.Instance.IsReady)
            return;

        if (!settings.AutoBlock && !settings.AutoDisableAvatarInteraction && !settings.AutoHideChatBox &&
            !settings.AutoReport)
            return;

        PhotinoNotifications.NotifyKeyed("auth.signedOut",
            Localization.Get("auth.expired.detected_title"),
            Localization.Get("auth.expired.detected_message").Replace("{name}", user.Name),
            new PhotinoNotificationOptions { Action = "account" });
    }

    private async Task ActAsync(InstanceUser user, AppSettings settings, CommunityBot? community)
    {
        var detail = Describe(user, community);
        var avatar = user.IconUrl ?? user.AvatarUrl;

        // Closing the client is the only action that can beat an avatar download, and it waits for
        // VRChat to quit, so it runs on its own task instead of holding up everyone else.
        var close = settings.AutoCloseVrchat && !(settings.SkipCloseInVr && VrchatClient.IsVrActive())
            ? Task.Run(VrchatClient.Close)
            : null;

        if (close is not null && await close)
            await OperationService.Instance.LogAsync("closeVrchat", user.UserId, user.Name, detail, avatar);
        else if (VrchatClient.IsRunning())
            // OSC is local and instant, so it goes out now, before the rate-limited API queue.
            await ApplyOscAsync(user, settings, detail);
        else
            Log.Debug("Skipping the local actions for {UserId}: VRChat is not running", user.UserId);

        try
        {
            // Block first: it is the action that actually removes the bot's avatar and interactions.
            if (settings.AutoBlock &&
                await ModerationQueue.Instance.ModerateAsync(user.UserId, "block", _stop.Token))
                await OperationService.Instance.LogAsync("block", user.UserId, user.Name, detail, avatar);

            if (settings.AutoDisableAvatarInteraction &&
                await ModerationQueue.Instance.ModerateAsync(user.UserId, "interactOff", _stop.Token))
                await OperationService.Instance.LogAsync("avatarInteractionOff", user.UserId, user.Name, detail, avatar);

            if (settings.AutoHideChatBox &&
                await ModerationQueue.Instance.ModerateAsync(user.UserId, "muteChat", _stop.Token))
                await OperationService.Instance.LogAsync("chatBoxHidden", user.UserId, user.Name, detail, avatar);

            // A report is a plain API call, so it does not need VRChat or the instance to be running. It
            // goes last because VRChat keeps one report per reported user: a target that was already
            // reported is refused, and that refusal is not an action worth recording.
            if (settings.AutoReport &&
                await ModerationQueue.Instance.ReportAsync(user.UserId, _stop.Token) == ReportResult.Sent)
                await OperationService.Instance.LogAsync("report", user.UserId, user.Name, detail, avatar);
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }

    /// <summary>Rejects a friend request from a high-threat user, once.</summary>
    /// <remarks>
    ///     Only the API actions apply here: a request arrives before the user is in an instance, so
    ///     there is no avatar to replace and nothing to close.
    /// </remarks>
    public async Task RejectIfNeededAsync(FriendRequest request)
    {
        var settings = SettingsService.Instance.Current;

        if (!settings.AutoRejectFriendRequests || !request.Active || request.Rejected)
            return;
        if (request.User.IsFriend)
            return;
        var community = settings.UseCommunityList ? CommunityService.Instance.Get(request.UserId) : null;
        if (community is null && request.User.Threat < settings.ThreatThreshold)
            return;
        if (settings.Whitelist.Contains(request.UserId, StringComparer.OrdinalIgnoreCase))
            return;

        lock (_gate)
            if (!_rejecting.Add(request.Id))
                return;

        try
        {
            try
            {
                // Hiding the notification is an API call too, so it waits in the same queue.
                await ModerationQueue.Instance.HideFriendRequestAsync(request.Id, _stop.Token);
                await ApplyModerationAsync(request.User, settings);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            await Database.Instance.SetFriendRequestRejectedAsync(request.Id, true, _stop.Token);
            await OperationService.Instance.LogAsync("rejectRequest", request.UserId, request.User.Name,
                Describe(request.User, community), request.User.IconUrl ?? request.User.AvatarUrl);
        }
        finally
        {
            lock (_gate)
                _rejecting.Remove(request.Id);
        }
    }

    /// <summary>Undoes an automatic rejection, e.g. after a false positive.</summary>
    public async Task UndoAsync(FriendRequest request)
    {
        await ModerationQueue.Instance.UnmoderateAsync(request.UserId, "block", _stop.Token);
        await ModerationQueue.Instance.UnmoderateAsync(request.UserId, "interactOff", _stop.Token);
        await ModerationQueue.Instance.UnmoderateAsync(request.UserId, "muteChat", _stop.Token);

        await Database.Instance.SetFriendRequestRejectedAsync(request.Id, false, _stop.Token);
        await OperationService.Instance.LogAsync("undoReject", request.UserId, request.User.Name,
            Describe(request.User, null), request.User.IconUrl ?? request.User.AvatarUrl);
    }

    /// <summary>Sends the local actions, which need no server and never wait behind the API calls.</summary>
    private static async Task ApplyOscAsync(InstanceUser user, AppSettings settings, string detail)
    {
        var avatar = user.IconUrl ?? user.AvatarUrl;

        if (settings.AutoSafeMode && VrchatOscService.Instance.EnableSafeMode())
            await OperationService.Instance.LogAsync("safeMode", user.UserId, user.Name, detail, avatar);

        // A different avatar is only useful if it is not the one already worn, which VRChat reports.
        if (settings.AutoSafeAvatar && VrchatOscService.Instance.ChangeAvatar(settings.SafeAvatarId))
            await OperationService.Instance.LogAsync("switchedAvatar", user.UserId, user.Name, detail, avatar);
    }

    private async Task ApplyModerationAsync(InstanceUser user, AppSettings settings)
    {
        if (settings.AutoBlock)
            await ModerationQueue.Instance.ModerateAsync(user.UserId, "block", _stop.Token);

        if (settings.AutoDisableAvatarInteraction)
            await ModerationQueue.Instance.ModerateAsync(user.UserId, "interactOff", _stop.Token);

        if (settings.AutoHideChatBox)
            await ModerationQueue.Instance.ModerateAsync(user.UserId, "muteChat", _stop.Token);
    }

    /// <summary>One player, with the profile summary an operation records.</summary>
    private static string Describe(InstanceUser user, CommunityBot? community)
    {
        var reasons = new List<string>();

        if (user.ThreatReasons is { Length: > 0 } list)
            reasons.AddRange(list.Select(DescribeReason));

        if (community is not null)
            reasons.Add($"community_list({community.Threat})");

        var score = Math.Max(user.Threat, community?.Threat ?? 0);

        return score + (reasons.Count > 0 ? " · " + string.Join(", ", reasons) : "");
    }

    /// <summary>
    ///     A reason as its translation key, with the value in parentheses when it fills a placeholder.
    ///     The history stores this, so the wording follows the language in use when it is read.
    /// </summary>
    private static string DescribeReason(ThreatReason reason) =>
        reason.Detail is { Length: > 0 } detail ? $"{reason.Text}({detail})" : reason.Text;
}
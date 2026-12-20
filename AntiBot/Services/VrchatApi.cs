using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using AntiBot.Models;
using PhotinoNetUtils.Localization;
using Serilog;

namespace AntiBot.Services;

/// <summary>Why a password sign-in failed, when VRChat said enough to tell.</summary>
internal enum LoginFailure
{
    None,
    WrongPassword,
    EmailConfirmation,
    Other
}

/// <summary>What a report request came back with.</summary>
internal enum ReportResult
{
    /// <summary>VRChat accepted the report.</summary>
    Sent,

    /// <summary>
    ///     VRChat refused it. The usual cause is that this account already reported that user, which is
    ///     final: VRChat keeps one report per target, and retrying cannot change the answer.
    /// </summary>
    Refused,

    /// <summary>The request never reached VRChat, or it failed temporarily.</summary>
    Failed
}

/// <summary>
///     The VRChat web API, as far as AntiBot needs it: sign-in, the session cookie, and the instance
///     the signed-in account is in.
/// </summary>
/// <remarks>
///     The cookie jar belongs to this client alone, so nothing else in the process can send the session
///     to another host by accident. A <see cref="User-Agent" /> is mandatory: VRChat refuses requests
///     without one.
/// </remarks>
internal sealed class VrchatApi : IDisposable
{
    private static readonly Uri BaseUri = new("https://api.vrchat.cloud/api/1/");
    private static readonly TimeSpan ConfigLifetime = TimeSpan.FromHours(1);
    private static readonly ILogger Logger = Log.ForContext<VrchatApi>();

    private ApiConfig? _config;
    private DateTimeOffset _configAt;
    private CookieContainer _cookies = new();
    private HttpClient _http = null!;

    public VrchatApi() => Build();

    /// <summary>The value of the <c>auth</c> cookie, which the pipeline websocket accepts.</summary>
    public string? AuthToken => _cookies.GetCookies(BaseUri)["auth"]?.Value;

    public void Dispose() => _http.Dispose();

    /// <summary>Raised when the active session is rejected with HTTP 401.</summary>
    public event Action? Unauthorized;

    /// <summary>Signs in with a password. The reply says whether a second factor is still needed.</summary>
    public async Task<(ApiAuthUser? User, string? Error, LoginFailure Failure)> LoginAsync(string username,
        string password, CancellationToken token)
    {
        // VRChat expects both halves percent-encoded, the way its own clients send them.
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(
            $"{Uri.EscapeDataString(username)}:{Uri.EscapeDataString(password)}"));

        using var request = new HttpRequestMessage(HttpMethod.Get, "auth/user");
        request.Headers.Authorization = new("Basic", basic);

        using var response = await _http.SendAsync(request, token);
        var body = await response.Content.ReadAsStringAsync(token);

        if (!response.IsSuccessStatusCode)
        {
            var failure = Classify(body);
            var error = failure == LoginFailure.EmailConfirmation
                ? Localization.Get("error.auth_check_email")
                : Describe(response.StatusCode, body);

            return (null, error, failure);
        }

        return (Deserialize(body, VrchatJsonContext.Default.ApiAuthUser), null, LoginFailure.None);
    }

    public Task<bool> VerifyTotpAsync(string code, CancellationToken token) =>
        VerifyAsync("auth/twofactorauth/totp/verify", code, token);

    public Task<bool> VerifyEmailOtpAsync(string code, CancellationToken token) =>
        VerifyAsync("auth/twofactorauth/emailotp/verify", code, token);

    /// <summary>The recovery codes VRChat hands out when 2FA is enabled.</summary>
    public Task<bool> VerifyRecoveryAsync(string code, CancellationToken token) =>
        VerifyAsync("auth/twofactorauth/otp/verify", code, token);

    /// <summary>The account behind the current cookies, or null when the session is gone.</summary>
    public async Task<(ApiAuthUser? User, HttpStatusCode Status)> GetCurrentUserAsync(CancellationToken token)
    {
        using var response = await _http.GetAsync("auth/user", token);
        ReportUnauthorized(response);
        if (!response.IsSuccessStatusCode)
            return (null, response.StatusCode);

        var user = Deserialize(await response.Content.ReadAsStringAsync(token),
            VrchatJsonContext.Default.ApiAuthUser);

        return (user, response.StatusCode);
    }

    /// <summary>The instance at <paramref name="location" /> (<c>wrld_…:instance</c>).</summary>
    public async Task<(ApiInstance? Instance, string? Error)> GetInstanceAsync(string location,
        CancellationToken token)
    {
        using var response = await _http.GetAsync(new Uri(BaseUri, $"instances/{location}"), token);
        ReportUnauthorized(response);
        var body = await response.Content.ReadAsStringAsync(token);

        if (!response.IsSuccessStatusCode)
            return (null, Describe(response.StatusCode, body));

        return (Deserialize(body, VrchatJsonContext.Default.ApiInstance), null);
    }

    /// <summary>One player's profile. This endpoint is tightly rate limited, so callers must cache.</summary>
    public async Task<(ApiUser? User, string? Error)> GetUserAsync(string userId, CancellationToken token)
    {
        using var response = await _http.GetAsync(new Uri(BaseUri, $"users/{Uri.EscapeDataString(userId)}"), token);
        ReportUnauthorized(response);
        var body = await response.Content.ReadAsStringAsync(token);

        if (!response.IsSuccessStatusCode)
            return (null, Describe(response.StatusCode, body));

        return (Deserialize(body, VrchatJsonContext.Default.ApiUser), null);
    }

    /// <summary>
    ///     One uploaded file. An avatar image is named <c>Avatar - &lt;name&gt; - Image - &lt;date&gt;</c>,
    ///     which is how the avatar's name is known without a third-party database.
    /// </summary>
    public async Task<(ApiFile? File, HttpStatusCode Status)> GetFileAsync(string fileId, CancellationToken token)
    {
        using var response = await _http.GetAsync(new Uri(BaseUri, $"file/{Uri.EscapeDataString(fileId)}"), token);
        ReportUnauthorized(response);
        if (!response.IsSuccessStatusCode)
        {
            Logger.Debug("File lookup {FileId} answered {Status}", fileId, response.StatusCode);
            return (null, response.StatusCode);
        }

        var body = await response.Content.ReadAsStringAsync(token);
        return (Deserialize(body, VrchatJsonContext.Default.ApiFile), response.StatusCode);
    }

    /// <summary>
    ///     The friend requests, as notifications. VRChat has two notification APIs and its own
    ///     <c>type</c> filter is unreliable, so the lists are fetched whole and filtered here.
    ///     <c>RateLimited</c> is set when VRChat answers 429, so the caller can back off.
    /// </summary>
    public async Task<(ApiNotification[]? Notifications, bool RateLimited)> GetFriendRequestsAsync(
        CancellationToken token)
    {
        // The visible v1 list is the only one that says what is still pending.
        var (pending, limited) = await FetchAsync("auth/user/notifications?hidden=false", token);
        if (limited)
            return (null, true);
        if (pending is null)
            return (null, false);

        var requests = new Dictionary<string, ApiNotification>();

        foreach (var notification in pending)
            if (FriendRequestId(notification) is { } id)
                requests[id] = notification;

        // The hidden and v2 lists only add history; a failure there must not stop the poll.
        foreach (var path in new[]
                 {
                     "auth/user/notifications?hidden=true", "notifications"
                 })
        {
            var (items, rateLimited) = await FetchAllAsync(path, token);
            if (rateLimited)
                return (null, true);

            foreach (var notification in items)
                if (FriendRequestId(notification) is { } id)
                    requests.TryAdd(id, notification with
                    {
                        Hidden = true
                    });
        }

        return ([.. requests.Values], false);
    }

    private static string? FriendRequestId(ApiNotification notification) =>
        notification is { Type: "friendRequest", Id: { Length: > 0 } id } ? id : null;

    private async Task<(ApiNotification[] Items, bool RateLimited)> FetchAllAsync(string path, CancellationToken token)
    {
        var all = new List<ApiNotification>();

        for (var offset = 0; offset < 500; offset += 100)
        {
            var separator = path.Contains('?') ? '&' : '?';
            var (page, rateLimited) = await FetchAsync($"{path}{separator}n=100&offset={offset}", token);
            if (rateLimited)
                return ([.. all], true);
            if (page is null)
                break;

            all.AddRange(page);

            if (page.Length < 100)
                break;
        }

        return ([.. all], false);
    }

    private async Task<(ApiNotification[]? Items, bool RateLimited)> FetchAsync(string path, CancellationToken token)
    {
        var attempt = await Try.Run(async () =>
        {
            using var response = await _http.GetAsync(path, token);
            ReportUnauthorized(response);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                return (Items: (ApiNotification[]?)null, RateLimited: true);
            if (!response.IsSuccessStatusCode)
                return (Items: (ApiNotification[]?)null, RateLimited: false);

            return (Items: Deserialize(await response.Content.ReadAsStringAsync(token),
                VrchatJsonContext.Default.ApiNotificationArray), RateLimited: false);
        });

        return attempt
            .OnFailure(ex => Logger.Warning(ex, "Notifications request {Path} failed", path))
            .GetOrElse(_ => ((ApiNotification[]?)null, false));
    }

    /// <summary>The public profile of a user; <c>users/{id}</c> does not include the bio for non-friends.</summary>
    public async Task<ApiPublicProfile?> GetPublicProfileAsync(string userId, CancellationToken token)
    {
        using var response = await _http.GetAsync(new Uri(BaseUri, $"profile/{Uri.EscapeDataString(userId)}"),
            token);
        ReportUnauthorized(response);
        if (!response.IsSuccessStatusCode)
            return null;

        return Deserialize(await response.Content.ReadAsStringAsync(token),
            VrchatJsonContext.Default.ApiPublicProfile);
    }

    /// <summary>Hides a friend request notification (VRChat's "reject").</summary>
    public async Task<bool> HideFriendRequestAsync(string notificationId, CancellationToken token)
    {
        using var response = await _http.PutAsync(
            $"auth/user/notifications/{Uri.EscapeDataString(notificationId)}/hide", null, token);
        ReportUnauthorized(response);
        return response.IsSuccessStatusCode;
    }

    /// <summary>Adds a player moderation: <c>block</c>, <c>interactOff</c> or <c>muteChat</c>.</summary>
    public async Task<bool> ModerateUserAsync(string userId, string type, CancellationToken token)
    {
        using var content = Json(JsonSerializer.Serialize(new(userId, type),
            VrchatJsonContext.Default.ApiModerationRequest));
        using var response = await _http.PostAsync("auth/user/playermoderations", content, token);
        ReportUnauthorized(response);

        if (!response.IsSuccessStatusCode)
            Logger.Warning("Moderation {Type} for {UserId} answered {Status}", type, userId, response.StatusCode);

        return response.IsSuccessStatusCode;
    }

    /// <summary>Removes a player moderation: <c>unblock</c>, <c>interactOn</c> or <c>unmuteChat</c>.</summary>
    public async Task<bool> UnmoderateUserAsync(string userId, string type, CancellationToken token)
    {
        using var content = Json(JsonSerializer.Serialize(new(userId, type),
            VrchatJsonContext.Default.ApiModerationRequest));
        using var response = await _http.PutAsync("auth/user/unplayermoderate", content, token);
        ReportUnauthorized(response);
        return response.IsSuccessStatusCode;
    }

    /// <summary>
    ///     Reports a user for client modding, which is VRChat's <c>hacking</c> reason. The category is
    ///     read from <c>GET config</c> (currently <c>behavior</c>), so a config change cannot leave the
    ///     request pointing at a category that no longer accepts the reason. It is a plain API call, so
    ///     neither VRChat nor an instance has to be running. VRChat keeps one report per reported user,
    ///     so a refusal is final and is not an error.
    /// </summary>
    public async Task<ReportResult> ReportUserAsync(string userId, CancellationToken token)
    {
        var (category, reason) = await ClientModerationReportAsync(token);
        using var content = Json(JsonSerializer.Serialize(new("user", category, reason, userId, null),
            VrchatJsonContext.Default.ApiReportRequest));
        using var response = await _http.PostAsync("moderationReports", content, token);
        ReportUnauthorized(response);

        if (response.IsSuccessStatusCode)
            return ReportResult.Sent;

        var body = await response.Content.ReadAsStringAsync(token);

        // A client error is the server's final answer: that user was already reported by this account.
        // Rate limiting and server errors are the only ones another attempt can help with.
        if (response.StatusCode is not HttpStatusCode.TooManyRequests && (int)response.StatusCode < 500)
        {
            Logger.Information("Report for {UserId} was refused with {Status}: {Body}", userId,
                response.StatusCode, body);
            return ReportResult.Refused;
        }

        Logger.Warning("Reporting {UserId} failed with {Status}: {Body}", userId, response.StatusCode, body);
        return ReportResult.Failed;
    }

    /// <summary>
    ///     The user category and reason that mean client modding. VRChat exposes its report types in
    ///     <c>GET config</c>; the <c>hacking</c> reason is preferred under <c>behavior</c>, then anywhere
    ///     in the user report options. Without a config answer the previous defaults are kept.
    /// </summary>
    private async Task<(string Category, string Reason)> ClientModerationReportAsync(CancellationToken token)
    {
        const string fallbackCategory = "behavior";
        const string reason = "hacking";

        if (_config is null || DateTimeOffset.UtcNow - _configAt > ConfigLifetime)
        {
            var attempt = await Try.Run(async () =>
            {
                using var response = await _http.GetAsync(new Uri(BaseUri, "config"), token);
                if (!response.IsSuccessStatusCode)
                    return null;

                return Deserialize(await response.Content.ReadAsStringAsync(token),
                    VrchatJsonContext.Default.ApiConfig);
            });

            if (attempt.TryGet(out var config) && config is not null)
            {
                _config = config;
                _configAt = DateTimeOffset.UtcNow;
            }
            else if (attempt.Exception is { } exception)
            {
                Logger.Debug(exception, "Could not read the report options from VRChat config");
            }
        }

        if (_config?.ReportOptions is { } options && options.TryGetValue("user", out var categories))
        {
            if (categories.TryGetValue(fallbackCategory, out var preferred) && preferred.Contains(reason))
                return (fallbackCategory, reason);

            foreach (var (category, reasons) in categories)
                if (reasons.Contains(reason))
                    return (category, reason);
        }

        return (fallbackCategory, reason);
    }

    /// <summary>
    ///     Creates a new instance of a world. The home location is only a world id, while a self-invite
    ///     needs <c>worldId:instanceId</c>, so going home opens an instance of the home world first.
    /// </summary>
    public async Task<string?> CreateInstanceAsync(string worldId, string ownerId, CancellationToken token)
    {
        // The home instance type is a client setting, not part of the API; try the common ones.
        foreach (var type in new[]
                 {
                     "hidden", "private", "friends"
                 })
            if (await CreateInstanceAsync(worldId, ownerId, type, token) is { Length: > 0 } location)
                return location;

        return null;
    }

    private async Task<string?> CreateInstanceAsync(string worldId, string ownerId, string type,
        CancellationToken token)
    {
        using var content = Json(JsonSerializer.Serialize(
            new(worldId, type, "us", ownerId, false),
            VrchatJsonContext.Default.ApiCreateInstanceRequest));
        using var response = await _http.PostAsync("instances", content, token);
        ReportUnauthorized(response);
        var body = await response.Content.ReadAsStringAsync(token);

        if (!response.IsSuccessStatusCode)
        {
            Logger.Warning("Creating a {Type} instance of {WorldId} answered {Status}: {Body}", type, worldId,
                response.StatusCode, body);
            return null;
        }

        var instance = Deserialize(body, VrchatJsonContext.Default.ApiInstance);
        return instance?.Location ??
               (instance is { WorldId: { Length: > 0 } id, InstanceId: { Length: > 0 } instanceId }
                   ? $"{id}:{instanceId}"
                   : null);
    }

    /// <summary>Starts a device (QR) sign-in; the account is approved in a browser or the VRChat app.</summary>
    public async Task<ApiDeviceCode?> StartDeviceAsync(CancellationToken token)
    {
        using var content = Json("{}");
        using var response = await _http.PostAsync("auth/device/code", content, token);
        if (!response.IsSuccessStatusCode)
            return null;

        return Deserialize(await response.Content.ReadAsStringAsync(token),
            VrchatJsonContext.Default.ApiDeviceCode);
    }

    /// <summary>
    ///     One poll of a device sign-in. Returns the account once it was approved, or the reason it is
    ///     not ready yet (<c>authorization_pending</c>, <c>slow_down</c>, <c>expired_token</c>).
    /// </summary>
    public async Task<(bool Approved, string? Reason)> PollDeviceAsync(string deviceCode, CancellationToken token)
    {
        using var content = Json(JsonSerializer.Serialize(new(deviceCode),
            VrchatJsonContext.Default.ApiDeviceStatusRequest));
        using var response = await _http.PostAsync("auth/device/status", content, token);
        var body = await response.Content.ReadAsStringAsync(token);

        if (!response.IsSuccessStatusCode)
            return (false, response.StatusCode switch
            {
                // VRChat reports "still waiting" as a bad request, like the OAuth device flow it copies.
                HttpStatusCode.BadRequest => "pending",
                HttpStatusCode.TooManyRequests => "rate_limited",
                _ => Describe(response.StatusCode, body)
            });

        var status = Deserialize(body, VrchatJsonContext.Default.ApiDeviceStatus);
        return (status?.User is not null, status?.User is null ? "authorization_pending" : null);
    }

    /// <summary>Ends the session on VRChat's side. Best effort: the local state is cleared either way.</summary>
    public async Task LogoutAsync(CancellationToken token)
    {
        try
        {
            using var response = await _http.PostAsync("auth/logout", null, token);
            Logger.Debug("VRChat sign-out answered {Status}", response.StatusCode);
        }
        catch (Exception ex)
        {
            Logger.Debug(ex, "VRChat sign-out request failed");
        }
    }

    public CookieRecord[] ExportCookies() =>
    [
        .. _cookies.GetCookies(BaseUri)
            .Select(cookie => new CookieRecord(cookie.Name, cookie.Value, cookie.Domain, cookie.Path,
                new(cookie.Expires.ToUniversalTime()), cookie.Secure, cookie.HttpOnly))
    ];

    public void ImportCookies(IEnumerable<CookieRecord> cookies)
    {
        ResetCookies();

        foreach (var record in cookies)
        {
            var cookie = new Cookie(record.Name, record.Value, record.Path ?? "/", record.Domain ?? BaseUri.Host)
            {
                Secure = record.Secure,
                HttpOnly = record.HttpOnly
            };

            if (record.Expires > DateTimeOffset.UnixEpoch)
                cookie.Expires = record.Expires.UtcDateTime;

            try
            {
                _cookies.Add(cookie);
            }
            catch (CookieException ex)
            {
                Logger.Warning(ex, "Skipping an unusable stored cookie {Name}", record.Name);
            }
        }
    }

    public void ResetCookies()
    {
        _http.Dispose();
        Build();
    }

    /// <summary>Lets the owning auth service expire the session on the first rejected request.</summary>
    private void ReportUnauthorized(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            Unauthorized?.Invoke();
    }

    private void Build()
    {
        _cookies = new();

        var handler = new SocketsHttpHandler
        {
            UseCookies = true,
            CookieContainer = _cookies,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(15)
        };

        _http = new(handler)
        {
            BaseAddress = BaseUri,
            Timeout = TimeSpan.FromSeconds(30)
        };

        _http.DefaultRequestHeaders.UserAgent.ParseAdd(
            $"AntiBot/{AppIdentity.Version} ({AppIdentity.Platform})");
        _http.DefaultRequestHeaders.Accept.Add(new("application/json"));
    }

    private async Task<bool> VerifyAsync(string path, string code, CancellationToken token)
    {
        using var content = Json(JsonSerializer.Serialize(new(code),
            VrchatJsonContext.Default.ApiCodeRequest));
        using var response = await _http.PostAsync(path, content, token);
        if (!response.IsSuccessStatusCode)
            return false;

        var body = await response.Content.ReadAsStringAsync(token);
        return Deserialize(body, VrchatJsonContext.Default.ApiVerifyResult)?.Verified == true;
    }

    private static ByteArrayContent Json(string json)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(json));
        content.Headers.ContentType = new("application/json")
        {
            CharSet = "utf-8"
        };
        return content;
    }

    private static T? Deserialize<T>(string body, JsonTypeInfo<T> type) =>
        Try.Run(() => JsonSerializer.Deserialize(body, type)).GetOrNull();

    /// <summary>Reads VRChat's own message, because a wrong password and an email challenge both use 401.</summary>
    private static LoginFailure Classify(string body)
    {
        var message = Try.Run(() =>
                JsonSerializer.Deserialize(body, VrchatJsonContext.Default.ApiErrorBody)?.Error?.Message)
            .GetOrNull();

        if (message is not { Length: > 0 })
            return LoginFailure.Other;

        if (message.Contains("Invalid Username/Email or Password", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("Invalid Credentials", StringComparison.OrdinalIgnoreCase))
            return LoginFailure.WrongPassword;

        if (message.Contains("Check your email", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("login code", StringComparison.OrdinalIgnoreCase))
            return LoginFailure.EmailConfirmation;

        return LoginFailure.Other;
    }

    /// <summary>Turns an error response into something the account page can show.</summary>
    private static string Describe(HttpStatusCode status, string body)
    {
        var message = Try.Run(() =>
                JsonSerializer.Deserialize(body, VrchatJsonContext.Default.ApiErrorBody)?.Error?.Message)
            .GetOrNull();

        return status switch
        {
            HttpStatusCode.Unauthorized => Localization.Get("error.auth_unauthorized"),
            HttpStatusCode.Forbidden => Localization.Get("error.auth_forbidden"),
            HttpStatusCode.TooManyRequests => Localization.Get("error.auth_rate_limited"),
            _ => message is { Length: > 0 }
                ? message
                : Localization.Get("error.vrchat_status").Replace("{status}", ((int)status).ToString())
        };
    }
}
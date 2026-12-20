using System.Text.Json.Serialization;

namespace AntiBot.Models;

// VRChat's own response shapes. Only the fields AntiBot reads are declared; the rest of the payload is
// ignored. They are internal because nothing outside the API client should depend on them.

internal sealed record ApiAuthUser(
    string? Id,
    string? DisplayName,
    string? CurrentAvatarImageUrl,
    string? CurrentAvatarThumbnailImageUrl,
    string? IconUrl,
    string? UserIcon,
    string? ProfilePicOverride,
    string? ProfilePicOverrideThumbnail,
    string? Status,
    string? StatusDescription,
    string? Location,
    string? HomeLocation,
    string[]? RequiresTwoFactorAuth)
{
    /// <summary>
    ///     The OpenAPI model spells this <c>home_location</c>, while the live API returns
    ///     <c>homeLocation</c>; keep both so going home never depends on which one arrives.
    /// </summary>
    [JsonPropertyName("home_location")]
    public string? HomeLocationLegacy { get; init; }
}

internal sealed record ApiWorld(string? Id, string? Name, string? ThumbnailImageUrl, string? ImageUrl);

internal sealed record ApiInstanceUser(
    string? Id,
    string? DisplayName,
    string? CurrentAvatarThumbnailImageUrl,
    string? Status,
    string? StatusDescription);

internal sealed record ApiUser(
    string? Id,
    string? DisplayName,
    string? CurrentAvatarImageUrl,
    string? CurrentAvatarThumbnailImageUrl,
    string? IconUrl,
    string? ProfilePicOverride,
    string? ProfilePicOverrideThumbnail,
    string? Status,
    string? StatusDescription,
    string? Pronouns,
    string? Bio,
    [property: JsonPropertyName("date_joined")]
    string? DateJoined,
    string[]? Tags,
    string? Platform,
    [property: JsonPropertyName("last_platform")]
    string? LastPlatform,
    [property: JsonPropertyName("last_activity")]
    string? LastActivity,
    bool? IsFriend);

/// <summary>One uploaded file; an avatar image's name carries the avatar name.</summary>
internal sealed record ApiFile(
    string? Id,
    string? Name,
    string? OwnerId,
    string[]? Tags);

/// <summary>The public profile, which is the only place the bio is exposed for non-friends.</summary>
internal sealed record ApiPublicProfile(string? Id, string? Bio);

/// <summary>One notification; a friend request carries the sender's id and name.</summary>
internal sealed record ApiNotification(
    string? Id,
    string? Type,
    string? SenderUserId,
    string? SenderUsername,
    [property: JsonPropertyName("created_at")]
    string? CreatedAtLegacy,
    [property: JsonPropertyName("createdAt")]
    string? CreatedAtV2,
    bool? Seen,
    bool Hidden = false)
{
    /// <summary>The v1 API writes <c>created_at</c>, the v2 one <c>createdAt</c>.</summary>
    [JsonIgnore]
    public string? CreatedAt => CreatedAtV2 ?? CreatedAtLegacy;
}

internal sealed record ApiInstance(
    string? Id,
    string? Location,
    string? WorldId,
    string? InstanceId,
    string? Name,
    string? DisplayName,
    int? UserCount,
    int? Capacity,
    string? Type,
    string? Region,
    string? OwnerId,
    string? ShortName,
    bool? RoleRestricted,
    bool? AgeGate,
    ApiWorld? World,
    ApiInstanceUser[]? Users);

/// <summary>Body for <c>POST instances</c>, used to open the home world when going home.</summary>
internal sealed record ApiCreateInstanceRequest(
    [property: JsonPropertyName("worldId")]
    string WorldId,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("region")] string Region,
    [property: JsonPropertyName("ownerId")]
    string OwnerId,
    [property: JsonPropertyName("canRequestInvite")]
    bool CanRequestInvite);

internal sealed record ApiErrorBody(ApiError? Error);

internal sealed record ApiError(string? Message, int? StatusCode);

internal sealed record ApiVerifyResult(bool? Verified);

internal sealed record ApiCodeRequest(string Code);

internal sealed record ApiDeviceCode(
    string? DeviceCode,
    string? VerificationUrlComplete,
    int? Interval,
    int? ExpiresIn);

internal sealed record ApiDeviceStatus(ApiAuthUser? User);

internal sealed record ApiDeviceStatusRequest(string DeviceCode);

/// <summary>One player moderation, e.g. <c>block</c>, <c>interactOff</c> or <c>muteChat</c>.</summary>
internal sealed record ApiModerationRequest(
    [property: JsonPropertyName("moderated")]
    string Moderated,
    [property: JsonPropertyName("type")] string Type);

/// <summary>
///     Body for <c>POST moderationReports</c>. VRChat validates the category and reason against
///     <c>GET config</c>; the client-modding report is the <c>hacking</c> reason, currently under the
///     <c>behavior</c> category.
/// </summary>
internal sealed record ApiReportRequest(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("category")]
    string Category,
    [property: JsonPropertyName("reason")] string Reason,
    [property: JsonPropertyName("contentId")]
    string ContentId,
    string? Description);

/// <summary>The part of <c>GET config</c> the report request is validated against.</summary>
internal sealed record ApiConfig(
    Dictionary<string, Dictionary<string, string[]>>? ReportOptions);

/// <summary>One avatar from an external avatar database, looked up by its image file id.</summary>
internal sealed record AvatarLookup(string? Id, string? Name, string? AvatarName, string? ImageUrl)
{
    /// <summary>Providers disagree on the field: avtrdb uses <c>name</c>, vrcdb <c>avatarName</c>.</summary>
    public string? ResolvedName => !string.IsNullOrEmpty(Name) ? Name : AvatarName;
}

/// <summary>One entry of the session cookie jar, as it is written to disk.</summary>
internal sealed record CookieRecord(
    string Name,
    string Value,
    string? Domain,
    string? Path,
    DateTimeOffset Expires,
    bool Secure,
    bool HttpOnly);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ApiAuthUser))]
[JsonSerializable(typeof(ApiInstance))]
[JsonSerializable(typeof(ApiCreateInstanceRequest))]
[JsonSerializable(typeof(ApiUser))]
[JsonSerializable(typeof(ApiFile))]
[JsonSerializable(typeof(ApiPublicProfile))]
[JsonSerializable(typeof(ApiNotification[]))]
[JsonSerializable(typeof(ApiErrorBody))]
[JsonSerializable(typeof(ApiVerifyResult))]
[JsonSerializable(typeof(ApiCodeRequest))]
[JsonSerializable(typeof(ApiDeviceCode))]
[JsonSerializable(typeof(ApiDeviceStatus))]
[JsonSerializable(typeof(ApiDeviceStatusRequest))]
[JsonSerializable(typeof(ApiConfig))]
[JsonSerializable(typeof(ApiModerationRequest))]
[JsonSerializable(typeof(ApiReportRequest))]
[JsonSerializable(typeof(AvatarLookup))]
[JsonSerializable(typeof(CookieRecord[]))]
internal sealed partial class VrchatJsonContext : JsonSerializerContext;
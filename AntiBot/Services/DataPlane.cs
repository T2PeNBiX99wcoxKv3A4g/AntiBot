using System.Globalization;
using System.Text;
using AntiBot.Models;
using Photino.NET;
using PhotinoNetUtils.Hosting;
using PhotinoNetUtils.Messaging;

namespace AntiBot.Services;

/// <summary>
///     The data plane: every list the window draws is fetched from the app's own origin as a binary
///     <see cref="DataBlock" />, instead of being pushed through the message bridge as JSON. The
///     bridge still carries the commands, because they are requests and answers, not data.
/// </summary>
/// <remarks>
///     <para>
///         The routes answer in process, under <c>/data/</c> on the scheme the page was loaded from,
///         so there is no second server, no port and no token to keep in step with it. A page served
///         by the Vite dev server reaches the same routes through the dev host in a debug build.
///     </para>
///     <para>
///         Blocks are built on a worker thread and answered on the request the browser left open, so
///         building a large list never holds the thread that asked for it.
///     </para>
/// </remarks>
internal static class DataPlane
{
    /// <summary>Kinds, so the decoder can tell the blocks apart.</summary>
    public const ushort InstanceKind = 1;

    public const ushort OperationsKind = 2;
    public const ushort LogKind = 3;
    public const ushort RequestsKind = 4;
    public const ushort BatchPreviewKind = 5;
    public const ushort BatchStateKind = 6;
    public const ushort BotsKind = 7;
    public const ushort CommunityKind = 8;

    private const int DefaultLogLines = 5000;
    private const int MaxLogLines = 20_000;

    private const int LocalFlag = 1;
    private const int FriendFlag = 2;
    private const int RobotFlag = 4;
    private const int WhitelistFlag = 8;
    private const int ProfileLoadedFlag = 16;
    private const int AvatarLoadedFlag = 32;

    /// <summary>The prefix the interface fetches every list from.</summary>
    public static string BaseUrl =>
#if DEBUG
        // The dev server proxies /data to the host a debug build starts; there is no scheme there.
        AppServer.DataUrl;
#else
        $"{WindowManager.AppScheme}://app/data";
#endif

    /// <summary>
    ///     Answers one request under <c>/data/</c>. <paramref name="route" /> is the path with that
    ///     prefix removed, and a null answer means the route does not exist.
    /// </summary>
    public static async Task<PhotinoResourceResponse?> AnswerAsync(string method, string route, string query,
                                                                   ReadOnlyMemory<byte> body)
    {
        var path = route.Trim('/');
        var slash = path.IndexOf('/');
        var name = slash < 0 ? path : path[..slash];
        var rest = slash < 0 ? "" : path[(slash + 1)..];

        switch (name)
        {
            case "instance": return Block(Instance());
            case "operations": return Block(Operations());
            case "requests": return Block(Requests());
            case "bots": return Block(Bots());
            case "community": return Block(Community());
            case "batch-state": return Block(BatchState());
            case "log": return Block(Log(query));
            case "avatar": return Avatar(Uri.UnescapeDataString(rest));

            case "batch-preview":
                if (!string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase))
                    return AppSchemeServer.Error(405, "Method Not Allowed");

                return Block(await PreviewAsync(body));
        }

        return AppSchemeServer.Error(404, "Not Found");
    }

    /// <summary>
    ///     One block, with the row count the page uses for paging. The bytes are handed to the browser
    ///     as a response body, so nothing is base64-encoded and nothing is parsed twice.
    /// </summary>
    private static PhotinoResourceResponse Block(DataBlock block) => Block(block.Build(), block.Count);

    private static PhotinoResourceResponse Block(byte[] bytes, int total) =>
        new()
        {
            Headers =
                $"Content-Type: {DataBlock.ContentType}\r\nCache-Control: no-cache\r\n" +
                $"{DataBlock.TotalHeader}: {total.ToString(CultureInfo.InvariantCulture)}",
            Body = new MemoryStream(bytes)
        };

    /// <summary>The cached account picture, streamed from disk by the native layer.</summary>
    private static PhotinoResourceResponse? Avatar(string dir)
    {
        var file = AccountStore.AvatarFile(dir);

        if (file is not { Length: > 0 } || !File.Exists(file))
            return AppSchemeServer.Error(404, "Not Found");

        return new PhotinoResourceResponse
        {
            Headers = $"Content-Type: {MimeOf(file)}\r\nCache-Control: no-cache",
            FilePath = file
        };
    }

    /// <summary>Who is in the instance, and which instance that is.</summary>
    private static DataBlock Instance()
    {
        var snapshot = InstanceService.Instance.DataSnapshot;

        var block = new DataBlock(InstanceKind)
            .Meta("running", snapshot.Running ? "1" : "0")
            .Meta("world", snapshot.World)
            .Meta("instance", snapshot.Instance)
            .Meta("source", snapshot.Source)
            .Meta("worldName", snapshot.WorldName)
            .Meta("userCount", snapshot.UserCount.ToString(CultureInfo.InvariantCulture))
            .Meta("capacity", snapshot.Capacity.ToString(CultureInfo.InvariantCulture))
            .Meta("worldId", snapshot.WorldId)
            .Meta("worldThumbnail", snapshot.WorldThumbnail)
            .Meta("instanceType", snapshot.InstanceType)
            .Meta("instanceRegion", snapshot.InstanceRegion)
            .Meta("instanceOwnerId", snapshot.InstanceOwnerId)
            .Meta("instanceShortName", snapshot.InstanceShortName)
            .Meta("instanceNumber", snapshot.InstanceNumber)
            .Meta("instanceDisplayName", snapshot.InstanceDisplayName)
            .Meta("instanceRestricted", snapshot.InstanceRestricted ? "1" : "0")
            .Meta("instanceAgeGated", snapshot.InstanceAgeGated ? "1" : "0");

        UserColumns(block);

        foreach (var user in snapshot.Users)
            block.Row(Text(user), Numbers(user));

        return block;
    }

    /// <summary>A friend request, with its sender described exactly like an instance player.</summary>
    private static DataBlock Requests()
    {
        var requests = FriendRequestService.Instance.DataRequests;

        var block = new DataBlock(RequestsKind)
            .Text("id")
            .Text("userId")
            .Text("createdAt")
            .Number("active")
            .Number("rejected")
            .Number("firstSeen");

        UserColumns(block, "user.");

        foreach (var request in requests)
        {
            var text = new List<string> { request.Id, request.UserId, request.CreatedAt };
            text.AddRange(Text(request.User));

            var numbers = new List<double> { request.Active ? 1 : 0, request.Rejected ? 1 : 0, request.FirstSeen };
            numbers.AddRange(Numbers(request.User));

            block.Row([.. text], [.. numbers]);
        }

        return block;
    }

    /// <summary>Every account the scoring has called a bot, newest sighting first.</summary>
    private static DataBlock Bots()
    {
        var bots = BotListService.Instance.DataEntries;

        var block = new DataBlock(BotsKind)
            .Meta("count", bots.Length.ToString(CultureInfo.InvariantCulture))
            .Text("userId")
            .Text("name")
            .Text("trust")
            .Text("platform")
            .Text("dateJoined")
            .Text("avatar")
            .Text("reasons")
            .Number("threat")
            .Number("firstSeen")
            .Number("lastSeen")
            .Number("sightings");

        foreach (var bot in bots)
            block.Row(
            [
                bot.UserId, bot.DisplayName, bot.Trust ?? "", bot.Platform ?? "", bot.DateJoined ?? "",
                bot.AvatarUrl ?? "", Reasons(bot.Reasons)
            ],
                bot.Threat, bot.FirstSeen, bot.LastSeen, bot.Sightings);

        return block;
    }

    /// <summary>The downloaded shared list; its rows can also drive the automatic actions.</summary>
    private static DataBlock Community()
    {
        var snapshot = CommunityService.Instance.DataSnapshot;

        var block = new DataBlock(CommunityKind)
            .Meta("count", snapshot.Bots.Count.ToString(CultureInfo.InvariantCulture))
            .Meta("updatedAt", snapshot.UpdatedAt)
            .Text("userId")
            .Text("name")
            .Text("trust")
            .Text("platform")
            .Text("firstSeen")
            .Text("lastSeen")
            .Text("reasons")
            .Number("threat")
            .Number("sightings");

        foreach (var bot in snapshot.Bots)
            block.Row(
            [
                bot.UserId, bot.DisplayName, bot.Trust ?? "", bot.Platform ?? "",
                bot.FirstSeen ?? "", bot.LastSeen ?? "",
                string.Join('\u001f', bot.Reasons)
            ],
                bot.Threat, bot.Sightings);

        return block;
    }

    /// <summary>The player columns, shared by the instance list and the friend requests.</summary>
    private static void UserColumns(DataBlock block, string prefix = "") =>
        block.Text($"{prefix}userId")
            .Text($"{prefix}name")
            .Text($"{prefix}trust")
            .Text($"{prefix}status")
            .Text($"{prefix}statusText")
            .Text($"{prefix}pronouns")
            .Text($"{prefix}platform")
            .Text($"{prefix}joined")
            .Text($"{prefix}icon")
            .Text($"{prefix}avatarName")
            .Text($"{prefix}dateJoined")
            .Text($"{prefix}bio")
            .Text($"{prefix}reasons")
            .Number($"{prefix}threat")
            .Number($"{prefix}flags");

    private static string[] Text(InstanceUser user) =>
    [
        user.UserId,
        user.Name,
        user.Trust ?? "",
        user.Status ?? "",
        user.StatusDescription ?? "",
        user.Pronouns ?? "",
        user.Platform ?? "",
        user.JoinedAt,
        user.IconUrl ?? user.AvatarUrl ?? "",
        user.AvatarName ?? "",
        user.DateJoined ?? "",
        user.Bio ?? "",
        Reasons(user.ThreatReasons)
    ];

    private static double[] Numbers(InstanceUser user) => [user.Threat, Flags(user)];

    /// <summary>Every automatic action, newest first.</summary>
    private static DataBlock Operations()
    {
        var entries = OperationService.Instance.DataEntries;

        var block = new DataBlock(OperationsKind)
            .Text("kind")
            .Text("userId")
            .Text("displayName")
            .Text("detail")
            .Text("avatar")
            .Number("id")
            .Number("at")
            .Number("undone");

        foreach (var entry in entries)
            block.Row(
                [entry.Kind, entry.UserId, entry.DisplayName, entry.Detail, entry.AvatarUrl ?? ""],
                entry.Id,
                entry.At,
                entry.Undone ? 1 : 0);

        return block;
    }

    /// <summary>The log lines the viewer is missing, plus whether VRChat is running.</summary>
    private static DataBlock Log(string query)
    {
        var after = ReadNumber(query, "after", 0);
        var limit = (int)Math.Clamp(ReadNumber(query, "limit", DefaultLogLines), 1, MaxLogLines);
        var page = VrchatLogService.Instance.DataPage(after, limit);

        var block = new DataBlock(LogKind)
            .Meta("exists", page.Exists ? "1" : "0")
            .Meta("running", page.Running ? "1" : "0")
            .Meta("generation", page.Generation.ToString(CultureInfo.InvariantCulture))
            .Text("time")
            .Text("level")
            .Text("message")
            .Number("id");

        foreach (var line in page.Lines)
            block.Row([line.Time, line.Level, line.Message], line.Id);

        return block;
    }

    /// <summary>The users the pasted links point at, for the batch page's preview.</summary>
    private static async Task<DataBlock> PreviewAsync(ReadOnlyMemory<byte> body)
    {
        var text = body.IsEmpty ? "" : Encoding.UTF8.GetString(body.Span);
        var preview = await BatchService.Instance.ParseDataAsync(text, CancellationToken.None);

        var block = new DataBlock(BatchPreviewKind)
            .Meta("invalid", string.Join('\u001f', preview.Invalid))
            .Meta("error", preview.Error ?? "");

        UserColumns(block);

        foreach (var user in preview.Users)
            block.Row(Text(user), Numbers(user));

        return block;
    }

    /// <summary>The running batch, or the last one that finished.</summary>
    private static DataBlock BatchState()
    {
        var state = BatchService.Instance.StateData();

        var block = new DataBlock(BatchStateKind)
            .Meta("running", state.Running ? "1" : "0")
            .Meta("done", state.Done.ToString(CultureInfo.InvariantCulture))
            .Meta("total", state.Total.ToString(CultureInfo.InvariantCulture))
            .Meta("failed", state.Failed.ToString(CultureInfo.InvariantCulture))
            .Meta("cancelled", state.Cancelled ? "1" : "0")
            .Meta("error", state.Error ?? "")
            .Meta("actions", string.Join('\u001f', state.Actions))
            .Text("userId")
            .Text("error")
            .Number("ok");

        foreach (var outcome in state.Outcomes)
            block.Row([outcome.UserId, outcome.Error ?? ""], outcome.Ok ? 1 : 0);

        return block;
    }

    /// <summary>The reasons as one string: text, weight and detail, separated by unit separators.</summary>
    private static string Reasons(ThreatReason[]? reasons) =>
        reasons is { Length: > 0 }
            ? string.Join('\u001f', reasons.Select(reason => $"{reason.Text}|{reason.Weight}|{reason.Detail}"))
            : "";

    private static double Flags(InstanceUser user) =>
        (double)((user.Local ? LocalFlag : 0) |
                 (user.IsFriend ? FriendFlag : 0) |
                 (user.IsRobot ? RobotFlag : 0) |
                 (user.Whitelisted ? WhitelistFlag : 0) |
                 (user.ProfileLoaded ? ProfileLoadedFlag : 0) |
                 (user.AvatarLoaded ? AvatarLoadedFlag : 0));

    /// <summary>One integer from the query string, without allocating a whole collection for it.</summary>
    private static long ReadNumber(string query, string name, long fallback)
    {
        var rest = query.AsSpan().TrimStart('?');

        while (!rest.IsEmpty)
        {
            var length = rest.IndexOf('&');
            var part = length < 0 ? rest : rest[..length];
            rest = length < 0 ? [] : rest[(length + 1)..];

            var equals = part.IndexOf('=');

            if (equals <= 0 || !part[..equals].SequenceEqual(name))
                continue;

            return long.TryParse(Uri.UnescapeDataString(part[(equals + 1)..]), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var value)
                ? value
                : fallback;
        }

        return fallback;
    }

    private static string MimeOf(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        _ => "image/png"
    };
}

/// <summary>Answers <c>data.base</c>: where the window finds the routes above.</summary>
[Singleton]
internal partial class DataPlaneService
{
    private DataPlaneService() => NativeBridge.MessageReceived += HandleMessageAsync;

    private Task<NativeResponse?> HandleMessageAsync(NativeContext context) =>
        context.Request.Type == "data.base"
            ? Task.FromResult<NativeResponse?>(context.Reply("data.base.result",
                new DataBasePayload(DataPlane.BaseUrl)))
            : Task.FromResult<NativeResponse?>(null);
}

/// <summary>Body for <c>data.base</c>.</summary>
internal sealed record DataBasePayload(string Base);

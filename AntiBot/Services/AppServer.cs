#if DEBUG
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using PhotinoNetUtils.Hosting;
using Serilog;

namespace AntiBot.Services;

/// <summary>
///     The development data plane. A debug build loads its interface from the Vite dev server, which
///     cannot reach the app's scheme, so Vite forwards <c>/data</c> to this small loopback host. A
///     release build has no server at all: <see cref="AppSchemeServer" /> answers the same routes on
///     the page's own origin.
/// </summary>
internal static class AppServer
{
    /// <summary>The prefix for this run's data routes, or empty before the server started.</summary>
    public static string DataUrl { get; private set; } = "";

    public static StaticServer Start()
    {
        var server = StaticServer.Start(
            Constants.DataDirectory,
            typeof(AppServer).Assembly,
            "Resources/wwwroot",
            MapData,
            [],
            scheme: WindowManager.AppScheme,
            // The dev server proxies to a fixed port, which is why that port is not picked by the OS.
            useUnixSocket: false,
            port: 3201,
            // A path, not an absolute URL: the page resolves it against its own origin (Vite).
            relativeDataUrl: true);

        DataUrl = server.DataUrl;
        Log.Information("Dev data plane at {Url}", DataUrl);

        return server;
    }

    /// <summary>Hands every data route to the same code a release build answers with.</summary>
    private static void MapData(WebApplication app, string token) =>
        app.Map($"/data/{token}/{{**route}}", (Delegate)Respond);

    private static async Task Respond(HttpContext context, string route)
    {
        using var buffer = new MemoryStream();
        await context.Request.Body.CopyToAsync(buffer, context.RequestAborted);

        var response = await DataPlane.AnswerAsync(
            context.Request.Method, route, context.Request.QueryString.Value ?? "", buffer.ToArray());

        context.Response.StatusCode = response?.StatusCode ?? 404;

        foreach (var (name, value) in ParseHeaders(response?.Headers))
            context.Response.Headers[name] = value;

        if (response?.FilePath is { Length: > 0 } file)
        {
            await context.Response.SendFileAsync(file, context.RequestAborted);
            return;
        }

        if (response?.Body is { } body)
        {
            if (body.CanSeek)
                body.Position = 0;

            await body.CopyToAsync(context.Response.Body, context.RequestAborted);
        }
    }

    /// <summary>One "Name: value" per line, which is the shape a scheme answer uses.</summary>
    private static IEnumerable<(string Name, string Value)> ParseHeaders(string? headers)
    {
        foreach (var line in (headers ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = line.IndexOf(':');

            if (colon <= 0)
                continue;

            yield return (line[..colon].Trim(), line[(colon + 1)..].Trim());
        }
    }
}
#endif

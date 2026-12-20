using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using PhotinoNetUtils.Hosting;

namespace AntiBot.Services;

/// <summary>
///     Maps the data plane routes onto the shared static server: a release build reaches them
///     through <see cref="SchemeServer.ForwardData" /> on the app's own scheme, and a Debug build
///     through the Vite proxy on the fixed development port.
/// </summary>
internal static class DataRoutes
{
    public static void Map(WebApplication app, string token)
    {
        app.MapGet($"/data/{token}/instance", () => DataBlockResults.Block(DataPlane.Instance()));
        app.MapGet($"/data/{token}/operations", () => DataBlockResults.Block(DataPlane.Operations()));
        app.MapGet($"/data/{token}/requests", () => DataBlockResults.Block(DataPlane.Requests()));
        app.MapGet($"/data/{token}/bots", () => DataBlockResults.Block(DataPlane.Bots()));
        app.MapGet($"/data/{token}/batch-state", () => DataBlockResults.Block(DataPlane.BatchState()));
        app.MapGet($"/data/{token}/log", (HttpContext context) =>
            DataBlockResults.Block(DataPlane.Log(
                context.Request.Query["after"].ToString(),
                context.Request.Query["limit"].ToString())));
        app.MapGet($"/data/{token}/avatar/{{dir}}", Avatar);
        app.MapPost($"/data/{token}/batch-preview", (Delegate)PreviewAsync);
    }

    private static IResult Avatar(string dir)
    {
        var file = AccountStore.AvatarFile(Uri.UnescapeDataString(dir));

        return file is not { Length: > 0 } || !File.Exists(file)
            ? Results.NotFound()
            : BinaryContent.File(file, MimeOf(file), range: false);
    }

    private static async Task<IResult> PreviewAsync(HttpContext context)
    {
        using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
        var text = await reader.ReadToEndAsync(context.RequestAborted);

        return DataBlockResults.Block(await DataPlane.PreviewAsync(text));
    }

    private static string MimeOf(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        _ => "image/png"
    };
}

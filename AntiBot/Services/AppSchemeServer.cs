using System.Net;
using System.Reflection;
using System.Text;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.FileProviders.Embedded;
using Photino.NET;
using PhotinoNetUtils.Messaging;
using Serilog;

namespace AntiBot.Services;

/// <summary>
///     Answers every request the window makes on the app's own scheme: the built interface, the
///     bridge calls, and the data plane.
/// </summary>
/// <remarks>
///     <para>
///         The scheme is the whole transport. A release build starts no local server, opens no port and
///         binds no socket: the page, its assets, every <c>/rpc</c> call and every <c>/data</c> block
///         are answered here, on the origin the page was loaded from.
///     </para>
///     <para>
///         A file on disk wins over the copy embedded in the assembly, so a build can be overridden
///         without rebuilding it. Files are handed over as a path and streamed by the native layer;
///         only small embedded assets are ever read into this process's heap.
///     </para>
///     <para>
///         Calls and data requests answer later, on a thread-pool thread, so a slow handler never holds
///         the thread the browser asked on. Push events stay on the web-message channel: a scheme can
///         only answer, it cannot call the page.
///     </para>
/// </remarks>
internal sealed class AppSchemeServer
{
    /// <summary>Where the built interface lives inside the assembly.</summary>
    private const string EmbeddedRoot = "Resources/wwwroot";

    /// <summary>
    ///     A body larger than this is written to a temporary file and streamed from there, so a large
    ///     answer never sits in this process's heap.
    /// </summary>
    private const long SpoolThreshold = 4 * 1024 * 1024;

    private readonly IFileProvider _files;
    private PhotinoWindow? _window;

    private AppSchemeServer(IFileProvider files) => _files = files;

    /// <summary>
    ///     Builds the handler for one assembly. A <c>wwwroot</c> folder under
    ///     <paramref name="contentRoot" /> overrides the embedded copy.
    /// </summary>
    public static AppSchemeServer Create(string? contentRoot, Assembly assembly)
    {
        var providers = new List<IFileProvider>();

        if (!string.IsNullOrWhiteSpace(contentRoot))
        {
            var directory = Path.Combine(contentRoot, "wwwroot");
            Directory.CreateDirectory(directory);
            providers.Add(new PhysicalFileProvider(directory));
        }

        providers.Add(new ManifestEmbeddedFileProvider(assembly, EmbeddedRoot));

        return new(new CompositeFileProvider(providers));
    }

    /// <summary>The window calls answer for. Set it before the page is loaded.</summary>
    public AppSchemeServer Attach(PhotinoWindow window)
    {
        _window = window;
        return this;
    }

    /// <summary>The handler to register with <see cref="PhotinoWindow.RegisterResourceHandler" />.</summary>
    public PhotinoResourceResponse? Handle(object sender, ulong requestId, string method, string url,
                                           string requestHeaders, ReadOnlyMemory<byte> body)
    {
        try
        {
            var uri = new Uri(url);
            var path = Uri.UnescapeDataString(uri.AbsolutePath);

            Log.Debug("scheme {Method} {Path}", method, uri.PathAndQuery);

            if (path is "/rpc" || path.StartsWith("/rpc/", StringComparison.Ordinal))
                return Call(requestId, method, body);

            if (path.StartsWith("/data/", StringComparison.Ordinal))
                return Data(requestId, method, path["/data/".Length..], uri.Query, body);

            return File(path);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Scheme request for {Url} failed", url);
            return Error(500, "Internal Server Error");
        }
    }

    /// <summary>
    ///     Runs the bridge on a worker thread and answers when it is done, so the page's thread is
    ///     free while a handler works.
    /// </summary>
    private PhotinoResourceResponse? Call(ulong requestId, string method, ReadOnlyMemory<byte> body)
    {
        if (!string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase))
            return Error(405, "Method Not Allowed");

        var request = body.IsEmpty ? "{}" : Encoding.UTF8.GetString(body.Span);

        _ = Task.Run(async () =>
        {
            try
            {
                var reply = await NativeBridge.HandleAndReplyAsync(_window, request);

                Reply(requestId, new PhotinoResourceResponse
                {
                    Headers = "Content-Type: application/json; charset=utf-8\r\nCache-Control: no-store",
                    Body = new MemoryStream(Encoding.UTF8.GetBytes(reply ?? "null"))
                });
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Scheme call failed");
                Reply(requestId, Error(500, "Internal Server Error"));
            }
        });

        // The answer is sent above; the browser waits for it on the request that was left open.
        return null;
    }

    /// <summary>One data route, answered in process: no second transport, no forwarded request.</summary>
    private PhotinoResourceResponse? Data(ulong requestId, string method, string route, string query,
                                          ReadOnlyMemory<byte> body)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                Reply(requestId, await DataPlane.AnswerAsync(method, route, query, body));
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Data request for {Route} failed", route);
                Reply(requestId, Error(500, "Internal Server Error"));
            }
        });

        return null;
    }

    /// <summary>One file from the embedded copy or the folder that overrides it.</summary>
    private PhotinoResourceResponse? File(string path)
    {
        var relative = path.TrimStart('/');

        if (relative.Length == 0)
            relative = "index.html";

        // Nothing outside the root, and nothing that climbs out of it.
        if (relative.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            return Error(400, "Bad Request");

        var file = _files.GetFileInfo(relative);

        if (!file.Exists || file.IsDirectory)
        {
            // A route the interface owns is answered by the app, not by a 404.
            relative = "index.html";
            file = _files.GetFileInfo(relative);

            if (!file.Exists || file.IsDirectory)
            {
                Log.Warning("scheme file {Relative} not found", relative);
                return Error(404, "Not Found");
            }
        }

        var contentType = ContentTypeOf(relative);

        // The bundler fingerprints everything under assets/, so those never change under one name.
        var cache = relative.StartsWith("assets/", StringComparison.OrdinalIgnoreCase)
            ? "public, max-age=31536000, immutable"
            : "no-cache";

        var headers = $"Content-Type: {contentType}\r\nCache-Control: {cache}";

        // A file on disk is streamed by the native layer; one that only exists inside the assembly has
        // to be read here.
        if (file.PhysicalPath is { Length: > 0 } physical)
            return new PhotinoResourceResponse
            {
                Headers = $"{headers}\r\nContent-Length: {file.Length}",
                FilePath = physical
            };

        // An embedded file this large is copied out once, so the native layer streams it too.
        if (file.Length > SpoolThreshold)
        {
            var spool = CreateSpool();

            using (var input = file.CreateReadStream())
            using (var output = new System.IO.FileStream(spool, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                input.CopyTo(output);

            return new PhotinoResourceResponse
            {
                Headers = $"{headers}\r\nContent-Length: {file.Length}",
                FilePath = spool
            };
        }

        return new PhotinoResourceResponse
        {
            Headers = $"{headers}\r\nContent-Length: {file.Length}",
            Body = file.CreateReadStream()
        };
    }

    /// <summary>Sends an answer for a request that was left open, and never throws into the pool.</summary>
    private static void Reply(ulong requestId, PhotinoResourceResponse? response)
    {
        try
        {
            if (response is not null)
                PhotinoWindow.ReplyResource(requestId, response);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not answer scheme request {Request}", requestId);
        }
    }

    /// <summary>
    ///     A new file for a spooled answer. Files from earlier runs are swept when the directory is
    ///     first used: the browser streams a spool only while its request is alive.
    /// </summary>
    private static string CreateSpool()
    {
        var directory = Path.Combine(Path.GetTempPath(), "antibot-scheme");
        Directory.CreateDirectory(directory);

        var stale = DateTime.UtcNow - TimeSpan.FromHours(1);

        foreach (var file in Directory.EnumerateFiles(directory, "*.bin"))
        {
            try
            {
                if (System.IO.File.GetLastWriteTimeUtc(file) < stale)
                    System.IO.File.Delete(file);
            }
            catch (IOException)
            {
                // Another process is still streaming it.
            }
        }

        return Path.Combine(directory, $"{Guid.NewGuid():N}.bin");
    }

    /// <summary>
    ///     The content type of one file of the built interface. The set is closed, so a fixed table is
    ///     both smaller and faster than a MIME database lookup.
    /// </summary>
    private static string ContentTypeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".js" or ".mjs" => "text/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".json" or ".map" => "application/json; charset=utf-8",
        ".txt" => "text/plain; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".ico" => "image/x-icon",
        ".woff" => "font/woff",
        ".woff2" => "font/woff2",
        ".ttf" => "font/ttf",
        _ => "application/octet-stream"
    };

    internal static PhotinoResourceResponse Error(int status, string reason) =>
        new()
        {
            StatusCode = status,
            Headers = "Content-Type: application/json; charset=utf-8\r\nCache-Control: no-store",
            Body = new MemoryStream(Encoding.UTF8.GetBytes(
                $"{{\"ok\":false,\"error\":\"{WebUtility.HtmlEncode(reason)}\"}}"))
        };
}

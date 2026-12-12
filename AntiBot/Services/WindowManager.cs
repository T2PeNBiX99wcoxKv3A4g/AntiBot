using AntiBot.Messaging;
using Photino.NET;
using PhotinoNetUtils.Hosting;
using PhotinoNetUtils.Interop;
using PhotinoNetUtils.Messaging;
using PhotinoNetUtils.Platform;
using PhotinoNetUtils.Services;

namespace AntiBot.Services;

/// <summary>
///     Owns the Photino window and the message loop: creation, hiding to the tray and bringing it
///     back.
/// </summary>
[Singleton]
internal partial class WindowManager
{
    /// <summary>The scheme the page is served from, for example <c>antibot</c>.</summary>
    public const string AppScheme = "antibot";

    /// <summary>
    ///     How long the window stays out of sight before its page is dropped. A window opened again
    ///     inside that time is exactly as fast as before, which is why it is not immediate.
    /// </summary>
    private static readonly TimeSpan SuspendDelay = TimeSpan.FromMinutes(1);

    private readonly HashSet<string> _notifyAgain = [];
    private readonly Lock _notifyGate = new();

    /// <summary>Types whose push is already on its way to the web view, plus the ones asked for since.</summary>
    private readonly HashSet<string> _notifying = [];

    private bool _allowClose;
    private bool _hideWhenRendered;

    private PhotinoWindow? _mainWindow;
    private PageSuspension? _pageSuspension;

    /// <summary>Whether the interface has reported ready at least once, so a later one is a resume.</summary>
    private bool _readyOnce;

    /// <summary>
    ///     Set when the window has to be shown as soon as it really exists, because it was meant to
    ///     start in a tray this desktop does not have.
    /// </summary>
    private bool _showOnCreate;

    private WebViewRecovery? _webViewRecovery;

    /// <summary>
    ///     Whether the interface has to paint the window's rounded corners, because the platform leaves
    ///     an undecorated window without a frame (Linux).
    /// </summary>
    public bool DrawsWindowCorners { get; private set; }

    /// <summary>Address the window loads the interface from, set before the window is created.</summary>
    public string AppUrl { get; set; } = "";

    /// <summary>
    ///     The web view's profile folder. Decided by <see cref="Prewarm" /> so the warmed environment and
    ///     the window share it, and prepared on demand when that was never called.
    /// </summary>
    public string WebViewData { get; private set; } = "";

    /// <summary>
    ///     Serves the interface and the page's calls over <see cref="AppScheme" />. Set before the
    ///     window is created; a debug build leaves it null and loads the interface from Vite.
    /// </summary>
    public AppSchemeServer? Scheme { get; set; }

    /// <summary>Whether the window is shown at startup instead of hiding to the tray.</summary>
    public bool ShowMainWindowOnStartup { get; set; } = true;

    /// <summary>Path to the extracted icon for the window, or null to keep the default.</summary>
    public string? IconPath { get; set; }

    /// <summary>
    ///     Whether closing the window hides it. Set once the tray reports whether it was really
    ///     created, so a missing tray can never leave the window hidden with no way back.
    /// </summary>
    public bool CloseToTray { get; set; }

    /// <summary>
    ///     Starts the browser environment before the window exists, so its startup runs while the rest of
    ///     the application initializes instead of queueing behind it.
    /// </summary>
    /// <remarks>
    ///     The profile and the scheme list must match the window that follows: WebView2 cannot add a
    ///     scheme to an environment that already exists, and a different profile starts a second one.
    ///     <see cref="AppScheme" /> is the only scheme the app registers, so it is the whole list.
    /// </remarks>
    public void Prewarm()
    {
        WebViewData = WebViewCache.Prepare(Constants.DataDirectory, AppIdentity.BuildToken);

        var warmed = PhotinoWindow.Prewarm(new()
        {
            TemporaryFilesPath = WebViewData,
            CustomSchemes = [AppScheme]
        });

        Log.Information("Browser prewarm: {State}", warmed ? "started" : "not available");
    }

    /// <summary>Answers the page's requests; every window that loads the scheme needs this.</summary>
    private PhotinoResourceResponse? HandleResource(object sender, ulong requestId, string method, string url,
        string headers, ReadOnlyMemory<byte> body)
    {
        // A null answer means "reply later", so it must not be turned into a 404 here.
        if (Scheme is { } scheme)
            return scheme.Handle(sender, requestId, method, url, headers, body);

        return new()
        {
            StatusCode = 404,
            Headers = "Content-Type: text/plain",
            Body = new MemoryStream("Not found"u8.ToArray())
        };
    }

    /// <summary>Raised once the window's native handle exists (the message loop is about to start).</summary>
    public event Action? MainWindowCreated;

    public void CreateMainWindow()
    {
        if (WebViewData.Length == 0)
            WebViewData = WebViewCache.Prepare(Constants.DataDirectory, AppIdentity.BuildToken);

        var window = new PhotinoWindow()
            // The native layer prints every property setter and message it handles. That is useful
            // while debugging, but it floods the log with JSON payloads in a release build.
            .SetLogVerbosity(Constants.IsDebugMode ? 3 : 0)
            .SetTitle(Constants.WindowTitle)
            // The id Windows attributes a toast to; the Start Menu shortcut carries it too.
            .SetNotificationRegistrationId(Constants.Name)
            .SetTemporaryFilesPath(WebViewData)
            .SetUseOsDefaultSize(false)
            .SetSize(new(1280, 800))
            .SetMinSize(900, 560)
            // Only here so nothing flashes; the window is hidden once the interface has rendered.
            .SetMinimized(!ShowMainWindowOnStartup)
            .SetContextMenuEnabled(false)
            // A release is an app, not a browser: no developer tools and no browser shortcuts
            // (F5, Ctrl+R, F12). A debug build keeps both.
            .SetDevToolsEnabled(Constants.IsDebugMode)
            .SetBrowserAcceleratorKeysEnabled(Constants.IsDebugMode)
            .RegisterWebMessageReceivedHandler((sender, message) =>
                _ = NativeBridge.HandleMessageAsync(sender as PhotinoWindow, message))
            // Everything the page asks for arrives through the app's own scheme.
            .RegisterResourceHandler(AppScheme, HandleResource)
            .RegisterWindowClosingHandler((_, _) =>
            {
                // Stay resident: closing the window hides it instead of shutting down.
                if (_allowClose || !CloseToTray)
                {
                    Log.Information("Main window closing (allowed)");
                    return false;
                }

                Log.Information("Main window closing -> hiding to the tray");
                HideMainWindow();
                return true;
            });

        if (IconPath is { Length: > 0 } icon)
            window.SetIconFile(icon);

        // The interface draws its own title bar. On Windows the platform frame stays and only the
        // non-client area goes away, because a chromeless popup is a window no shell — or tiling
        // window manager — will arrange. On Linux the window is chromeless and transparent, since GTK
        // has no frame and the interface paints its own rounded corners.
        if (OperatingSystem.IsWindows())
            window.SetChromeless(true, keepFrame: true);
        else
            window.SetChromeless(true);

        window.RegisterWindowCreatedHandler((_, _) =>
        {
            // The native window now exists, so Photino can hand notifications to the OS. Anything
            // raised while it was starting (an auto sign-in failure, for example) is sent here.
            PhotinoNotifications.Attach(window);

            if (OperatingSystem.IsWindows())
            {
                // Photino drops a Start Menu shortcut for the toast registration and never revisits
                // it, so a build that moved or changed its icon would keep the old one.
                StartMenuShortcut.Refresh(Constants.WindowTitle);
            }
            else if (OperatingSystem.IsLinux())
            {
                LinuxWindow.UseClientSideFrame(window.WindowHandle);

                // GTK only accepts the RGBA visual while the window is being realised, so the check
                // and the visual have to run after the native window exists.
#pragma warning disable CS0618 // Replaced by Photino's creation-time transparency, which is too early here.
                DrawsWindowCorners = LinuxWindow.EnableTransparency(window.WindowHandle);
#pragma warning restore CS0618
            }

            // Hiding a window while its web view is still starting leaves it blank, so it stays
            // minimised until the interface reports in (or the timeout below hides it anyway).
            if (!ShowMainWindowOnStartup)
            {
                _hideWhenRendered = true;
                Log.Information("Starting hidden; the window stays minimised until its interface has rendered");
                _ = Task.Delay(TimeSpan.FromMinutes(5)).ContinueWith(_ => HideWhenRendered());
            }

            // Raised before the start-up show request is read, so a handler that finds no tray can
            // still decide that this window is the way in.
            MainWindowCreated?.Invoke();

            // The window was created for a tray this desktop does not have, so it is shown here instead:
            // the handle exists now, which is what the earlier request could not wait for.
            if (_showOnCreate)
            {
                _showOnCreate = false;
                Show(window);
            }
        });

        _webViewRecovery = WebViewRecovery.Attach(window, AppUrl);
        Scheme?.Attach(window);
        window.Load(AppUrl);
        _mainWindow = window;

        // The shared gate holds events raised before the page reports ready, then sends them. The first
        // report is what the startup clock has been measuring towards; a later one is a resumed page.
        WebViewEvents.Ready += () =>
        {
            if (_readyOnce)
                Log.Information("Interface reported ready again after a resume");
            else
            {
                _readyOnce = true;
                Log.Information("Interface ready after {Elapsed} ms", Startup.ElapsedMilliseconds);
            }

            HideWhenRendered();
        };
        WebViewEvents.Attach(window);

        // A loaded interface is most of what a tray app keeps in memory. Once the window has been out of
        // sight long enough, the page is frozen (Windows) or dropped (Linux), and brought back before the
        // window reappears.
        _pageSuspension = new(window, SuspendDelay);
        _pageSuspension.Suspended += HoldPushes;
        _pageSuspension.Resumed += AskToReportIn;
    }

    /// <summary>Starts the message loop; blocks until the window is closed for good.</summary>
    public void Run()
    {
        // The window is the application: the tray icon and any helper window must not keep the
        // process resident once it is gone.
        PhotinoApplication.Current.ShutdownMode = PhotinoShutdownMode.OnMainWindowClose;
        _mainWindow?.WaitForClose();
    }

    /// <summary>Shows the main window, restoring it first when it is hidden or minimised.</summary>
    public void ShowMainWindow(string? page = null)
    {
        Log.Information("Showing the main window");
        RunOnMainWindow(() =>
        {
            // A dropped page starts loading before the window appears, so it is there when it does.
            _pageSuspension?.Shown();
            Show(_mainWindow!);
        });

        if (page is { Length: > 0 })
            NotifyMainWindow("app.navigate", new AppNavigatePayload(page));
    }

    public void HideMainWindow()
    {
        Log.Information("Hiding the main window");
        RunOnMainWindow(() => Hide(_mainWindow!));
        _pageSuspension?.Hidden();
    }

    /// <summary>
    ///     Shows the window that was due to start in the tray, on a desktop that has no tray to start
    ///     in. The window is already created but not yet shown, so the created handler shows it: the
    ///     native handle is only published once the message loop runs.
    /// </summary>
    public void ShowWithNoTray()
    {
        // The created handler runs once the message loop starts and reads this, so the window must not
        // ask to start hidden a second time.
        ShowMainWindowOnStartup = true;
        _hideWhenRendered = false;
        _showOnCreate = true;
    }

    /// <summary>Runs an action on the UI thread, once the message loop is running.</summary>
    private void RunOnMainWindow(Action action) => _mainWindow?.Invoke(action);

    /// <summary>Pushes an event to the interface; the shared gate queues it until the page is ready.</summary>
    public void NotifyMainWindow(string type, object? data = null) => WebViewEvents.Notify(type, data);

    /// <summary>
    ///     Pushes an event from a background thread without making it wait for the web view: the
    ///     caller keeps reading VRChat's log even when the interface is busy drawing. At most one push
    ///     per type is in flight, and a request that arrives meanwhile is folded into one more push,
    ///     so a slow page cannot build a backlog.
    /// </summary>
    public void NotifyMainWindowSoon(string type, object? data = null)
    {
        lock (_notifyGate)
            if (!_notifying.Add(type))
            {
                _notifyAgain.Add(type);
                return;
            }

        _ = Task.Run(() =>
        {
            try
            {
                WebViewEvents.Notify(type, data);
            }
            finally
            {
                bool again;

                lock (_notifyGate)
                {
                    _notifying.Remove(type);
                    again = _notifyAgain.Remove(type);
                }

                if (again)
                    NotifyMainWindowSoon(type);
            }
        });
    }

    private void HideWhenRendered()
    {
        if (!_hideWhenRendered || _mainWindow is not { } window)
            return;

        _hideWhenRendered = false;
        RunOnMainWindow(() => Hide(window));
        _pageSuspension?.Hidden();
    }

    /// <summary>
    ///     The page is frozen or gone, so the shared gate is closed again: a push sent now would land on
    ///     a page that is not there. Re-attaching keeps the window and clears the ready flag.
    /// </summary>
    private void HoldPushes()
    {
        WebViewEvents.Detach();

        if (_mainWindow is { } window)
            WebViewEvents.Attach(window);
    }

    /// <summary>
    ///     Asks a resumed page to report in, which is what opens the gate again: a frozen page (Windows)
    ///     answers at once, a dropped one (Linux) once it has loaded.
    /// </summary>
    private void AskToReportIn()
    {
        var message = Try.Run(() => NativeBridge.SerializeEvent("app.resume")).GetOrNull();

        if (message is not null)
            RunOnMainWindow(() => _mainWindow?.SendWebMessage(message));
    }

    public void Exit()
    {
        WebViewEvents.Detach();
        _allowClose = true;
        _pageSuspension?.Dispose();
        _webViewRecovery?.Dispose();
        RunOnMainWindow(() => _mainWindow?.Close());
    }

    /// <summary>Reloads the main UI from the tray's recovery action.</summary>
    public void ReloadWebView() => _webViewRecovery?.Reload();

    private static void Show(PhotinoWindow window)
    {
        if (OperatingSystem.IsWindows())
        {
            var handle = window.WindowHandle;
            if (handle == IntPtr.Zero)
                return;

            NativeMethods.ShowWindow(handle, NativeMethods.SwRestore);
            NativeMethods.SetForegroundWindow(handle);
            return;
        }

        if (OperatingSystem.IsLinux())
        {
            if (LinuxGtk.Present(window.WindowHandle))
                return;

            window.SetMinimized(false);
            window.SetTopMost(true);
        }
    }

    private static void Hide(PhotinoWindow window)
    {
        if (OperatingSystem.IsWindows())
        {
            var handle = window.WindowHandle;
            if (handle != IntPtr.Zero)
                NativeMethods.ShowWindow(handle, NativeMethods.SwHide);
            return;
        }

        // Minimising leaves the window in the taskbar; hiding it outright does not.
        if (OperatingSystem.IsLinux() && !LinuxGtk.Hide(window.WindowHandle))
            window.SetMinimized(true);
    }
}
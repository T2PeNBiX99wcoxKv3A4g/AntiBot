using System.Runtime.CompilerServices;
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

    /// <summary>How long the interface is given to paint its first frame before the window is hidden.</summary>
    private static readonly TimeSpan FirstRenderDelay = TimeSpan.FromMilliseconds(750);

    /// <summary>How long a hidden start waits for the interface to report in before hiding anyway.</summary>
    private static readonly TimeSpan StartupHideTimeout = TimeSpan.FromSeconds(10);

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
    ///     One scheme server per window, so a bridge call is answered for the window that sent it.
    /// </summary>
    private readonly ConditionalWeakTable<PhotinoWindow, SchemeServer> _schemes = new();

    private WindowManager() => WebViewEvents.Ready += OnReady;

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
    ///     The local data plane the scheme forwards <c>/data</c> requests to. Set before any window
    ///     is created.
    /// </summary>
    public StaticServer? DataServer { get; set; }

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
        if (sender is PhotinoWindow window && DataServer is { } data)
            return _schemes.GetValue(window,
                    target => SchemeServer.Create(Constants.DataDirectory, typeof(Program).Assembly)
                        .Attach(target)
                        .ForwardData(data))
                .Handle(sender, requestId, method, url, headers, body);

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
            // Windows creates a hidden start unshown below; the other platforms keep the native
            // minimized startup until their first render.
            .SetMinimized(!ShowMainWindowOnStartup && !OperatingSystem.IsWindows())
            .ApplyAppPolicy(AppUrl)
            .RegisterWebMessageReceivedHandler((sender, message) =>
                _ = NativeBridge.HandleMessageAsync(sender as PhotinoWindow, message))
            // The maximize state is reported back when the window manager changes it, not only when
            // this app asks, so the interface's button always matches the window.
            .RegisterMaximizedHandler((_, _) => NotifyWindowState(true))
            .RegisterRestoredHandler((_, _) => NotifyWindowState(false))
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

            // Starting hidden creates the native window without showing it, so nothing flashes on
            // startup. The window stays unshown until the interface has rendered, then the tray hide
            // path runs like any other close to tray.
            if (!ShowMainWindowOnStartup)
            {
                _hideWhenRendered = true;
                Log.Information("Starting hidden; the window stays unshown until its interface has rendered");

                // The interface is expected to report in; this makes sure the window still ends up
                // hidden when it cannot (a broken bundle, for instance) instead of sitting in the
                // taskbar.
                _ = Task.Delay(StartupHideTimeout).ContinueWith(_ => HideWhenRendered());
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
        // The shared event pump queues pushes and answers the window commands until the page reports
        // ready; Attach has to run before the page starts loading.
        WebViewEvents.Attach(window);
        window.Load(AppUrl);
        _mainWindow = window;

        // A loaded interface is most of what a tray app keeps in memory. Once the window has been out of
        // sight long enough, the page is frozen (Windows) or dropped (Linux), and brought back before the
        // window reappears.
        _pageSuspension = new(window, SuspendDelay);
        _pageSuspension.Suspended += WebViewEvents.Hold;
        _pageSuspension.Resumed += AskInterfaceToReportIn;
    }

    /// <summary>Starts the message loop; blocks until the window is closed for good.</summary>
    public void Run()
    {
        // The window is the application: the tray icon and any helper window must not keep the
        // process resident once it is gone.
        PhotinoApplication.Current.ShutdownMode = PhotinoShutdownMode.OnMainWindowClose;

        if (_mainWindow is { } window)
        {
            // On Windows a hidden start must create the window without showing it first: the normal
            // startup show() displays the window before applying a minimized state, which showed the
            // main window at launch before it hid to the tray. Linux needs the window realized so its
            // transparency can be applied, so it keeps the native minimized startup there.
            if (!ShowMainWindowOnStartup && OperatingSystem.IsWindows())
                window.Initialize();

            window.WaitForClose();
        }
    }

    /// <summary>Shows the main window, restoring it first when it is hidden or minimised.</summary>
    public void ShowMainWindow(string? page = null)
    {
        Log.Information("Showing the main window");

        // A link or tray action that asks for the window wins over a hidden start.
        _hideWhenRendered = false;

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
    ///     in. The window is already created but not yet shown, so the created handler shows it.
    /// </summary>
    public void ShowWithNoTray()
    {
        // The created handler runs once the window exists and reads this, so the window must not ask
        // to start hidden a second time.
        ShowMainWindowOnStartup = true;
        _hideWhenRendered = false;
        _showOnCreate = true;
    }

    /// <summary>Runs an action on the UI thread, once the message loop is running.</summary>
    private void RunOnMainWindow(Action action) => _mainWindow?.Invoke(action);

    /// <summary>Pushes an event to the interface; the shared gate queues it until the page is ready.</summary>
    public void NotifyMainWindow(string type, object? data = null) => WebViewEvents.Notify(type, data);

    private void NotifyWindowState(bool maximized) =>
        WebViewEvents.Notify("window.state", new WindowStatePayload(maximized));

    private void OnReady()
    {
        if (_readyOnce)
            Log.Information("Interface reported ready again after a resume");
        else
        {
            _readyOnce = true;
            Log.Information("Interface ready after {Elapsed} ms", Startup.ElapsedMilliseconds);
        }

        HideWhenRendered();
    }

    /// <summary>
    ///     Hides the main window the way the close button does, but only once the interface has really
    ///     rendered. Hiding it any earlier, while the web view is still starting up, leaves that view
    ///     blank for good, so a hidden start keeps the window unshown until then.
    /// </summary>
    private void HideWhenRendered()
    {
        if (!_hideWhenRendered)
            return;

        _hideWhenRendered = false;
        Log.Information("The interface has rendered; hiding the main window to the tray");

        _ = Task.Delay(FirstRenderDelay).ContinueWith(_ => HideMainWindow());
    }

    /// <summary>
    ///     Asks a resumed page to report in, which is what opens the gate again: a frozen page (Windows)
    ///     answers at once, a dropped one (Linux) once it has loaded.
    /// </summary>
    private void AskInterfaceToReportIn() =>
        Try.Run(() => _mainWindow?.SendWebMessage(NativeBridge.SerializeEvent("app.resume")))
            .OnFailure(ex => Log.Warning(ex, "Failed to push app.resume to the interface"));

    public void Exit()
    {
        _allowClose = true;
        _pageSuspension?.Dispose();
        _webViewRecovery?.Dispose();
        WebViewEvents.Detach();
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

using System.Diagnostics.CodeAnalysis;
using AntiBot.Messaging;
using AntiBot.Services;
using Photino.NET;
using PhotinoNetUtils;
using PhotinoNetUtils.Hosting;
using PhotinoNetUtils.Interop;
using PhotinoNetUtils.Localization;
using PhotinoNetUtils.Messaging;
using PhotinoNetUtils.Platform;
using PhotinoNetUtils.Services;
using PhotinoNetUtils.Updates;
using Serilog;

namespace AntiBot;

internal static class Program
{
    private static ITrayIcon? _tray;

    [STAThread]
    private static void Main(string[] args)
    {
        Startup.Mark();

        // Main must stay synchronous: [STAThread] is ignored for an async entry point, and the
        // Photino message loop / WebView2 require an STA thread.
        Logging.Initialize(Constants.Name, "antibot");

        // The bridge serializes through this context; it has to know it before the interface speaks.
        NativeBridge.Initialize(AppJsonContext.Default);

        // Discover the locales first; the selected language is read lazily from the settings.
        Localization.Initialize(typeof(Program).Assembly, "AntiBot.Resources.i18n.",
            () => SettingsService.Instance.Language);
        // Main must stay synchronous for WebView2's STA thread; the read itself is asynchronous.
        SettingsService.Instance.LoadAsync().GetAwaiter().GetResult();

        if (OperatingSystem.IsLinux())
        {
            LinuxDiagnostics.Write();

            // The Wayland app id must match the desktop entry's file name, or the compositor will not
            // associate our windows with our icon.
            LinuxGtk.SetProgramName(Constants.Name);
        }

        try
        {
            foreach (var arg in args)
                Log.Information("arg: {Arg}", arg);

            // Only one instance may run; later launches forward their arguments to it and exit.
            using var singleInstance = new SingleInstance(Constants.Name);
            if (!singleInstance.IsFirstInstance)
            {
                // A second launch with no arguments is still an activation request: send a marker so
                // the running instance shows its window instead of ignoring the empty payload.
                singleInstance.ForwardAsync(args.Length == 0 ? ["--activate"] : args).GetAwaiter().GetResult();
                return;
            }

            // One origin for the page, its assets, its calls and its data: the shared static server
            // owns the data routes, and the scheme forwards /data to it.
            using var dataServer = StartDataServer();
#if DEBUG
            // A debug build loads its interface from the Vite dev server, which is where hot reload
            // lives. The build token keeps a web view from showing a cached document after a rebuild.
            var appUrl = $"{Constants.DevServerUrl}/index.html?v={AppIdentity.BuildToken}";
#else
            // The page is loaded from the app's own scheme: .NET answers every asset, every call and
            // every data route behind it, so there is no address, port or token in the URL.
            var appUrl = $"{WindowManager.AppScheme}://app/index.html?v={AppIdentity.BuildToken}";
#endif

            Log.Information("Serving React app at {AppUrl}", appUrl);

            var manager = WindowManager.Instance;
            manager.AppUrl = appUrl;

            // The browser starts here, before the database and the session, so its own startup runs
            // while they do rather than after them.
            manager.Prewarm();

            // Touching each singleton constructs it; the generator registers it and subscribes its
            // native message handlers when the instance is created.
            using var appInfo = new AppInfoService(new AppInfoOptions(
                typeof(Program).Assembly, Constants.LogDirectory, Constants.IsDebugMode,
                () => WindowManager.Instance.DrawsWindowCorners,
                () => WindowManager.Instance.CloseToTray));

            // A property access is not a statement on its own, so `_ =` is how this line says
            // "construct it now" when nothing else on the next lines uses the instance.
            _ = AppLinkService.Instance;

            // A toast click restores the window on the page it belongs to; the auth notifications
            // carry "account" so a lapsed session can be fixed straight away.
            PhotinoNotifications.Activated += page =>
                WindowManager.Instance.ShowMainWindow(string.IsNullOrEmpty(page) ? null : page);
            using var updates = new UpdateService(new UpdateOptions(
                Owner: "T2PeNBiX99wcoxKv3A4g",
                Repository: "AntiBot",
                AppName: Constants.Name,
                CurrentVersion: AppIdentity.Version,
                AssetPattern: "AntiBot-{version}-win-x64.msi",
                LogDirectory: Constants.LogDirectory,
                Shutdown: () => WindowManager.Instance.Exit(),
                Notify: (type, data) => WindowManager.Instance.NotifyMainWindow(type, data)));
            using var startup = new StartupService(new StartupRegistration(
                typeof(Program).Assembly, Constants.Name, "antibot",
                "VRChat anti-bot tooling with a live VRChat log viewer."));
            _ = VrchatLogService.Instance;

            // Reads the log for the OSC port and the shield level, so Safe Mode can be requested.
            _ = VrchatOscService.Instance;

            // The instance events and the player cache live in the local database.
            Database.Instance.Initialize();
            PlayerService.Instance.Start();
            AvatarService.Instance.Start();

            // Construct the auth service before the instance list, which subscribes to it.
            AuthService.Instance.Initialize();

            _ = InstanceService.Instance;
            _ = FriendRequestService.Instance;
            _ = OperationService.Instance;
            _ = ThreatActionService.Instance;
            _ = BotListService.Instance;
            _ = BatchService.Instance;

            // Answers where the data plane lives, so the window can fetch its lists from there.
            _ = DataPlaneService.Instance;

            manager.IconPath = AppIcon.EnsureExtracted(typeof(Program).Assembly, Constants.Name);
            manager.DataServer = dataServer;

            // The tray is the way back into a window that starts hidden, so a desktop without a tray
            // host gets the window instead: hiding it there would leave no way back into it.
            var hasTray = TrayIconFactory.IsSupported;
            manager.ShowMainWindowOnStartup = !SettingsService.Instance.Current.StartHidden || !hasTray;

            manager.MainWindowCreated +=
                [SuppressMessage("ReSharper", "AccessToDisposedClosure")]
                () =>
                {
                    manager.CloseToTray = StartTray(manager.IconPath);
                    Log.Information("Tray icon: {State}", manager.CloseToTray ? "shown" : "not available");

                    singleInstance.StartServer(_ => manager.ShowMainWindow());

                    // Starting hidden is only safe with a tray to come back from; when the platform has
                    // none, the window is what the user gets instead of nothing at all.
                    if (manager is { CloseToTray: false, ShowMainWindowOnStartup: false })
                    {
                        Log.Information("Starting hidden was asked for, but there is no tray; showing the window");
                        manager.ShowWithNoTray();
                    }
                };

            // The window is created last: the services above answer the page's first calls, so it must
            // not be asked for them before they exist.
            manager.CreateMainWindow();

            VrchatLogService.Instance.Start();

            using var termination = TerminationSignals.Handle(manager.Exit);
            manager.Run();

            Log.Information("Exiting");
        }
        catch (Exception ex)
        {
            // The window procedure runs native code, so a failure there surfaces here. Record it
            // before the runtime prints its own crash dialog.
            Log.Fatal(ex, "Unhandled exception");
            throw;
        }
        finally
        {
            _tray?.Dispose();
            _tray = null;
            Logging.Shutdown();
        }
    }

    /// <summary>Starts the shared static server that answers the data routes.</summary>
    private static StaticServer StartDataServer()
    {
#if DEBUG
        var server = StaticServer.Start(
            Constants.DataDirectory,
            typeof(Program).Assembly,
            "Resources/wwwroot",
            DataRoutes.Map,
            [],
            scheme: WindowManager.AppScheme,
            useUnixSocket: false,
            // Vite's proxy points here, so the dev build fixes the port.
            port: 3201,
            relativeDataUrl: true);
#else
        // The release page is on the app's own scheme, so the scheme handler answers the data
        // routes straight from this process; there is no Kestrel listener, socket or port.
        var server = StaticServer.StartInProcess(
            Constants.DataDirectory,
            typeof(Program).Assembly,
            "Resources/wwwroot",
            DataRoutes.Map,
            scheme: WindowManager.AppScheme);
#endif
        DataPlane.BaseUrl = server.DataUrl;
        Log.Information("Data routes at {Url}", server.DataUrl);
        return server;
    }

    /// <summary>
    ///     Shows the tray icon and records whether the platform created it, so closing the window only
    ///     hides it when there is really something to restore it from.
    /// </summary>
    /// <remarks>
    ///     The icon is native, so it is shown on the thread that owns the window: it reports clicks
    ///     through that window's message queue. Call it once that window exists — a request made
    ///     while the toolkit is still starting is only queued, and its answer says the icon is not
    ///     there yet. The answer can be kept because the icon is built exactly once and never
    ///     changes afterwards, so the state it reports is the state the close handler will see.
    /// </remarks>
    private static bool StartTray(string? iconPath)
    {
        var manager = WindowManager.Instance;

        var tray = TrayIconFactory.CreateStandard(
            Constants.Name,
            Constants.WindowTitle,
            iconPath,
            Localization.Get("tray.open"),
            Localization.Get("tray.settings"),
            Localization.Get("tray.exit"),
            () => manager.ShowMainWindow(),
            () => manager.ShowMainWindow("settings"),
            manager.Exit,
            manager.ReloadWebView,
            Localization.Get("tray.reload"));

        _tray = tray;
        var visible = tray.Start();
        Log.Information("Tray icon created: {Visible}", visible);
        return visible;
    }
}
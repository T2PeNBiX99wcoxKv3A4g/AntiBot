using System.Diagnostics.CodeAnalysis;
using AntiBot.Messaging;
using AntiBot.Services;
using Photino.NET;
using PhotinoNetUtils;
using PhotinoNetUtils.Localization;
using PhotinoNetUtils.Messaging;
using PhotinoNetUtils.Platform;
using PhotinoNetUtils.Services;
using PhotinoNetUtils.Updates;
using Serilog;

namespace AntiBot;

internal static class Program
{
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

#if DEBUG
            // A debug build loads its interface from the Vite dev server, which is where hot reload
            // lives. The page resolves its data routes against Vite, which forwards /data to the small
            // loopback host started here, so the page and its data are one origin in both builds.
            using var server = AppServer.Start();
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
            using var appInfo = new AppInfoService(new(
                typeof(Program).Assembly, Constants.LogDirectory, Constants.IsDebugMode,
                () => WindowManager.Instance.DrawsWindowCorners));

            // A property access is not a statement on its own, so `_ =` is how this line says
            // "construct it now" when nothing else on the next lines uses the instance.
            _ = AppLinkService.Instance;

            // A toast click restores the window on the page it belongs to; the auth notifications
            // carry "account" so a lapsed session can be fixed straight away.
            PhotinoNotifications.Activated += page =>
                WindowManager.Instance.ShowMainWindow(string.IsNullOrEmpty(page) ? null : page);
            using var updates = new UpdateService(new(
                "T2PeNBiX99wcoxKv3A4g",
                "AntiBot",
                Constants.Name,
                AppIdentity.Version,
                "AntiBot-{version}-win-x64.msi",
                LogDirectory: Constants.LogDirectory,
                Shutdown: () => WindowManager.Instance.Exit(),
                Notify: (type, data) => WindowManager.Instance.NotifyMainWindow(type, data)));
            using var startup = new StartupService(new(
                typeof(Program).Assembly, Constants.Name, "antibot"));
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

#if !DEBUG
            // One origin for the page, its assets, its calls and its data.
            manager.Scheme = AppSchemeServer.Create(Constants.DataDirectory, typeof(Program).Assembly);
#endif

            // Without a tray the window is the only way back in, so it always shows there.
            var hasTray = OperatingSystem.IsWindows() ||
                          OperatingSystem.IsLinux() && LinuxDiagnostics.AppIndicatorLibrary is not null;
            manager.ShowMainWindowOnStartup = !SettingsService.Instance.Current.StartHidden || !hasTray;

            manager.MainWindowCreated +=
                [SuppressMessage("ReSharper", "AccessToDisposedClosure")]
                () =>
                {
                    singleInstance.StartServer(_ => manager.ShowMainWindow());

                    // The tray icon is a toolkit object, so it is only built once the window owns the
                    // toolkit. Asked for any earlier, the request is merely queued and the answer can
                    // only say that nothing exists yet — which is the answer that closes the window for
                    // real instead of hiding it.
                    manager.CloseToTray = StartTray(manager.IconPath);
                    Log.Information("Tray icon: {State}", manager.CloseToTray ? "shown" : "not available");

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
            Logging.Shutdown();
        }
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

        return PhotinoTray.Show(
            Constants.WindowTitle,
            iconPath,
            [
                new()
                {
                    Id = "open",
                    Label = Localization.Get("tray.open"),
                    Clicked = () => manager.ShowMainWindow()
                },
                new()
                {
                    Id = "reload",
                    Label = Localization.Get("tray.reload"),
                    Clicked = manager.ReloadWebView
                },
                new()
                {
                    Id = "settings",
                    Label = Localization.Get("tray.settings"),
                    Clicked = () => manager.ShowMainWindow("settings")
                },
                new()
                {
                    Id = "exit",
                    Label = Localization.Get("tray.exit"),
                    Clicked = manager.Exit,
                    SeparatorBefore = true
                }
            ],
            () => manager.ShowMainWindow());
    }
}
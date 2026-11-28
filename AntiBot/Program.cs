using System.Diagnostics.CodeAnalysis;
using AntiBot.Messaging;
using AntiBot.Services;
using PhotinoNetUtils;
using PhotinoNetUtils.Interop;
using PhotinoNetUtils.Localization;
using PhotinoNetUtils.Messaging;
using Photino.NET;
using PhotinoNetUtils.Platform;
using PhotinoNetUtils.Services;
using PhotinoNetUtils.Updates;
using Serilog;
#if !DEBUG
using PhotinoNetUtils.Hosting;
#endif

namespace AntiBot;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("AntiBot supports Windows and Linux.");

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

            // One local server for both builds: it serves the built interface in a release build and,
            // in a debug build, the account pictures while the interface comes from Vite.
            using var server = AppServer.Start();

#if !DEBUG
            // The page is loaded from the app's own scheme: .NET answers every asset, every call and
            // every data route behind it, so there is no address, port or token in the URL.
            var appUrl = $"{WindowManager.AppScheme}://app/index.html?v={AppIdentity.BuildToken}";
#else
            // A Debug build always talks to the Vite dev server, which is where hot reload lives. The
            // build token keeps a web view from showing a cached document after a rebuild.
            var appUrl = $"{Constants.DevServerUrl}/index.html?v={AppIdentity.BuildToken}";
#endif

            Log.Information("Serving React app at {AppUrl}", appUrl);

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
            _ = CommunityService.Instance;
            _ = ThreatActionService.Instance;
            _ = BotListService.Instance;
            _ = BatchService.Instance;

            // Answers where the data plane lives, so the window can fetch its lists from there.
            _ = DataPlaneService.Instance;

            var manager = WindowManager.Instance;
            manager.AppUrl = appUrl;
            manager.IconPath = AppIcon.EnsureExtracted(typeof(Program).Assembly, Constants.Name);

#if !DEBUG
            // One origin for the page, its assets, its calls and its data.
            manager.Scheme = SchemeServer.Create(Constants.DataDirectory, typeof(Program).Assembly)
                .ForwardData(server);
#endif

            // Without a tray the window is the only way back in, so it always shows there.
            var hasTray = OperatingSystem.IsWindows() ||
                          OperatingSystem.IsLinux() && LinuxDiagnostics.AppIndicatorLibrary is not null;
            manager.ShowMainWindowOnStartup = !SettingsService.Instance.Current.StartHidden || !hasTray;

            using var tray = CreateTray(manager.IconPath);

            manager.MainWindowCreated +=
                [SuppressMessage("ReSharper", "AccessToDisposedClosure")]
                () =>
                    singleInstance.StartServer(_ => manager.ShowMainWindow());

            manager.CreateMainWindow();
            StartTray(tray);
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
    ///     Starts the tray icon and records whether it exists, so closing the window only hides it
    ///     when there is really something to restore it from.
    /// </summary>
    private static void StartTray(ITrayIcon tray)
    {
        var manager = WindowManager.Instance;
        TrayIconFactory.StartWhenReady(tray, manager.RunOnMainWindow, started => manager.CloseToTray = started);
    }

    /// <summary>The platform's tray icon, or a no-op stand-in when there is none.</summary>
    private static ITrayIcon CreateTray(string? iconPath)
    {
        var manager = WindowManager.Instance;

        return TrayIconFactory.CreateStandard(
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
    }
}
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using McpPilotUI.ViewModels;
using McpPilotUI.Views;

namespace McpPilotUI;

public partial class App : Application
{
    /// <summary>
    /// True once the app is really quitting (tray Exit, or Shutdown from a
    /// self-update). MainWindow lets Closing through only then — otherwise
    /// closing the window just minimizes to the tray (v0.3.5).
    /// </summary>
    public static bool IsExiting { get; private set; }

    /// <summary>The system tray icon, if one is shown (v0.3.5).</summary>
    public static TrayIcon? Tray { get; private set; }

    /// <summary>True when the tray icon exists and is visible.</summary>
    public static bool IsTrayVisible => Tray?.IsVisible == true;

    /// <summary>Brings the main window back from the tray / taskbar.</summary>
    public static void ShowMainWindow()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            && desktop.MainWindow is { } window)
        {
            window.Show();
            window.WindowState = WindowState.Normal;
            window.Activate();
        }
    }

    /// <summary>Really quits the app (tray Exit menu). MCP / tunnel keep running, as before.</summary>
    public static void ExitApp()
    {
        IsExiting = true;
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = new MainViewModel();
            desktop.MainWindow = new MainWindow
            {
                DataContext = vm,
            };

            // Shutdown (tray Exit / self-update restart) must be allowed
            // through the minimize-to-tray Closing guard in MainWindow.
            desktop.ShutdownRequested += (_, _) => IsExiting = true;

            // System tray (v0.3.5): created when the setting is on, and
            // shown/hidden live when the user toggles it in Settings.
            if (vm.ShowTrayIcon)
            {
                CreateTrayIcon(vm);
            }

            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.ShowTrayIcon))
                {
                    UpdateTrayVisibility(vm);
                }
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void CreateTrayIcon(MainViewModel vm)
    {
        if (Tray is not null)
        {
            return;
        }

        try
        {
            // The icon is an embedded Avalonia resource, so it works from
            // the published single-file exe too (no loose file needed).
            var icon = new TrayIcon
            {
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://McpPilotUI/Assets/app-icon.ico"))),
                ToolTipText = "McpPilotUI — local MCP + Cloudflare Tunnel (MCP and Tunnel keep running when the window is closed)",
                IsVisible = true,
            };

            var menu = new NativeMenu();

            var show = new NativeMenuItem("Show");
            show.Click += (_, _) => ShowMainWindow();
            menu.Items.Add(show);

            menu.Items.Add(new NativeMenuItemSeparator());

            var startMcp = new NativeMenuItem("Start MCP");
            startMcp.Click += (_, _) => vm.StartMcpCommand.Execute(null);
            menu.Items.Add(startMcp);

            var stopMcp = new NativeMenuItem("Stop MCP");
            stopMcp.Click += (_, _) => vm.StopMcpCommand.Execute(null);
            menu.Items.Add(stopMcp);

            var startTunnel = new NativeMenuItem("Start Tunnel");
            startTunnel.Click += (_, _) => vm.StartTunnelCommand.Execute(null);
            menu.Items.Add(startTunnel);

            var stopTunnel = new NativeMenuItem("Stop Tunnel");
            stopTunnel.Click += (_, _) => vm.StopTunnelCommand.Execute(null);
            menu.Items.Add(stopTunnel);

            menu.Items.Add(new NativeMenuItemSeparator());

            var exit = new NativeMenuItem("Exit");
            exit.Click += (_, _) => ExitApp();
            menu.Items.Add(exit);

            icon.Menu = menu;
            // Double-click the tray icon brings the window back.
            icon.Clicked += (_, _) => ShowMainWindow();

            Tray = icon;
            TrayIcon.SetIcons(this, new TrayIcons { icon });
        }
        catch
        {
            // Tray icons are not supported on this platform/build — the
            // app still works without one (closing then exits as before).
            Tray = null;
        }
    }

    private void UpdateTrayVisibility(MainViewModel vm)
    {
        if (vm.ShowTrayIcon)
        {
            if (Tray is null)
            {
                CreateTrayIcon(vm);
            }
            else
            {
                Tray.IsVisible = true;
            }
        }
        else if (Tray is not null)
        {
            Tray.IsVisible = false;
        }
    }
}

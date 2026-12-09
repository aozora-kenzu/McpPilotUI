using System.Collections.Specialized;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using McpPilotUI.Services;
using McpPilotUI.ViewModels;

namespace McpPilotUI.Views;

public partial class MainWindow : Window
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private double _normalWidth = 1080;
    private double _normalHeight = 720;
    private PixelPoint? _normalPosition;
    private bool _restoreMaximized;
    private bool _wasMaximizedBeforeMinimize;
    private bool _windowRestored;

    public MainWindow()
    {
        InitializeComponent();
        LoadSavedWindowPlacement();

        // Bug 6: both log lists auto-scroll to the newest line. Without
        // this the user had to scroll down by hand after every new entry.
        Loaded += (_, _) => HookAutoScroll();
        Opened += (_, _) =>
        {
            ApplyDarkWindowChrome();
            FinalizeWindowPlacement();
        };
        Closing += OnWindowClosing;
        PositionChanged += (_, _) => CaptureNormalBounds();

        var headerBar = this.FindControl<Border>("HeaderBar");
        if (headerBar is not null)
        {
            headerBar.PointerPressed += OnHeaderBarPointerPressed;
        }

        var minButton = this.FindControl<Button>("MinButton");
        if (minButton is not null)
        {
            minButton.Click += (_, _) => WindowState = WindowState.Minimized;
        }

        var maxButton = this.FindControl<Button>("MaxButton");
        if (maxButton is not null)
        {
            maxButton.Click += (_, _) => ToggleMaximize();
        }

        var closeButton = this.FindControl<Button>("CloseButton");
        if (closeButton is not null)
        {
            closeButton.Click += (_, _) => Close();
        }

        PropertyChanged += (_, e) =>
        {
            if (e.Property.Name == nameof(WindowState))
            {
                if (WindowState == WindowState.Maximized)
                {
                    _wasMaximizedBeforeMinimize = true;
                }
                else if (WindowState == WindowState.Normal)
                {
                    _wasMaximizedBeforeMinimize = false;
                }

                UpdateMaxIcons();
                Padding = WindowState == WindowState.Maximized ? OffScreenMargin : new Thickness(0);
            }
            else if (e.Property.Name == nameof(ClientSize))
            {
                CaptureNormalBounds();
            }
        };
    }

    private void LoadSavedWindowPlacement()
    {
        var s = SettingsService.Load();

        if (s.WindowWidth is >= 960 and <= 7680)
        {
            _normalWidth = s.WindowWidth.Value;
            Width = _normalWidth;
        }

        if (s.WindowHeight is >= 600 and <= 4320)
        {
            _normalHeight = s.WindowHeight.Value;
            Height = _normalHeight;
        }

        if (s.WindowX.HasValue && s.WindowY.HasValue)
        {
            _normalPosition = new PixelPoint(s.WindowX.Value, s.WindowY.Value);
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = _normalPosition.Value;
        }

        _restoreMaximized = s.WindowMaximized;
        _wasMaximizedBeforeMinimize = s.WindowMaximized;
    }

    private void FinalizeWindowPlacement()
    {
        // Ensure the restored position is visible on at least one connected screen.
        if (_normalPosition.HasValue && Screens.All.Count > 0)
        {
            var pos = _normalPosition.Value;
            var onScreen = Screens.All.Any(sc =>
                pos.X >= sc.WorkingArea.X - 80 &&
                pos.X <= sc.WorkingArea.Right - 80 &&
                pos.Y >= sc.WorkingArea.Y - 40 &&
                pos.Y <= sc.WorkingArea.Bottom - 80);
            if (!onScreen && Screens.Primary is { } primary)
            {
                var wa = primary.WorkingArea;
                var scale = primary.Scaling > 0 ? primary.Scaling : 1.0;
                var wPx = (int)(_normalWidth * scale);
                var hPx = (int)(_normalHeight * scale);
                var centered = new PixelPoint(
                    wa.X + Math.Max(0, (wa.Width - wPx) / 2),
                    wa.Y + Math.Max(0, (wa.Height - hPx) / 2));
                _normalPosition = centered;
                Position = centered;
            }
        }

        if (_restoreMaximized)
        {
            Dispatcher.UIThread.Post(() =>
            {
                WindowState = WindowState.Maximized;
                UpdateMaxIcons();
                Padding = OffScreenMargin;
                _windowRestored = true;
            }, DispatcherPriority.Loaded);
        }
        else
        {
            _windowRestored = true;
            CaptureNormalBounds();
        }
    }

    private void CaptureNormalBounds()
    {
        if (!_windowRestored || WindowState != WindowState.Normal)
        {
            return;
        }

        if (ClientSize.Width >= MinWidth && ClientSize.Height >= MinHeight)
        {
            _normalWidth = ClientSize.Width;
            _normalHeight = ClientSize.Height;
        }

        _normalPosition = Position;
    }

    private void SaveWindowState()
    {
        try
        {
            CaptureNormalBounds();
            var isMaximized = WindowState == WindowState.Maximized ||
                              (WindowState == WindowState.Minimized && _wasMaximizedBeforeMinimize);

            var s = SettingsService.Load();
            s.WindowWidth = Math.Round(_normalWidth);
            s.WindowHeight = Math.Round(_normalHeight);
            s.WindowX = _normalPosition?.X;
            s.WindowY = _normalPosition?.Y;
            s.WindowMaximized = isMaximized;
            SettingsService.Save(s);
        }
        catch
        {
            // Never block window closing if settings.json cannot be written.
        }
    }

    private bool _isHidingToTray;

    /// <summary>
    /// v0.3.5: closing the window minimizes to the system tray instead of
    /// exiting — but only when the tray is enabled (Minimize to tray on +
    /// tray icon shown). A real exit (tray Exit menu / self-update restart /
    /// Shutdown) always goes through. MCP and Tunnel keep running either way.
    /// </summary>
    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        SaveWindowState();

        // Real exit: let the window close.
        if (App.IsExiting)
        {
            return;
        }

        if (DataContext is not MainViewModel vm || !vm.MinimizeToTray || !App.IsTrayVisible)
        {
            return;
        }

        e.Cancel = true;
        if (_isHidingToTray)
        {
            return;
        }

        _isHidingToTray = true;
        try
        {
            // First time per session, let the user read the "minimized to
            // tray" toast before the window disappears.
            if (vm.TryNotifyMinimizedToTray())
            {
                await Task.Delay(1200);
            }

            if (!App.IsExiting && IsVisible)
            {
                Hide();
            }
        }
        finally
        {
            _isHidingToTray = false;
        }
    }

    /// <summary>
    /// Matches the Windows DWM frame/border color to the dark header (#21252b)
    /// so no light 1px line appears above the custom header bar.
    /// </summary>
    private void ApplyDarkWindowChrome()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (hwnd == IntPtr.Zero)
            {
                return;
            }

            var dark = 1;
            _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));

            // COLORREF is 0x00BBGGRR for SurfaceColor (#21252b).
            var surfaceColorRef = 0x002B2521;
            _ = DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref surfaceColorRef, sizeof(int));
            _ = DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref surfaceColorRef, sizeof(int));
        }
        catch
        {
            // Older Windows builds may not support all DWM attributes.
        }
    }

    /// <summary>
    /// Hooks the Dashboard log and the Setup test log so each new entry
    /// scrolls the list to the bottom automatically (bug 6).
    ///
    /// v0.3.5 fix: the old code used ListBox.ScrollIntoView(last), which
    /// raises a BringIntoView request that bubbles up to the OUTER page
    /// ScrollViewer — so every button press (which logs a line) yanked the
    /// whole Setup page down. Now only the log list's OWN ScrollViewer is
    /// scrolled (ScrollToEnd), the page scroll position is never touched,
    /// and the list only sticks to the bottom when the user is already
    /// near the bottom (reading old lines is never yanked away).
    /// </summary>
    private void HookAutoScroll()
    {
        if (DataContext is not MainViewModel vm)
        {
            return;
        }

        HookLogBox(this.FindControl<ListBox>("MainLogBox"), vm.LogEntries);
        HookLogBox(this.FindControl<ListBox>("SetupLogBox"), vm.Setup.SetupLog);
    }

    private static void HookLogBox(ListBox? box, INotifyCollectionChanged entries)
    {
        if (box is null)
        {
            return;
        }

        entries.CollectionChanged += (_, e) =>
        {
            if (e.NewItems is null || e.NewItems.Count == 0)
            {
                return;
            }

            // Capture "near the bottom" now, before layout changes the extent.
            var scroll = box.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
            var stickToBottom = scroll is null ||
                scroll.Offset.Y + scroll.Viewport.Height >= scroll.Extent.Height - 48;
            if (!stickToBottom)
            {
                return;
            }

            // Scroll after layout so the new item actually exists. Only
            // this list's own ScrollViewer moves — never the page.
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                var inner = box.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
                inner?.ScrollToEnd();
            }, DispatcherPriority.Loaded);
        };
    }

    private void OnHeaderBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        BeginMoveDrag(e);
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void UpdateMaxIcons()
    {
        var isMaximized = WindowState == WindowState.Maximized;
        // Control (not Path): System.IO.Path would collide with the XAML Path type.
        var maxIcon = this.FindControl<Control>("MaxIcon");
        var restoreIcon = this.FindControl<Control>("RestoreIcon");
        if (maxIcon is not null)
        {
            maxIcon.IsVisible = !isMaximized;
        }

        if (restoreIcon is not null)
        {
            restoreIcon.IsVisible = isMaximized;
        }
    }

    // NOTE: closing this window intentionally leaves the MCP server and the
    // tunnel running — they are independent processes. Stop them from the
    // Dashboard first if you want them stopped.
}



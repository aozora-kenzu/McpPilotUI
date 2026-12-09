using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using McpPilotUI.ViewModels;

namespace McpPilotUI.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // Bug 6: both log lists auto-scroll to the newest line. Without
        // this the user had to scroll down by hand after every new entry.
        Loaded += (_, _) => HookAutoScroll();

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
                UpdateMaxIcons();
            }
        };
    }

    /// <summary>
    /// Hooks the Dashboard log and the Setup test log so each new entry
    /// scrolls the list to the bottom automatically (bug 6).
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

            // Scroll after layout so the new item actually exists.
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                var last = e.NewItems[e.NewItems.Count - 1];
                if (last is not null)
                {
                    box.ScrollIntoView(last);
                }
            });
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


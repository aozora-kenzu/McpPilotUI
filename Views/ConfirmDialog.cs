using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace McpPilotUI.Views;

/// <summary>
/// A small yes/no confirmation dialog built in code (no XAML) — used
/// for destructive actions such as deleting the Cloudflare settings.
/// </summary>
public static class ConfirmDialog
{
    public static Task<bool> ShowAsync(Window? owner, string title, string message, string confirmText = "Delete")
    {
        var tcs = new TaskCompletionSource<bool>();
        var window = new Window
        {
            Title = title,
            Width = 500,
            Height = 230,
            CanResize = false,
            WindowStartupLocation = owner is null
                ? WindowStartupLocation.CenterScreen
                : WindowStartupLocation.CenterOwner,
        };

        var messageBlock = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.Parse("#e6e9ef")),
        };

        var confirmButton = new Button { Content = confirmText, MinWidth = 90 };
        confirmButton.Classes.Add("btn");
        confirmButton.Classes.Add("danger");
        confirmButton.Click += (_, _) =>
        {
            tcs.TrySetResult(true);
            window.Close();
        };

        var cancelButton = new Button { Content = "Cancel", MinWidth = 90 };
        cancelButton.Classes.Add("btn");
        cancelButton.Click += (_, _) =>
        {
            tcs.TrySetResult(false);
            window.Close();
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { cancelButton, confirmButton },
        };

        var panel = new StackPanel
        {
            Margin = new Thickness(18),
            Spacing = 16,
            Children = { messageBlock, buttons },
        };

        window.Content = panel;
        window.Closing += (_, _) => tcs.TrySetResult(false);

        if (owner is not null)
        {
            window.Show(owner);
        }
        else
        {
            window.Show();
        }

        return tcs.Task;
    }
}

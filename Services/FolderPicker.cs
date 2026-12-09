using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace McpPilotUI.Services;

/// <summary>
/// Folder picker dialog for every path field (bug 4): repo folder,
/// ALLOWED_ROOTS, data folder and any other path input. The user picks a
/// folder with the mouse instead of typing a path by hand. Uses Avalonia's
/// StorageProvider, so no WinForms / Windows-only dialog is needed.
/// </summary>
public static class FolderPickerService
{
    /// <summary>Opens a folder picker; returns the picked folder path or null when cancelled.</summary>
    public static async Task<string?> PickFolderAsync(string? startPath, string title = "Pick a folder")
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(
                Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
                    ? desktop.MainWindow
                    : null);
            if (topLevel?.StorageProvider is null)
            {
                return null;
            }

            IStorageFolder? startFolder = null;
            if (!string.IsNullOrWhiteSpace(startPath) && Directory.Exists(startPath))
            {
                startFolder = await topLevel.StorageProvider.TryGetFolderFromPathAsync(startPath);
            }

            var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = title,
                AllowMultiple = false,
                SuggestedStartLocation = startFolder,
            });
            var picked = folders.Count > 0 ? folders[0] : null;
            return picked?.TryGetLocalPath();
        }
        catch
        {
            return null;
        }
    }
}

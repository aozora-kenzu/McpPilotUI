using System.Runtime.InteropServices;
using Avalonia;

namespace McpPilotUI;

internal static class Program
{
    // v0.3.5: single instance. A named mutex (session-local, so no admin
    // rights are needed) makes a second launch bring the existing window
    // forward instead of opening a duplicate Dashboard — a duplicate could
    // start a second MCP server / tunnel on the same port.
    private static Mutex? _singleInstanceMutex;

    [STAThread]
    public static void Main(string[] args)
    {
        if (!TryAcquireSingleInstance())
        {
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static bool TryAcquireSingleInstance()
    {
        try
        {
            _singleInstanceMutex = new Mutex(true, "McpPilotUI-SingleInstance", out var createdNew);
            if (createdNew)
            {
                return true;
            }

            // Another copy is already running — bring its window forward.
            BringExistingWindowToFront();
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            return false;
        }
        catch (AbandonedMutexException)
        {
            // The previous owner crashed without releasing the mutex; we
            // own it now. Re-acquire a handle so later launches see us.
            try
            {
                _singleInstanceMutex = Mutex.OpenExisting("McpPilotUI-SingleInstance");
            }
            catch
            {
                // No usable handle — the OS still releases the abandoned
                // mutex when this process exits, so startup can continue.
                _singleInstanceMutex = null;
            }

            return true;
        }
        catch
        {
            // Mutex creation failed (e.g. a restricted session) — never
            // block startup because of it.
            _singleInstanceMutex = null;
            return true;
        }
    }

    // Best-effort window activation for the second launch (Windows only).
    // SetForegroundWindow can be refused by Windows when another app owns
    // the foreground — then the existing window at least flashes in the
    // taskbar and no duplicate window is opened.
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    private const int SwShow = 5;
    private const int SwRestore = 9;

    private static void BringExistingWindowToFront()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            var hwnd = FindWindow(null, "McpPilotUI");
            if (hwnd == IntPtr.Zero)
            {
                return;
            }

            // Minimized -> restore; hidden to tray -> show; otherwise just activate.
            _ = IsIconic(hwnd) ? ShowWindow(hwnd, SwRestore) : ShowWindow(hwnd, SwShow);
            _ = SetForegroundWindow(hwnd);
        }
        catch
        {
            // Activation is best effort only — the important part (no
            // second window) already happened by returning from Main.
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}

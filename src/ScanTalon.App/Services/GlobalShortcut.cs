using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ScanTalon.App.Services;

/// <summary>
/// A keyboard shortcut that works from any program (Windows' RegisterHotKey), and a way to draw the
/// user's eye to the window when something finished in the background.
/// </summary>
/// <remarks>
/// The shortcut is tied to the main window's handle; Windows sends WM_HOTKEY to it, also while the
/// window is minimized or behind other windows. Only one program can own a combination, so
/// <see cref="Register"/> can fail when another program took it first.
/// </remarks>
internal sealed partial class GlobalShortcut : IDisposable
{
    /// <summary>The combination: Ctrl+Alt+S, "S" for scan.</summary>
    public const string Gesture = "Ctrl+Alt+S";

    private const int Id = 0x5354; // any number unique within this window
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x1, ModControl = 0x2, ModNoRepeat = 0x4000;
    private const uint KeyS = 0x53;

    private readonly Action _pressed;
    private HwndSource? _source;

    /// <summary>Prepares the shortcut; <paramref name="pressed"/> runs on the UI thread when it is pressed.</summary>
    /// <param name="pressed">What the shortcut does.</param>
    public GlobalShortcut(Action pressed) => _pressed = pressed;

    /// <summary>True while the shortcut is registered.</summary>
    public bool IsRegistered => _source is not null;

    /// <summary>Takes the combination for <paramref name="window"/>.</summary>
    /// <param name="window">The main window; must have been shown, so it has a handle.</param>
    /// <returns>False when another program owns the combination already.</returns>
    public bool Register(Window window)
    {
        if (IsRegistered) return true;
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || !RegisterHotKey(handle, Id, ModControl | ModAlt | ModNoRepeat, KeyS)) return false;
        _source = HwndSource.FromHwnd(handle);
        _source?.AddHook(Hook);
        return true;
    }

    /// <summary>Gives the combination back to Windows.</summary>
    public void Unregister()
    {
        if (_source is null) return;
        _source.RemoveHook(Hook);
        UnregisterHotKey(_source.Handle, Id);
        _source = null;
    }

    /// <summary>Flashes the window's taskbar button until it is brought to the front, unless it is in front already.</summary>
    /// <param name="window">The window to point to.</param>
    public static void DrawAttention(Window window)
    {
        if (window.IsActive) return;
        var info = new FlashInfo
        {
            Size = (uint)Marshal.SizeOf<FlashInfo>(),
            Window = new WindowInteropHelper(window).Handle,
            Flags = 0x3 | 0xC, // FLASHW_ALL | FLASHW_TIMERNOFG: caption and button, until the window comes to the front
            Count = 0,
            Timeout = 0
        };
        FlashWindowEx(ref info);
    }

    /// <inheritdoc />
    public void Dispose() => Unregister();

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmHotkey || wParam.ToInt32() != Id) return IntPtr.Zero;
        handled = true;
        _pressed();
        return IntPtr.Zero;
    }

    /// <summary>FLASHWINFO: what FlashWindowEx is to flash, and how.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        /// <summary>Size of this structure in bytes.</summary>
        public uint Size;

        /// <summary>The window to flash.</summary>
        public IntPtr Window;

        /// <summary>What to flash and until when (FLASHW_* flags).</summary>
        public uint Flags;

        /// <summary>How many times; 0 with FLASHW_TIMERNOFG flashes until the window comes to the front.</summary>
        public uint Count;

        /// <summary>Milliseconds between flashes; 0 is the cursor blink rate.</summary>
        public uint Timeout;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(IntPtr window, int id);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FlashWindowEx(ref FlashInfo info);
}

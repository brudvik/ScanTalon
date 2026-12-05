using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace ScanTalon.App.Services;

/// <summary>
/// ScanTalon's icon in the notification area, by the taskbar clock, while it runs in the background: a
/// click shows the window, a right-click opens a menu.
/// </summary>
/// <remarks>
/// <para>
/// WPF has no notification icon of its own, and the Windows Forms one would bring Windows Forms into the
/// app for one control, so this talks to the shell directly (<c>Shell_NotifyIcon</c>) through a hidden
/// window that receives the icon's mouse messages.
/// </para>
/// <para>
/// When Explorer restarts, the taskbar is new and has forgotten the icon; it says so with the
/// "TaskbarCreated" message to every top-level window, and the icon is added again. That is why the
/// hidden window is an ordinary (invisible) one: message-only windows do not get that message.
/// </para>
/// </remarks>
internal sealed class TrayIcon : IDisposable
{
    private const int WmApp = 0x8000;
    private const int CallbackMessage = WmApp + 1;
    private const int WmLButtonUp = 0x0202;
    private const int WmRButtonUp = 0x0205;
    private const int NimAdd = 0, NimModify = 1, NimDelete = 2;
    private const int NifMessage = 1, NifIcon = 2, NifTip = 4;

    private static readonly int TaskbarCreated = RegisterWindowMessage("TaskbarCreated");

    private readonly HwndSource _window;
    private readonly IntPtr _icon;
    private readonly Action _clicked;
    private readonly Action _menuWanted;
    private bool _shown;

    /// <summary>Prepares the icon; it is not shown before <see cref="Show"/>.</summary>
    /// <param name="clicked">Called when the icon is clicked.</param>
    /// <param name="menuWanted">Called when the icon is right-clicked, to open the menu.</param>
    public TrayIcon(Action clicked, Action menuWanted)
    {
        _clicked = clicked;
        _menuWanted = menuWanted;
        _window = new HwndSource(new HwndSourceParameters("ScanTalon notification icon") { Width = 0, Height = 0, WindowStyle = 0 });
        _window.AddHook(OnMessage);
        // The program's own icon, from the exe, in the small size the notification area uses.
        var small = new IntPtr[1];
        _icon = ExtractIconEx(Environment.ProcessPath ?? "", 0, null, small, 1) > 0 ? small[0] : IntPtr.Zero;
    }

    /// <summary>The hidden window, to bring forward before a menu opens so the menu closes when the user clicks elsewhere.</summary>
    public IntPtr Handle => _window.Handle;

    /// <summary>The text shown when the mouse rests on the icon.</summary>
    public string ToolTip { get; set; } = "ScanTalon";

    /// <summary>Puts the icon in the notification area (again).</summary>
    public void Show()
    {
        var data = Data();
        _shown = Shell_NotifyIcon(NimAdd, ref data) || Shell_NotifyIcon(NimModify, ref data);
    }

    /// <summary>Takes the icon away.</summary>
    public void Hide()
    {
        if (!_shown) return;
        var data = Data();
        Shell_NotifyIcon(NimDelete, ref data);
        _shown = false;
    }

    /// <summary>Takes the icon away and frees it.</summary>
    public void Dispose()
    {
        Hide();
        _window.Dispose();
        if (_icon != IntPtr.Zero) DestroyIcon(_icon);
    }

    /// <summary>Makes the hidden window the foreground window, as a menu for the icon needs (see <see cref="Handle"/>).</summary>
    public void BringForward() => SetForegroundWindow(Handle);

    private NotifyIconData Data() => new()
    {
        Size = Marshal.SizeOf<NotifyIconData>(),
        Window = _window.Handle,
        Id = 1,
        Flags = NifMessage | NifIcon | NifTip,
        CallbackMessage = CallbackMessage,
        Icon = _icon,
        Tip = ToolTip.Length <= 127 ? ToolTip : ToolTip[..127]
    };

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == CallbackMessage)
        {
            switch ((int)lParam)
            {
                case WmLButtonUp:
                    _clicked();
                    break;
                case WmRButtonUp:
                    _menuWanted();
                    break;
            }
            handled = true;
        }
        else if (msg == TaskbarCreated && _shown)
        {
            Show();
        }
        return IntPtr.Zero;
    }

    /// <summary>NOTIFYICONDATAW, up to the fields this uses and the ones before them.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        /// <summary>The size of this structure, so the shell knows which version it is.</summary>
        public int Size;
        /// <summary>The window that gets the icon's mouse messages.</summary>
        public IntPtr Window;
        /// <summary>Tells this program's icons apart; it has one.</summary>
        public int Id;
        /// <summary>Which of the fields below are filled in.</summary>
        public int Flags;
        /// <summary>The message the mouse events arrive as.</summary>
        public int CallbackMessage;
        /// <summary>The picture.</summary>
        public IntPtr Icon;
        /// <summary>The text shown when the mouse rests on the icon.</summary>
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        /// <summary>Not used.</summary>
        public int State;
        /// <summary>Not used.</summary>
        public int StateMask;
        /// <summary>Not used (balloon text).</summary>
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        /// <summary>Not used.</summary>
        public int TimeoutOrVersion;
        /// <summary>Not used (balloon title).</summary>
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        /// <summary>Not used.</summary>
        public int InfoFlags;
        /// <summary>Not used.</summary>
        public Guid Item;
        /// <summary>Not used.</summary>
        public IntPtr BalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "Shell_NotifyIconW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(int message, ref NotifyIconData data);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "ExtractIconExW")]
    private static extern int ExtractIconEx(string file, int index, IntPtr[]? large, IntPtr[]? small, int count);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterWindowMessageW")]
    private static extern int RegisterWindowMessage(string name);
}

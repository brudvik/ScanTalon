using System.IO;
using System.Security;
using System.Windows;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Windows.UI.Notifications;
using XmlDocument = Windows.Data.Xml.Dom.XmlDocument;

namespace ScanTalon.App.Services;

/// <summary>What a button in a notification asks for.</summary>
public enum ToastAction
{
    /// <summary>Bring the window to the front (the notification itself was clicked).</summary>
    Show,

    /// <summary>Open the saved file.</summary>
    Open,

    /// <summary>Show the saved file in Explorer.</summary>
    ShowInFolder
}

/// <summary>
/// Windows notifications ("toasts"), for a scan started with Ctrl+Alt+S or from the scanner's panel while
/// ScanTalon is in the background: "Saved: 2026-12-05 Faktura Example AS.pdf" with Open and Show in folder.
/// </summary>
/// <remarks>
/// <para>
/// ScanTalon is a plain desktop program, not a packaged app, so Windows does not know it as a sender of
/// notifications. It is introduced under <c>HKCU\Software\Classes\AppUserModelId</c> with its name and
/// icon, which is what Windows asks of unpackaged programs; this needs no administrator rights and is
/// done the first time a notification is shown.
/// </para>
/// <para>
/// A click on a button is reported through <see cref="Activated"/> while ScanTalon runs; after it has
/// closed, the notification simply goes away (no COM server is registered to start it again).
/// </para>
/// </remarks>
public sealed class Toasts(ILogger<Toasts> logger)
{
    /// <summary>The name Windows knows ScanTalon's notifications by.</summary>
    internal const string AppId = "ScanTalon.App";

    private bool _registered;

    /// <summary>A notification or one of its buttons was clicked; raised on the UI thread with what to do and the file.</summary>
    public event Action<ToastAction, string?>? Activated;

    /// <summary>Shows a notification; failures are logged and otherwise ignored, the message bar still says it.</summary>
    /// <param name="title">The first, bold line.</param>
    /// <param name="text">The second line.</param>
    /// <param name="file">A saved file to offer Open and Show in folder for, or null.</param>
    /// <param name="openText">The text of the Open button.</param>
    /// <param name="folderText">The text of the Show in folder button.</param>
    public void Show(string title, string text, string? file, string openText, string folderText)
    {
        try
        {
            Register();
            var actions = file is null ? "" :
                $"""<actions><action content="{Escape(openText)}" arguments="{Arguments(ToastAction.Open, file)}" activationType="foreground"/><action content="{Escape(folderText)}" arguments="{Arguments(ToastAction.ShowInFolder, file)}" activationType="foreground"/></actions>""";
            var xml = new XmlDocument();
            xml.LoadXml($"""<toast launch="{Arguments(ToastAction.Show, file)}"><visual><binding template="ToastGeneric"><text>{Escape(title)}</text><text>{Escape(text)}</text></binding></visual>{actions}</toast>""");

            var toast = new ToastNotification(xml);
            toast.Activated += (_, args) =>
            {
                if (args is not ToastActivatedEventArgs activated) return;
                var (action, path) = Parse(activated.Arguments);
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => Activated?.Invoke(action, path));
            };
            ToastNotificationManager.CreateToastNotifier(AppId).Show(toast);
        }
        catch (Exception ex)
        {
            // Notifications can be turned off or blocked by policy; the window still shows the message.
            logger.LogWarning(ex, "Could not show a Windows notification");
        }
    }

    /// <summary>Introduces ScanTalon to Windows as a sender of notifications, with its name and icon.</summary>
    private void Register()
    {
        if (_registered) return;
        var icon = Path.Combine(SettingsStore.AppDataFolder, "notification-icon.png");
        if (!File.Exists(icon) && System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/icon-32.png")) is { } resource)
        {
            Directory.CreateDirectory(SettingsStore.AppDataFolder);
            using var file = File.Create(icon);
            resource.Stream.CopyTo(file);
        }
        using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{AppId}");
        key.SetValue("DisplayName", "ScanTalon");
        key.SetValue("IconUri", icon);
        _registered = true;
    }

    private static string Arguments(ToastAction action, string? file) => Escape($"{action}|{file}");

    private static (ToastAction Action, string? File) Parse(string arguments)
    {
        var bar = arguments.IndexOf('|');
        var action = Enum.TryParse<ToastAction>(bar < 0 ? arguments : arguments[..bar], out var a) ? a : ToastAction.Show;
        var file = bar < 0 || bar == arguments.Length - 1 ? null : arguments[(bar + 1)..];
        return (action, file);
    }

    private static string Escape(string text) => SecurityElement.Escape(text) ?? "";
}

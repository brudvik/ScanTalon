using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using ScanTalon.App.Services;

namespace ScanTalon.App.Views;

/// <summary>
/// The body of the "Control from other programs" dialog. The examples follow the port and key, so they
/// can be copied as they are; <see cref="Settings"/> gives the result when the user saves.
/// </summary>
public partial class RemoteControlContent : UserControl
{
    private readonly Func<string> _newKey;
    private readonly int _port;

    /// <summary>Creates the view.</summary>
    /// <param name="settings">The settings now, with the key readable.</param>
    /// <param name="newKey">Makes a new key.</param>
    public RemoteControlContent(RemoteSettings settings, Func<string> newKey)
    {
        _newKey = newKey;
        _port = settings.Port;
        InitializeComponent();
        Enabled.IsChecked = settings.Enabled;
        Port.Text = settings.Port.ToString(CultureInfo.InvariantCulture);
        Key.Text = settings.Key;
        ShowExamples();
    }

    /// <summary>The settings as edited; a port that is not a number keeps the old one.</summary>
    public RemoteSettings Settings => new(Enabled.IsChecked == true, PortNumber, Key.Text);

    private int PortNumber => int.TryParse(Port.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is >= 1024 and <= 65535 ? port : _port;

    private void Changed(object sender, RoutedEventArgs e)
    {
        if (IsInitialized && Examples is not null) ShowExamples();
    }

    private void Copy_Click(object sender, RoutedEventArgs e) => Clipboard.SetText(Key.Text);

    private void NewKey_Click(object sender, RoutedEventArgs e)
    {
        Key.Text = _newKey();
        ShowExamples();
    }

    /// <summary>The command line, curl and PowerShell, with this computer's program path, port and key: commands, so not translated.</summary>
    private void ShowExamples()
    {
        var exe = Environment.ProcessPath ?? "ScanTalon.exe";
        var url = $"http://localhost:{PortNumber}";
        Examples.Text =
            $"\"{exe}\" --scan --profile \"Document\"{Environment.NewLine}{Environment.NewLine}" +
            $"curl -X POST {url}/scan -H \"Authorization: Bearer {Key.Text}\" -d \"{{\\\"profile\\\":\\\"Document\\\"}}\"{Environment.NewLine}{Environment.NewLine}" +
            $"Invoke-RestMethod -Method Post {url}/scan -Headers @{{ Authorization = \"Bearer {Key.Text}\" }} -Body '{{\"profile\":\"Document\"}}'";
    }
}

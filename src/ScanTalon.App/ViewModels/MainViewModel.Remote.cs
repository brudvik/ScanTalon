using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Domain.Documents;
using ScanTalon.Infrastructure.Remote;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.ViewModels;

// Control from other programs: the command line (ScanTalon.exe --scan --profile "Invoice") and the local
// API on 127.0.0.1 (see LocalApiServer), for Stream Deck, Home Assistant, Power Automate Desktop, scripts.
public sealed partial class MainViewModel
{
    private LocalApiServer? _api;

    /// <summary>Set when start-up is done, so a scan asked for on the command line waits for the scanner to be chosen.</summary>
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>A command line, from this start or a later one: scans into the save folder when it says <c>--scan</c>.</summary>
    internal async Task RunCommandLineAsync(CommandLine command)
    {
        if (!command.Scan) return;
        await _ready.Task;
        if (command.Profile is { } name && FindProfile(name) is null)
        {
            ShowWarning(() => Strings.Remote_UnknownProfile_Title, () => Text.Format(Strings.Remote_UnknownProfile, name));
            return;
        }
        await ScanToFolderWithProfileAsync(command.Profile is null ? null : FindProfile(command.Profile), SaveSource.CommandLine);
    }

    /// <summary>The scan profile named <paramref name="name"/>, ignoring case; null when there is none.</summary>
    private ScanProfile? FindProfile(string name) =>
        Profiles.FirstOrDefault(p => p.Value is not null && string.Equals(p.Text, name.Trim(), StringComparison.CurrentCultureIgnoreCase))?.Value;

    /// <summary>Opens the settings for control from other programs; applies them when the user saves.</summary>
    [RelayCommand]
    private async Task EditRemoteControlAsync()
    {
        var now = new RemoteSettings(_settings.RemoteApi, _settings.RemotePort, ApiKey());
        if (await _dialogs.EditRemoteControlAsync(now, NewApiKey) is not { } edited) return;
        _settings.RemoteApi = edited.Enabled;
        _settings.RemotePort = edited.Port;
        _settings.RemoteKey = Secrets.Protect(edited.Key);
        SaveSettings();
        StartLocalApi();
    }

    /// <summary>The key of the local API; made and saved the first time it is needed, so scripts keep it across starts.</summary>
    private string ApiKey()
    {
        var key = Secrets.Unprotect(_settings.RemoteKey);
        if (key.Length > 0) return key;
        key = NewApiKey();
        _settings.RemoteKey = Secrets.Protect(key);
        SaveSettings();
        return key;
    }

    /// <summary>A new random key: 32 bytes, as hex.</summary>
    private static string NewApiKey() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    /// <summary>Starts (or stops) the local API as the settings say; a port that is taken is told.</summary>
    private void StartLocalApi()
    {
        _api?.Dispose();
        _api = null;
        if (!_settings.RemoteApi) return;
        try
        {
            _api = new LocalApiServer(_settings.RemotePort, ApiKey(), request =>
                System.Windows.Application.Current.Dispatcher.InvokeAsync(() => RouteApiAsync(request)).Task.Unwrap(), _logger);
            _logger.LogInformation("The local API listens on 127.0.0.1:{Port}", _settings.RemotePort);
        }
        catch (Exception ex) when (ex is SocketException or ArgumentOutOfRangeException)
        {
            // Taken by another program, or a port outside 1-65535 written into the settings by hand.
            _logger.LogWarning(ex, "The local API could not use port {Port}", _settings.RemotePort);
            ShowWarning(() => Strings.Remote_PortTaken_Title, () => Text.Format(Strings.Remote_PortTaken, _settings.RemotePort));
        }
    }

    /// <summary>
    /// The local API's routes: <c>GET /status</c>, <c>POST /scan</c> (waits until the file is saved and
    /// answers with its JSON), <c>GET /last</c> (the last saved document's JSON) and <c>GET /last/file</c>.
    /// The error words ("busy", "no scanner", …) are for programs, not people.
    /// </summary>
    private async Task<LocalApiResponse> RouteApiAsync(LocalApiRequest request)
    {
        switch (request.Method, request.Path.TrimEnd('/').ToLowerInvariant())
        {
            case ("GET", "/status"):
                return LocalApiResponse.Json(200, JsonSerializer.Serialize(new
                {
                    version = typeof(MainViewModel).Assembly.GetName().Version?.ToString(3),
                    scanner = SelectedScanner?.Name,
                    canScan = ScanToFolderCommand.CanExecute(null),
                    busy = IsBusy,
                    waiting = WaitingActions,
                    profiles = Profiles.Where(p => p.Value is not null).Select(p => p.Text)
                }));
            case ("POST", "/scan"):
                return await ScanFromApiAsync(request.Body);
            case ("GET", "/last"):
                return _lastSaved is null ? LocalApiResponse.Error(404, "nothing saved yet") : LocalApiResponse.Json(200, _lastSaved.Json());
            case ("GET", "/last/file"):
                if (_lastSaved?.Files.FirstOrDefault() is not { } file || !System.IO.File.Exists(file)) return LocalApiResponse.Error(404, "nothing saved yet");
                return new LocalApiResponse(200, "application/octet-stream", await System.IO.File.ReadAllBytesAsync(file), System.IO.Path.GetFileName(file));
            default:
                return LocalApiResponse.Error(404, "no such route");
        }
    }

    /// <summary><c>POST /scan</c>, with an optional body <c>{"profile": "Invoice"}</c>.</summary>
    private async Task<LocalApiResponse> ScanFromApiAsync(string body)
    {
        string? name = null;
        try
        {
            if (body.Trim().Length > 0)
            {
                using var json = JsonDocument.Parse(body);
                if (json.RootElement.ValueKind != JsonValueKind.Object) return LocalApiResponse.Error(400, "body is not a JSON object");
                if (json.RootElement.TryGetProperty("profile", out var given) && given.ValueKind == JsonValueKind.String) name = given.GetString();
            }
        }
        catch (JsonException)
        {
            return LocalApiResponse.Error(400, "body is not JSON");
        }
        var profile = name is null ? null : FindProfile(name);
        if (name is not null && profile is null) return LocalApiResponse.Error(404, "no such profile");
        await _ready.Task;
        if (!ScanToFolderCommand.CanExecute(null)) return LocalApiResponse.Error(409, IsBusy ? "busy" : "no scanner");

        var before = _lastSaved;
        await ScanToFolderWithProfileAsync(profile, SaveSource.Api);
        return _lastSaved is { } saved && saved != before ? LocalApiResponse.Json(200, saved.Json()) : LocalApiResponse.Error(500, "not saved");
    }
}

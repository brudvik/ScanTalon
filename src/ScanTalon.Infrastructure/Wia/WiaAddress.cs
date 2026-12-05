using System.Buffers.Text;
using System.Text;

namespace ScanTalon.Infrastructure.Wia;

/// <summary>
/// Turns the device id of a scanner installed in Windows (a WIA device) into a scanner address, and back.
/// </summary>
/// <remarks>
/// <para>
/// The rest of the app identifies a scanner by one URI: the eSCL base address for network scanners. Giving
/// Windows scanners a URI of their own, <c>wia://scanner/{id}</c>, lets them use the same commands,
/// settings and scanner list without a second kind of identity everywhere.
/// </para>
/// <para>
/// Device ids contain backslashes, braces and '#', which URIs escape and unescape inconsistently, so the
/// id is stored base64url-encoded. That makes the round trip exact.
/// </para>
/// </remarks>
public static class WiaAddress
{
    /// <summary>The URI scheme of Windows scanners.</summary>
    public const string Scheme = "wia";

    /// <summary>The address of the scanner with WIA device id <paramref name="deviceId"/>.</summary>
    public static Uri Build(string deviceId) =>
        new($"{Scheme}://scanner/{Base64Url.EncodeToString(Encoding.UTF8.GetBytes(deviceId))}");

    /// <summary>True when <paramref name="uri"/> is the address of a Windows scanner.</summary>
    public static bool IsWia(Uri uri) => uri.IsAbsoluteUri && uri.Scheme == Scheme;

    /// <summary>Reads an address saved earlier, e.g. in the settings.</summary>
    /// <param name="text">The address as text.</param>
    /// <param name="uri">The address when <paramref name="text"/> is a Windows scanner's; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for a valid Windows scanner address.</returns>
    public static bool TryParse(string? text, out Uri uri)
    {
        uri = null!;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var parsed) || !IsWia(parsed) || TryGetDeviceId(parsed, out _) is false)
            return false;
        uri = parsed;
        return true;
    }

    /// <summary>The WIA device id in <paramref name="uri"/>.</summary>
    /// <exception cref="ArgumentException"><paramref name="uri"/> is not a valid Windows scanner address.</exception>
    public static string DeviceId(Uri uri) =>
        TryGetDeviceId(uri, out var id) ? id : throw new ArgumentException($"Not a Windows scanner address: {uri}", nameof(uri));

    private static bool TryGetDeviceId(Uri uri, out string id)
    {
        id = "";
        if (!IsWia(uri)) return false;
        try
        {
            id = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(uri.AbsolutePath.Trim('/')));
            return id.Length > 0;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

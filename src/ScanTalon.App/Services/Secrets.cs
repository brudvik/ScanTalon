using System.Runtime.InteropServices;
using System.Text;

namespace ScanTalon.App.Services;

/// <summary>
/// Keeps secrets in the settings file (the API keys and tokens in the header lines of HTTP actions)
/// encrypted for the Windows user (DPAPI): another user, or a copy of the file on another computer,
/// cannot read them.
/// </summary>
/// <remarks>
/// DPAPI through crypt32 directly, rather than the ProtectedData package, which would add a dependency
/// for two calls. Protected text starts with <see cref="Prefix"/>; text without it is taken as written,
/// so a value typed into the settings file by hand still works.
/// </remarks>
internal static class Secrets
{
    private const string Prefix = "dpapi:";
    private const int UiForbidden = 0x1;

    /// <summary>The text encrypted for this Windows user; empty stays empty.</summary>
    public static string Protect(string text)
    {
        if (string.IsNullOrEmpty(text) || text.StartsWith(Prefix, StringComparison.Ordinal)) return text;
        var protectedBytes = Transform(Encoding.UTF8.GetBytes(text), protect: true);
        return protectedBytes is null ? text : Prefix + Convert.ToBase64String(protectedBytes);
    }

    /// <summary>The plain text of a value from <see cref="Protect"/>; empty when it cannot be read (another user's, or damaged).</summary>
    public static string Unprotect(string text)
    {
        if (!text.StartsWith(Prefix, StringComparison.Ordinal)) return text;
        try
        {
            var plain = Transform(Convert.FromBase64String(text[Prefix.Length..]), protect: false);
            return plain is null ? "" : Encoding.UTF8.GetString(plain);
        }
        catch (FormatException)
        {
            return "";
        }
    }

    private static byte[]? Transform(byte[] data, bool protect)
    {
        var input = new Blob { Size = data.Length, Data = Marshal.AllocHGlobal(data.Length) };
        try
        {
            Marshal.Copy(data, 0, input.Data, data.Length);
            var ok = protect
                ? CryptProtectData(ref input, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out var output)
                : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output);
            if (!ok) return null;
            try
            {
                var result = new byte[output.Size];
                Marshal.Copy(output.Data, result, 0, output.Size);
                return result;
            }
            finally
            {
                LocalFree(output.Data);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(input.Data);
        }
    }

    /// <summary>DATA_BLOB: a length and a pointer.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Blob
    {
        /// <summary>The number of bytes.</summary>
        public int Size;

        /// <summary>The bytes.</summary>
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref Blob data, string? description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob result);

    [DllImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref Blob data, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob result);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}

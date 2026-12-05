using System.Text;

namespace ScanTalon.Domain.Documents;

/// <summary>What a <see cref="SaveAction"/> does with the saved file.</summary>
public enum SaveActionKind
{
    /// <summary>Starts a program or script with the file.</summary>
    Command,

    /// <summary>Sends the file, or only what was read from it, to a web address.</summary>
    Http,

    /// <summary>Copies the file to another folder.</summary>
    Copy
}

/// <summary>
/// Something done with the file(s) right after saving, to hand the document on: to an accounting
/// program, a document archive such as Paperless-ngx, a workflow service (n8n, Power Automate, Make), a
/// script of one's own, or a folder another program watches.
/// </summary>
/// <remarks>
/// The texts may hold placeholders that are filled in from the saved document, such as <c>{file}</c>,
/// <c>{sender}</c> or <c>{amount}</c> (see <see cref="SaveActionText"/>). Programs also get every detail
/// as JSON on standard input and as <c>SCANTALON_*</c> environment variables, and HTTP calls send the
/// same JSON, so a receiver needs no parsing of its own.
/// </remarks>
/// <param name="Name">The user's name for it, shown in messages ("Paperless", "Accounting").</param>
/// <param name="Kind">What it does.</param>
/// <param name="Target">The program or script, the web address, or the folder.</param>
/// <param name="Arguments">
/// For a program: its arguments, split like a command line, with quotes around parts that hold spaces
/// (<c>--file "{file}"</c>); <c>{files}</c> on its own gives one argument per file. For an HTTP upload:
/// extra form fields, one <c>name=value</c> per line. Not used for a copy.
/// </param>
/// <param name="Headers">For HTTP: header lines such as <c>Authorization: Token …</c>, one per line.</param>
/// <param name="FileField">
/// For HTTP: the form field the file is uploaded in ("file", "document" for Paperless-ngx); empty sends
/// only the details as JSON, with the file's path, and no file.
/// </param>
/// <param name="When">Only for documents whose kind or sender contains this text, ignoring case; empty for every document.</param>
/// <param name="Profile">Only when saving with this scan profile (its name); empty for any.</param>
/// <param name="Enabled">Off keeps the action without running it.</param>
public sealed record SaveAction(
    string Name, SaveActionKind Kind, string Target, string Arguments = "", string Headers = "", string FileField = "",
    string When = "", string Profile = "", bool Enabled = true)
{
    /// <summary>Whether the action runs for a document of this kind, sender and profile.</summary>
    public bool AppliesTo(string? kind, string? sender, string? profile)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(Target)) return false;
        if (!string.IsNullOrWhiteSpace(Profile) && !string.Equals(Profile.Trim(), profile?.Trim(), StringComparison.CurrentCultureIgnoreCase)) return false;
        return string.IsNullOrWhiteSpace(When) || SaveActionText.Normalize($"{kind} {sender}").Contains(SaveActionText.Normalize(When), StringComparison.Ordinal);
    }
}

/// <summary>Fills the placeholders of a <see cref="SaveAction"/>, and splits a command line into arguments.</summary>
public static class SaveActionText
{
    /// <summary>
    /// Replaces every <c>{name}</c> known in <paramref name="values"/> with its value, passed through
    /// <paramref name="encode"/> (URL encoding in a web address, for instance). Unknown names stay as written.
    /// </summary>
    public static string Expand(string template, IReadOnlyDictionary<string, string> values, Func<string, string>? encode = null)
    {
        var result = new StringBuilder(template.Length);
        var at = 0;
        while (at < template.Length)
        {
            var open = template.IndexOf('{', at);
            var close = open < 0 ? -1 : template.IndexOf('}', open + 1);
            if (open < 0 || close < 0)
            {
                result.Append(template, at, template.Length - at);
                break;
            }
            result.Append(template, at, open - at);
            var name = template[(open + 1)..close];
            if (values.TryGetValue(name.ToLowerInvariant(), out var value)) result.Append(encode is null ? value : encode(value));
            else result.Append(template, open, close - open + 1);
            at = close + 1;
        }
        return result.ToString();
    }

    /// <summary>
    /// Splits a command line into arguments before the placeholders are filled in, so a value with
    /// spaces or quotes in it stays one argument and can never add arguments of its own.
    /// </summary>
    public static IReadOnlyList<string> SplitArguments(string commandLine)
    {
        var arguments = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        var any = false;
        foreach (var c in commandLine)
        {
            if (c == '"')
            {
                quoted = !quoted;
                any = true;
            }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (any) arguments.Add(current.ToString());
                current.Clear();
                any = false;
            }
            else
            {
                current.Append(c);
                any = true;
            }
        }
        if (any) arguments.Add(current.ToString());
        return arguments;
    }

    /// <summary>Lower case with single spaces, for comparing a condition with the kind and sender.</summary>
    internal static string Normalize(string text) => string.Join(' ', text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
}

using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Infrastructure.SaveActions;

/// <summary>
/// Sends the saved document to a web address with POST: the file as a form upload, or only its details as
/// JSON (with the file's path) for webhooks of workflow services. Also asks a web address before saving.
/// </summary>
/// <remarks>
/// <para>
/// An upload puts each file in the form field named by <see cref="SaveAction.FileField"/>, and the extra
/// fields of <see cref="SaveAction.Arguments"/> (<c>name=value</c> per line); without extra fields, the
/// JSON goes along as a field named <c>metadata</c>. Placeholders in the address are URL-encoded; line
/// breaks are taken out of header values, so a value cannot add a header.
/// </para>
/// <para>
/// Every call carries the document's id in <see cref="IdHeader"/>. With a <see cref="SaveAction.Secret"/>,
/// it also carries <see cref="TimestampHeader"/> (Unix seconds) and <see cref="SignatureHeader"/>:
/// <c>sha256=</c> and the HMAC-SHA256, with the secret, of the timestamp, a dot and the exact body, in hex.
/// The receiver can tell the call came from this ScanTalon and was not changed, and by refusing old
/// timestamps it also refuses a recorded call sent again.
/// </para>
/// <para>
/// Redirects are not followed (see the HTTP client in the dependency injection): one would carry the
/// headers, the signed body and the files to another host. Only the first <see cref="MaxAnswer"/> bytes of
/// an answer are read, so a broken or hostile server cannot fill the memory.
/// </para>
/// <para>
/// A status outside 200–299 counts as a failure, reported with the status and the start of the answer.
/// One that may pass is reported as <see cref="ErrorCode.SaveActionUnavailable"/>, so the call waits in
/// the queue: no connection, no answer in time, or a server that says it is busy or down (408, 429, 5xx).
/// When the answer names where the document went (a <c>url</c> or <c>link</c> in its JSON, or a Location
/// header), that is passed on as <see cref="SaveActionResult.Link"/>.
/// </para>
/// </remarks>
internal sealed class HttpAction(IHttpClientFactory httpFactory)
{
    /// <summary>The name of the HTTP client for these calls (a longer timeout, as uploads may be large).</summary>
    public const string HttpClientName = "save-actions";

    /// <summary>The header with the document's id (see <see cref="SavedDocument.Id"/>).</summary>
    public const string IdHeader = "X-ScanTalon-Id";

    /// <summary>The header with the signature of the body, when the action has a secret.</summary>
    public const string SignatureHeader = "X-ScanTalon-Signature";

    /// <summary>The header with the time the call was signed, in Unix seconds; part of what is signed.</summary>
    public const string TimestampHeader = "X-ScanTalon-Timestamp";

    /// <summary>The most of an answer that is read: enough for any status text, link or hook answer.</summary>
    internal const int MaxAnswer = 1024 * 1024;

    /// <summary>Makes the call after saving.</summary>
    public async Task<SaveActionResult> RunAsync(SaveAction action, SavedDocument saved, CancellationToken cancellationToken)
    {
        var streams = new List<Stream>();
        try
        {
            HttpContent content = string.IsNullOrWhiteSpace(action.FileField)
                ? new StringContent(saved.Json(), Encoding.UTF8, "application/json")
                : Upload(action, saved, streams);
            var (status, _, link) = await SendAsync(action, saved, content, cancellationToken);
            return new SaveActionResult(status, link);
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // The saved file was moved or deleted: trying again would not help.
            throw new DomainException(ErrorCode.SaveActionFailed, action.Name, ex.Message);
        }
        finally
        {
            foreach (var stream in streams) stream.Dispose();
        }
    }

    /// <summary>A step before saving: posts <paramref name="json"/> and returns the answer's body.</summary>
    public async Task<string> AskAsync(SaveAction action, string json, SavedDocument document, CancellationToken cancellationToken) =>
        (await SendAsync(action, document, new StringContent(json, Encoding.UTF8, "application/json"), cancellationToken)).Body;

    /// <summary>Whether a refusal with <paramref name="status"/> may pass: the server is busy, down or behind a gateway that is.</summary>
    internal static bool MayPass(int status) => status is 408 or 429 or >= 500;

    /// <summary>
    /// <c>sha256=</c> and the HMAC-SHA256, with <paramref name="secret"/>, of <paramref name="timestamp"/>, a dot
    /// and <paramref name="body"/>, in lower-case hex.
    /// </summary>
    internal static string Sign(string secret, long timestamp, byte[] body)
    {
        var prefix = Encoding.ASCII.GetBytes($"{timestamp}.");
        var signed = new byte[prefix.Length + body.Length];
        prefix.CopyTo(signed, 0);
        body.CopyTo(signed, prefix.Length);
        return "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), signed));
    }

    /// <summary>Posts <paramref name="content"/> with the action's headers, the id and the signature; returns the status, the body and a link.</summary>
    private async Task<(string Status, string Body, string? Link)> SendAsync(SaveAction action, SavedDocument saved, HttpContent content, CancellationToken cancellationToken)
    {
        var values = saved.Values();
        if (!Uri.TryCreate(SaveActionText.Expand(action.Target.Trim(), values, Uri.EscapeDataString), UriKind.Absolute, out var address)
            || address.Scheme is not ("http" or "https"))
            // The address itself is left out: in some services it is the secret.
            throw new DomainException(ErrorCode.SaveActionFailed, action.Name, "not a web address (http:// or https://)");

        using var request = new HttpRequestMessage(HttpMethod.Post, address);
        foreach (var line in action.Headers.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0) continue;
            var value = SaveActionText.Expand(line[(colon + 1)..].Trim(), values).Replace("\r", "").Replace("\n", "");
            if (value.Length > 0) request.Headers.TryAddWithoutValidation(line[..colon].Trim(), value);
        }
        if (saved.Id.Length > 0) request.Headers.TryAddWithoutValidation(IdHeader, saved.Id);

        try
        {
            if (action.Secret.Length > 0)
            {
                // The signature covers the exact bytes sent, so the body is made once and sent as made.
                var bytes = await content.ReadAsByteArrayAsync(cancellationToken);
                var signed = new ByteArrayContent(bytes);
                foreach (var header in content.Headers) signed.Headers.TryAddWithoutValidation(header.Key, header.Value);
                request.Content = signed;
                var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                request.Headers.TryAddWithoutValidation(TimestampHeader, timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture));
                request.Headers.TryAddWithoutValidation(SignatureHeader, Sign(action.Secret, timestamp, bytes));
                content.Dispose();
            }
            // The request owns the content from here, and disposes it with itself.
            else request.Content = content;

            var http = httpFactory.CreateClient(HttpClientName);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var body = await ReadAnswerAsync(response.Content, cancellationToken);
            var status = $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}";
            if (!response.IsSuccessStatusCode)
                throw new DomainException(MayPass((int)response.StatusCode) ? ErrorCode.SaveActionUnavailable : ErrorCode.SaveActionFailed,
                    action.Name, $"{status}{(body.Length > 0 ? ": " + Shorten(body) : "")}");
            return (status, body, LinkIn(body, response.Headers.Location, address));
        }
        catch (HttpRequestException ex)
        {
            // No answer at all: no network, the server is off, or its name is not known right now.
            throw new DomainException(ErrorCode.SaveActionUnavailable, action.Name, ex.Message);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DomainException(ErrorCode.SaveActionUnavailable, action.Name, $"{address.Host} did not answer in time ({ex.Message})");
        }
    }

    /// <summary>
    /// The answer as text: at most <see cref="MaxAnswer"/> bytes, in the character set it names, or UTF-8
    /// when it names none or one that is not known.
    /// </summary>
    internal static async Task<string> ReadAnswerAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[MaxAnswer];
        var length = 0;
        int read;
        while (length < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(length), cancellationToken)) > 0) length += read;
        var encoding = Encoding.UTF8;
        try
        {
            if (content.Headers.ContentType?.CharSet is { Length: > 0 } charset) encoding = Encoding.GetEncoding(charset.Trim('"'));
        }
        catch (ArgumentException)
        {
            // An unknown character set: read it as UTF-8, which most servers mean anyway.
        }
        return encoding.GetString(buffer, 0, length);
    }

    /// <summary>Where the answer says the document went: <c>url</c> or <c>link</c> in a JSON answer, or the Location header; only http(s).</summary>
    internal static string? LinkIn(string body, Uri? location, Uri address)
    {
        var trimmed = body.TrimStart();
        if (trimmed.StartsWith('{'))
        {
            try
            {
                using var json = JsonDocument.Parse(trimmed);
                foreach (var property in json.RootElement.EnumerateObject())
                    if (property.Name.ToLowerInvariant() is "url" or "link" && property.Value.ValueKind == JsonValueKind.String
                        && Uri.TryCreate(address, property.Value.GetString(), out var found) && found.Scheme is "http" or "https")
                        return found.ToString();
            }
            catch (JsonException)
            {
                // Not JSON after all: no link.
            }
        }
        return location is not null && Uri.TryCreate(address, location, out var moved) && moved.Scheme is "http" or "https" ? moved.ToString() : null;
    }

    /// <summary>The form with the files and the extra fields.</summary>
    private static MultipartFormDataContent Upload(SaveAction action, SavedDocument saved, List<Stream> streams)
    {
        var values = saved.Values();
        var form = new MultipartFormDataContent();
        foreach (var file in saved.Files)
        {
            var stream = File.OpenRead(file);
            streams.Add(stream);
            var part = new StreamContent(stream);
            part.Headers.ContentType = new MediaTypeHeaderValue(ContentType(file));
            form.Add(part, action.FileField.Trim(), Path.GetFileName(file));
        }

        var fields = action.Arguments.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => l.Split('=', 2)).Where(p => p.Length == 2 && p[0].Trim().Length > 0).ToList();
        foreach (var field in fields)
            form.Add(new StringContent(SaveActionText.Expand(field[1].Trim(), values), Encoding.UTF8), field[0].Trim());
        if (fields.Count == 0) form.Add(new StringContent(saved.Json(), Encoding.UTF8, "application/json"), "metadata");
        return form;
    }

    /// <summary>The media type of a saved file, by its extension; shared with the e-mail attachments.</summary>
    internal static string ContentType(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".tif" or ".tiff" => "image/tiff",
        _ => "application/octet-stream"
    };

    private static string Shorten(string text)
    {
        var flat = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return flat.Length <= 200 ? flat : flat[..200] + " …";
    }
}

using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Infrastructure.SaveActions;

/// <summary>
/// Sends the saved document to a web address with POST: the file as a form upload, or only its details as
/// JSON (with the file's path) for webhooks of workflow services.
/// </summary>
/// <remarks>
/// <para>
/// An upload puts each file in the form field named by <see cref="SaveAction.FileField"/>, and the extra
/// fields of <see cref="SaveAction.Arguments"/> (<c>name=value</c> per line); without extra fields, the
/// JSON goes along as a field named <c>metadata</c>. Placeholders in the address are URL-encoded; line
/// breaks are taken out of header values, so a value cannot add a header.
/// </para>
/// <para>
/// A status outside 200–299 counts as a failure, reported with the status and the start of the answer,
/// which is where servers say what was wrong.
/// </para>
/// <para>
/// A failure that may pass is reported as <see cref="ErrorCode.SaveActionUnavailable"/>, so the call
/// waits in the queue and is made again later: no connection, no answer in time, or a server that says it
/// is busy or down (408, 429, 5xx). Any other answer means the server refused (a wrong token, a wrong
/// address), and trying again would only fail the same way.
/// </para>
/// </remarks>
internal sealed class HttpAction(IHttpClientFactory httpFactory)
{
    /// <summary>The name of the HTTP client for these calls (a longer timeout, as uploads may be large).</summary>
    public const string HttpClientName = "save-actions";

    /// <summary>Makes the call.</summary>
    public async Task<string> RunAsync(SaveAction action, SavedDocument saved, CancellationToken cancellationToken)
    {
        var values = saved.Values();
        if (!Uri.TryCreate(SaveActionText.Expand(action.Target.Trim(), values, Uri.EscapeDataString), UriKind.Absolute, out var address)
            || address.Scheme is not ("http" or "https"))
            throw new DomainException(ErrorCode.SaveActionFailed, action.Name, $"\"{action.Target}\" is not a web address (http:// or https://)");

        using var request = new HttpRequestMessage(HttpMethod.Post, address);
        foreach (var line in action.Headers.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0) continue;
            var value = SaveActionText.Expand(line[(colon + 1)..].Trim(), values).Replace("\r", "").Replace("\n", "");
            request.Headers.TryAddWithoutValidation(line[..colon].Trim(), value);
        }

        var streams = new List<Stream>();
        try
        {
            request.Content = string.IsNullOrWhiteSpace(action.FileField)
                ? new StringContent(saved.Json(), Encoding.UTF8, "application/json")
                : Upload(action, saved, values, streams);
            var http = httpFactory.CreateClient(HttpClientName);
            using var response = await http.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var status = $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}";
            if (!response.IsSuccessStatusCode)
                throw new DomainException(MayPass((int)response.StatusCode) ? ErrorCode.SaveActionUnavailable : ErrorCode.SaveActionFailed,
                    action.Name, $"{status}{(body.Length > 0 ? ": " + Shorten(body) : "")}");
            return status;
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
        catch (IOException ex)
        {
            throw new DomainException(ErrorCode.SaveActionFailed, action.Name, ex.Message);
        }
        finally
        {
            foreach (var stream in streams) stream.Dispose();
        }
    }

    /// <summary>Whether a refusal with <paramref name="status"/> may pass: the server is busy, down or behind a gateway that is.</summary>
    internal static bool MayPass(int status) => status is 408 or 429 or >= 500;

    /// <summary>The form with the files and the extra fields.</summary>
    private static MultipartFormDataContent Upload(SaveAction action, SavedDocument saved, IReadOnlyDictionary<string, string> values, List<Stream> streams)
    {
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

    private static string ContentType(string file) => Path.GetExtension(file).ToLowerInvariant() switch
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

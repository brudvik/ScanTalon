using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Text;
using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Infrastructure.SaveActions;

/// <summary>
/// Sends the saved file(s) by e-mail through an SMTP server: to the receipt inbox of an accounting program,
/// a document archive that takes mail, or a person.
/// </summary>
/// <remarks>
/// <para>
/// The server is given as <c>host:port</c>. Port 587 (and any other but 25) uses STARTTLS, which is what
/// mail providers ask for; port 25 is for a relay on the local network, without encryption. Port 465
/// (TLS from the start) is not supported by .NET's SMTP client; providers offer 587 too.
/// </para>
/// <para>
/// A server that cannot be reached, or answers that it is busy (4xx), may pass, so the mail waits in the
/// queue; a refusal (a wrong password, an unknown address) is reported at once.
/// </para>
/// </remarks>
internal sealed class MailAction
{
    /// <summary>How long a server may take to accept the mail before it counts as not answering.</summary>
    internal TimeSpan SendTimeout { get; init; } = TimeSpan.FromSeconds(100);

    /// <summary>Sends the mail with the files attached.</summary>
    public async Task<SaveActionResult> RunAsync(SaveAction action, SavedDocument saved, CancellationToken cancellationToken)
    {
        var values = saved.Values();
        if (!TryServer(action.Server, out var host, out var port))
            throw new DomainException(ErrorCode.SaveActionFailed, action.Name, $"\"{action.Server}\" is not a mail server (host:port, e.g. smtp.example.com:587)");

        using var message = new MailMessage { SubjectEncoding = Encoding.UTF8, BodyEncoding = Encoding.UTF8 };
        try
        {
            message.From = new MailAddress(action.User.Trim());
            foreach (var to in action.Target.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                message.To.Add(new MailAddress(SaveActionText.Expand(to, values)));
        }
        catch (FormatException ex)
        {
            throw new DomainException(ErrorCode.SaveActionFailed, action.Name, ex.Message);
        }
        if (message.To.Count == 0) throw new DomainException(ErrorCode.SaveActionFailed, action.Name, "no address to send to");

        // One line: a line break in a subject would start a header of its own.
        message.Subject = SaveActionText.Expand(action.Arguments.Trim(), values).Replace("\r", " ").Replace("\n", " ").Trim();
        if (message.Subject.Length == 0) message.Subject = values["name"];
        message.Body = message.Subject;
        foreach (var file in saved.Files) message.Attachments.Add(new Attachment(file, HttpAction.ContentType(file)));

        using var client = new SmtpClient(host, port)
        {
            EnableSsl = port != 25,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            // A little over SendTimeout, so the cancellation below comes first and is reported as "did not answer".
            Timeout = (int)(SendTimeout + TimeSpan.FromSeconds(15)).TotalMilliseconds,
            Credentials = action.Secret.Length > 0 ? new NetworkCredential(action.User.Trim(), action.Secret) : null
        };
        // SendMailAsync does not honour Timeout, so a server that never answers (port 465 waits for TLS that
        // never starts) would keep the save busy for good: give up after the same time instead.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(SendTimeout);
        try
        {
            await client.SendMailAsync(message, limit.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DomainException(ErrorCode.SaveActionUnavailable, action.Name, $"{host}:{port} did not answer in time");
        }
        catch (SmtpException) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // The client noticed the cancellation as an error of its own: the server still did not answer.
            throw new DomainException(ErrorCode.SaveActionUnavailable, action.Name, $"{host}:{port} did not answer in time");
        }
        catch (SmtpException ex)
        {
            throw new DomainException(MayPass(ex) ? ErrorCode.SaveActionUnavailable : ErrorCode.SaveActionFailed, action.Name, Describe(ex));
        }
        catch (Exception ex) when (ex is IOException or SocketException)
        {
            throw new DomainException(ErrorCode.SaveActionUnavailable, action.Name, ex.Message);
        }
        return new SaveActionResult($"Sent to {message.To}");
    }

    /// <summary>Whether a failure may pass: no connection, or the server says it is busy for now (4xx).</summary>
    internal static bool MayPass(SmtpException ex) =>
        ex.InnerException is SocketException or IOException || ex.StatusCode is SmtpStatusCode.ServiceNotAvailable or SmtpStatusCode.MailboxBusy
            or SmtpStatusCode.LocalErrorInProcessing or SmtpStatusCode.InsufficientStorage or SmtpStatusCode.ServiceClosingTransmissionChannel;

    /// <summary>Reads <c>host:port</c>; the port defaults to 587.</summary>
    internal static bool TryServer(string server, out string host, out int port)
    {
        var text = server.Trim();
        var colon = text.LastIndexOf(':');
        host = colon > 0 ? text[..colon] : text;
        port = 587;
        if (colon > 0 && !int.TryParse(text[(colon + 1)..], out port)) return false;
        return host.Length > 0 && port is > 0 and < 65536 && Uri.CheckHostName(host) != UriHostNameType.Unknown;
    }

    private static string Describe(SmtpException ex) =>
        ex.InnerException is { } inner && !ex.Message.Contains(inner.Message, StringComparison.Ordinal) ? $"{ex.Message} ({inner.Message})" : ex.Message;
}

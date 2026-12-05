using System.Net;
using System.Net.Http;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Application.Documents.Insights;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using ScanTalon.Infrastructure.SaveActions;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Signed webhooks with the document's id, links in answers, steps before saving through a program and a web
/// address, and e-mail: the server's form, and which failures wait in the queue.
/// </summary>
public sealed class IntegrationRunnerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("scantalon-integration-").FullName;

    private SavedDocument Saved()
    {
        var file = Path.Combine(_folder, "invoice.pdf");
        File.WriteAllText(file, "%PDF-1.4 test");
        return new SavedDocument([file], DocumentInsights.None with { Sender = "Example AS" }, null, 1, SaveSource.App, "", SavedDocument.IdOf([file]));
    }

    [Fact]
    public async Task A_signed_call_carries_the_id_and_an_hmac_of_the_exact_body()
    {
        var capture = new Capture(HttpStatusCode.OK);
        var saved = Saved();
        await new HttpAction(new Factory(capture)).RunAsync(new SaveAction("Hook", SaveActionKind.Http, "https://hooks.local/x", Secret: "s3cret"), saved, CancellationToken.None);

        Assert.Equal(saved.Id, capture.Header(HttpAction.IdHeader));
        var timestamp = long.Parse(capture.Header(HttpAction.TimestampHeader)!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - timestamp, 0, 60);
        Assert.Equal(HttpAction.Sign("s3cret", timestamp, capture.Bytes), capture.Header(HttpAction.SignatureHeader));
        Assert.Equal("application/json", capture.ContentType);
        // A receiver checks with its own copy of the secret: the HMAC of "timestamp." and the body as received.
        var signed = System.Text.Encoding.ASCII.GetBytes($"{timestamp}.").Concat(capture.Bytes).ToArray();
        Assert.Equal("sha256=" + Convert.ToHexStringLower(System.Security.Cryptography.HMACSHA256.HashData("s3cret"u8, signed)), capture.Header(HttpAction.SignatureHeader));
    }

    [Fact]
    public async Task An_unsigned_call_has_no_signature_and_an_upload_keeps_its_form()
    {
        var capture = new Capture(HttpStatusCode.OK);
        await new HttpAction(new Factory(capture)).RunAsync(new SaveAction("Up", SaveActionKind.Http, "https://up.local/", FileField: "file", Secret: "k"), Saved(), CancellationToken.None);
        Assert.StartsWith("multipart/form-data", capture.ContentType);
        Assert.NotNull(capture.Header(HttpAction.SignatureHeader));

        var plain = new Capture(HttpStatusCode.OK);
        await new HttpAction(new Factory(plain)).RunAsync(new SaveAction("Hook", SaveActionKind.Http, "https://hooks.local/x"), Saved(), CancellationToken.None);
        Assert.Null(plain.Header(HttpAction.SignatureHeader));
    }

    [Theory]
    [InlineData("""{"id": 7, "url": "/documents/7/"}""", null, "https://dms.local/documents/7/")]
    [InlineData("""{"link": "javascript:alert(1)"}""", null, null)]
    [InlineData("created", "https://dms.local/d/9", "https://dms.local/d/9")]
    [InlineData("""{"task": "abc"}""", null, null)]
    public void The_link_comes_from_the_answer_or_its_location(string body, string? location, string? expected)
    {
        Assert.Equal(expected, HttpAction.LinkIn(body, location is null ? null : new Uri(location), new Uri("https://dms.local/api/post/")));
    }

    [Fact]
    public async Task A_web_address_before_saving_gets_the_question_and_its_answer_comes_back()
    {
        var capture = new Capture(HttpStatusCode.OK, """{"name": "From the server"}""");
        var answer = await new HttpAction(new Factory(capture)).AskAsync(new SaveAction("Name", SaveActionKind.Http, "https://names.local/", BeforeSave: true),
            """{"stage": "before"}""", Saved(), CancellationToken.None);
        Assert.Equal("""{"name": "From the server"}""", answer);
        Assert.Equal("""{"stage": "before"}""", System.Text.Encoding.UTF8.GetString(capture.Bytes));
    }

    [Fact]
    public async Task A_script_before_saving_reads_the_question_and_its_output_is_the_answer()
    {
        var script = Path.Combine(_folder, "name.ps1");
        File.WriteAllText(script, """
            $q = [Console]::In.ReadToEnd() | ConvertFrom-Json
            Write-Output "thinking"
            Write-Output (@{ name = "$($q.sender) - checked" } | ConvertTo-Json -Compress)
            """);
        var output = await new ProgramAction().AskAsync(new SaveAction("Name", SaveActionKind.Command, script, BeforeSave: true),
            """{"sender": "Example AS"}""", Saved(), CancellationToken.None);
        Assert.Equal("Example AS - checked", SaveHookAnswer.Parse(output).Name);
    }

    [Theory]
    [InlineData("smtp.example.com:587", true, "smtp.example.com", 587)]
    [InlineData("smtp.example.com", true, "smtp.example.com", 587)]
    [InlineData("relay.local:25", true, "relay.local", 25)]
    [InlineData("smtp.example.com:x", false, "smtp.example.com", 0)]
    [InlineData("", false, "", 587)]
    public void The_mail_server_is_host_and_port(string server, bool valid, string host, int port)
    {
        Assert.Equal(valid, MailAction.TryServer(server, out var h, out var p));
        if (valid) Assert.Equal((host, port), (h, p));
    }

    [Fact]
    public async Task A_mail_server_that_cannot_be_reached_waits_but_a_wrong_address_is_refused_at_once()
    {
        var mail = new SaveAction("Mail", SaveActionKind.Email, "accounts@example.com", "{name}", Server: "127.0.0.1:9", User: "me@example.com", Secret: "pw");
        var unreachable = await Assert.ThrowsAsync<DomainException>(() => new MailAction().RunAsync(mail, Saved(), CancellationToken.None));
        Assert.Equal(ErrorCode.SaveActionUnavailable, unreachable.Code);

        var wrong = await Assert.ThrowsAsync<DomainException>(() => new MailAction().RunAsync(mail with { Target = "not an address" }, Saved(), CancellationToken.None));
        Assert.Equal(ErrorCode.SaveActionFailed, wrong.Code);
    }

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Answers every request with <paramref name="status"/> and keeps what was sent.</summary>
    [Fact]
    public async Task An_answer_in_an_unknown_character_set_is_read_as_utf8_and_cut_at_the_limit()
    {
        var content = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(new string('x', HttpAction.MaxAnswer + 10)));
        content.Headers.TryAddWithoutValidation("Content-Type", "text/plain; charset=bogus");
        Assert.Equal(HttpAction.MaxAnswer, (await HttpAction.ReadAnswerAsync(content, CancellationToken.None)).Length);
    }

    [Fact]
    public async Task A_connection_dropped_halfway_waits_in_the_queue_instead_of_escaping()
    {
        var action = new SaveAction("Hook", SaveActionKind.Http, "https://hooks.local/x");
        var ex = await Assert.ThrowsAsync<DomainException>(() => SaveActionRunner.GuardAsync<int>(action, CancellationToken.None, () => throw new IOException("reset")));
        Assert.Equal(ErrorCode.SaveActionUnavailable, ex.Code);
        var odd = await Assert.ThrowsAsync<DomainException>(() => SaveActionRunner.GuardAsync<int>(action, CancellationToken.None, () => throw new InvalidOperationException("charset")));
        Assert.Equal(ErrorCode.SaveActionFailed, odd.Code);
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SaveActionRunner.GuardAsync<int>(action, stop.Token, () => throw new OperationCanceledException(stop.Token)));
    }

    [Fact]
    public async Task A_mail_server_that_never_answers_gives_up_and_waits_in_the_queue()
    {
        var silent = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        try
        {
            var port = ((IPEndPoint)silent.LocalEndpoint).Port;
            var action = new SaveAction("Mail", SaveActionKind.Email, "to@example.com", Server: $"127.0.0.1:{port}", User: "from@example.com");
            var mail = new MailAction { SendTimeout = TimeSpan.FromSeconds(1) };
            var ex = await Assert.ThrowsAsync<DomainException>(() => mail.RunAsync(action, Saved(), CancellationToken.None)).WaitAsync(TimeSpan.FromSeconds(20));
            Assert.True(ex.Code == ErrorCode.SaveActionUnavailable, string.Join(" | ", ex.Arguments));
        }
        finally
        {
            silent.Stop();
        }
    }

    private sealed class Capture(HttpStatusCode status, string answer = "") : HttpMessageHandler
    {
        private HttpRequestMessage? _request;

        public byte[] Bytes { get; private set; } = [];

        public string? ContentType { get; private set; }

        public string? Header(string name) => _request!.Headers.TryGetValues(name, out var values) ? values.Single() : null;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _request = request;
            Bytes = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            ContentType = request.Content?.Headers.ContentType?.MediaType;
            return new HttpResponseMessage(status) { Content = new StringContent(answer) };
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}

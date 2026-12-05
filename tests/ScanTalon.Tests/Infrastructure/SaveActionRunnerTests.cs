using System.Net;
using System.Net.Http;
using System.Text.Json;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Application.Documents.Insights;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using ScanTalon.Infrastructure.SaveActions;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// The actions after saving, run for real: a PowerShell script gets the arguments, the environment and the
/// JSON (and a hostile "sender" stays one harmless argument), an upload sends the file and the fields, and
/// a copy never replaces a file.
/// </summary>
public sealed class SaveActionRunnerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("scantalon-actions-").FullName;

    private SavedDocument Saved(string sender = "Example AS")
    {
        var file = Path.Combine(_folder, "2026-12-01 Faktura.pdf");
        File.WriteAllText(file, "%PDF-1.4 test");
        var insights = DocumentInsights.None with { Kind = "Faktura", Sender = sender, Amount = 12500m, Kid = "1234567890128" };
        return new SavedDocument([file], insights, "Document", 2, SaveSource.Panel);
    }

    [Fact]
    public void The_json_and_the_values_hold_every_detail_in_a_fixed_form()
    {
        var saved = Saved();
        var json = JsonDocument.Parse(saved.Json()).RootElement;
        Assert.Equal("12500.00", json.GetProperty("amount").GetString());
        Assert.Equal("panel", json.GetProperty("source").GetString());
        Assert.Equal(saved.Files[0], json.GetProperty("files")[0].GetString());
        Assert.Equal("Faktura", saved.Values()["kind"]);
        Assert.Equal("2", saved.Values()["pages"]);
    }

    [Fact]
    public async Task A_script_gets_arguments_environment_and_json_and_text_from_the_page_cannot_become_a_command()
    {
        var script = Path.Combine(_folder, "receive.ps1");
        var report = Path.Combine(_folder, "report.txt");
        File.WriteAllText(script, $$"""
            $json = [Console]::In.ReadToEnd() | ConvertFrom-Json
            Set-Content -Encoding UTF8 -Path '{{report}}' -Value @("count=$($args.Count)", "a0=$($args[0])", "a1=$($args[1])", "env=$env:SCANTALON_AMOUNT", "json=$($json.kid)")
            Write-Output "received"
            """);
        var hostile = "Evil\"; Remove-Item C:\\x; \" & calc";
        var action = new SaveAction("Script", SaveActionKind.Command, script, "\"{file}\" \"{sender}\"");

        var result = await new ProgramAction().RunAsync(action, Saved(hostile), CancellationToken.None);

        Assert.Equal("Exit code 0: received", result.Detail);
        var lines = File.ReadAllLines(report);
        Assert.Contains("count=2", lines);
        Assert.Contains($"a1={hostile}", lines);
        Assert.Contains("env=12500.00", lines);
        Assert.Contains("json=1234567890128", lines);
    }

    [Fact]
    public async Task A_program_that_fails_is_reported_with_its_exit_code_and_last_words()
    {
        var script = Path.Combine(_folder, "fail.ps1");
        File.WriteAllText(script, "[Console]::Error.WriteLine('no access'); exit 3");
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            new ProgramAction().RunAsync(new SaveAction("Fail", SaveActionKind.Command, script), Saved(), CancellationToken.None));
        Assert.Equal(ErrorCode.SaveActionFailed, ex.Code);
        Assert.Equal("exit code 3: no access", ex.Arguments[1]);
    }

    [Fact]
    public async Task An_upload_sends_the_file_the_fields_and_the_headers()
    {
        var handler = new Capture(HttpStatusCode.Created);
        var action = new SaveAction("Paperless", SaveActionKind.Http, "http://paperless.local/api/documents/post_document/",
            "title={kind} {sender}", "Authorization: Token abc", "document");

        var result = await new HttpAction(new Factory(handler)).RunAsync(action, Saved(), CancellationToken.None);

        Assert.Equal("HTTP 201 Created", result.Detail);
        Assert.Equal("Token abc", handler.Request!.Headers.GetValues("Authorization").Single());
        Assert.Contains("name=document; filename=\"2026-12-01 Faktura.pdf\"", handler.Body);
        Assert.Contains("%PDF-1.4 test", handler.Body);
        Assert.Contains("Faktura Example AS", handler.Body);
    }

    [Fact]
    public async Task A_webhook_gets_the_json_and_a_refusal_is_reported_with_the_servers_words()
    {
        var ok = new Capture(HttpStatusCode.OK);
        await new HttpAction(new Factory(ok)).RunAsync(new SaveAction("Hook", SaveActionKind.Http, "https://hooks.local/x?from={sender}"), Saved(), CancellationToken.None);
        Assert.Equal("application/json", ok.Request!.Content!.Headers.ContentType!.MediaType);
        Assert.Contains("\"kid\": \"1234567890128\"", ok.Body);
        Assert.Equal("from=Example%20AS", ok.Request.RequestUri!.Query.TrimStart('?'));

        var refused = new Capture(HttpStatusCode.Unauthorized, "{\"detail\":\"Invalid token.\"}");
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            new HttpAction(new Factory(refused)).RunAsync(new SaveAction("Hook", SaveActionKind.Http, "https://hooks.local/x"), Saved(), CancellationToken.None));
        Assert.Equal("HTTP 401 Unauthorized: {\"detail\":\"Invalid token.\"}", ex.Arguments[1]);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, ErrorCode.SaveActionUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests, ErrorCode.SaveActionUnavailable)]
    [InlineData(HttpStatusCode.BadGateway, ErrorCode.SaveActionUnavailable)]
    [InlineData(HttpStatusCode.Unauthorized, ErrorCode.SaveActionFailed)]
    [InlineData(HttpStatusCode.NotFound, ErrorCode.SaveActionFailed)]
    public async Task A_busy_server_may_pass_but_a_refusal_does_not(HttpStatusCode status, ErrorCode expected)
    {
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            new HttpAction(new Factory(new Capture(status))).RunAsync(new SaveAction("Hook", SaveActionKind.Http, "https://hooks.local/x"), Saved(), CancellationToken.None));
        Assert.Equal(expected, ex.Code);
    }

    [Fact]
    public async Task A_server_that_cannot_be_reached_may_pass()
    {
        // Nothing listens on port 9 of this computer: the connection is refused at once.
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            new HttpAction(new Factory(new HttpClientHandler())).RunAsync(new SaveAction("Hook", SaveActionKind.Http, "http://127.0.0.1:9/"), Saved(), CancellationToken.None));
        Assert.Equal(ErrorCode.SaveActionUnavailable, ex.Code);
    }

    [Fact]
    public async Task A_copy_goes_into_a_folder_named_from_the_document_and_never_replaces_a_file()
    {
        var action = new SaveAction("Copy", SaveActionKind.Copy, Path.Combine(_folder, "out", "{sender}"));
        await new CopyAction().RunAsync(action, Saved("Example/AS"), CancellationToken.None);
        await new CopyAction().RunAsync(action, Saved("Example/AS"), CancellationToken.None);

        var copies = Directory.GetFiles(Path.Combine(_folder, "out", "Example AS")).Select(Path.GetFileName).Order().ToList();
        Assert.Equal(["2026-12-01 Faktura (2).pdf", "2026-12-01 Faktura.pdf"], copies);
    }

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Answers every request with <paramref name="status"/> and keeps the request and its body.</summary>
    private sealed class Capture(HttpStatusCode status, string answer = "") : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            Body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(answer) };
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}

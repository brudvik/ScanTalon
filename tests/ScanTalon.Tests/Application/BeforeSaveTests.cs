using System.Text.Json;
using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Application.Documents.Insights;
using ScanTalon.Application.Documents.Queries;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using ScanTalon.Infrastructure.Ocr;
using Microsoft.Extensions.Logging.Abstractions;

namespace ScanTalon.Tests.Application;

/// <summary>
/// Steps before saving: the answer may change the details, the name and the folder, but never put a number
/// that fails its check digits on a payment; a step that fails leaves the plan as it was. Also the log,
/// sharing without secrets, and the id and text handed on.
/// </summary>
public class BeforeSaveTests
{
    private static readonly DocumentInsights Read = DocumentInsights.None with { Kind = "Faktura", Sender = "Exmaple AS", Amount = 100m };

    [Theory]
    [InlineData(@"Accounts\2026", @"D:\Save\Accounts\2026")]
    [InlineData("Accounts/2026", @"D:\Save\Accounts\2026")]
    [InlineData(@"D:\Elsewhere", @"D:\Elsewhere")]
    [InlineData(@"..\Outside", null)]
    [InlineData(@"Accounts\..\..\Outside", null)]
    [InlineData(@"\\attacker.example\share", null)]
    [InlineData("//attacker.example/share", null)]
    [InlineData(@"\\?\C:\Windows", null)]
    [InlineData(@"\Windows", null)]
    [InlineData("C:Windows", null)]
    [InlineData("", null)]
    public void A_folder_from_a_step_must_be_under_the_save_folder_or_a_full_path_on_a_drive(string given, string? expected)
    {
        Assert.Equal(expected, HookFolder.Resolve(given, @"D:\Save"));
    }

    [Fact]
    public void An_answer_changes_what_it_names_and_keeps_the_rest()
    {
        var answer = SaveHookAnswer.Parse("""
            Looking it up ...
            {"sender": "Example AS", "amount": "12500.00", "dueDate": "2026-12-15", "account": "1234.56.78903", "kid": null, "name": "2026/12 Example: invoice", "folder": "Accounts/2026"}
            """);
        var part = answer.ApplyTo(new SavePart([], "Scan", Read with { Kid = "1234567890128" }));

        Assert.Equal("Example AS", part.Insights!.Sender);
        Assert.Equal("Faktura", part.Insights.Kind);
        Assert.Equal(12500m, part.Insights.Amount);
        Assert.Equal(new DateOnly(2026, 12, 15), part.Insights.DueDate);
        Assert.Equal("1234.56.78903", part.Insights.Account);
        Assert.Null(part.Insights.Kid);
        Assert.DoesNotContain("/", part.Name);
        Assert.DoesNotContain(":", part.Name);
        Assert.Equal("Accounts/2026", part.Folder);
    }

    [Fact]
    public void A_number_that_fails_its_check_digits_is_left_out_and_an_empty_answer_changes_nothing()
    {
        var answer = SaveHookAnswer.Parse("""{"account": "1234.56.78900", "amount": 99.5, "date": "01.12.2026"}""");
        Assert.False(answer.Values.ContainsKey(InsightField.Account));
        Assert.False(answer.Values.ContainsKey(InsightField.Date));
        Assert.Equal("99.50", answer.Values[InsightField.Amount]);
        // "12 500,00" could be read as 12500 or 1250000: an amount in any other form is left out.
        Assert.False(SaveHookAnswer.Parse("""{"amount": "12 500,00"}""").Values.ContainsKey(InsightField.Amount));
        Assert.True(SaveHookAnswer.Parse("  ").IsEmpty);
        Assert.Throws<JsonException>(() => SaveHookAnswer.Parse("Error: no luck"));
    }

    [Fact]
    public async Task Steps_run_in_order_and_one_that_fails_leaves_the_plan_as_it_was()
    {
        var runner = new Answers { ["first"] = """{"sender": "Example AS"}""", ["second"] = """{"name": "{{sender}} invoice"}""" };
        var hooks = new[]
        {
            new SaveAction("first", SaveActionKind.Http, "https://x", BeforeSave: true),
            new SaveAction("after", SaveActionKind.Copy, @"D:\X"),
            new SaveAction("broken", SaveActionKind.Command, "x.exe", BeforeSave: true),
            new SaveAction("second", SaveActionKind.Command, "y.exe", When: "example", BeforeSave: true)
        };
        var log = new SaveActionLog(new MemoryLog(), TimeProvider.System);
        var handler = new BeforeSaveHandler(new DocumentSession(), new PageTextReader(new WindowsTextRecognizer(), NullLogger<PageTextReader>.Instance),
            runner, log, NullLogger<BeforeSaveHandler>.Instance);

        var prepared = await handler.Handle(new PrepareSaveCommand(hooks, new SavePlan([new SavePart([], "Scan", Read)]), null, "Document", SaveSource.Panel), CancellationToken.None);

        var part = prepared.Plan.Parts.Single();
        Assert.Equal("Example AS", part.Insights!.Sender);
        Assert.Equal("{{sender}} invoice", part.Name);
        Assert.Equal("broken", prepared.Failures.Single().Action.Name);
        Assert.Equal(["first", "broken", "second"], runner.Asked);
        Assert.Contains("\"stage\": \"before\"", runner.Questions[0]);
        Assert.Contains("\"name\": \"Scan\"", runner.Questions[0]);
        Assert.Equal(3, log.Entries.Count);
    }

    [Fact]
    public void Sharing_leaves_out_the_secret_and_the_header_values_but_keeps_their_names()
    {
        var shared = new SaveAction("P", SaveActionKind.Http, "https://x", Headers: "Authorization: Token abc\nAccept: application/json", Secret: "s3cret").WithoutSecrets();
        Assert.Equal("", shared.Secret);
        Assert.Equal($"Authorization: {Environment.NewLine}Accept: ", shared.Headers);

        var signedIn = new SaveAction("H", SaveActionKind.Http, "https://user:pa55@hooks.example/x?a=1").WithoutSecrets();
        Assert.Equal("https://hooks.example/x?a=1", signedIn.Target);
    }

    [Fact]
    public void The_log_keeps_the_newest_first_without_the_text_and_no_more_than_its_capacity()
    {
        var store = new MemoryLog();
        var log = new SaveActionLog(store, TimeProvider.System);
        var document = new SavedDocument(["a.pdf"], Read, null, 1, SaveSource.App, "long text");
        for (var i = 0; i < SaveActionLog.Capacity + 5; i++) log.Add($"A{i}", document, SaveActionLogKind.Run, true, "ok");

        Assert.Equal(SaveActionLog.Capacity, store.Saved.Count);
        Assert.Equal($"A{SaveActionLog.Capacity + 4}", log.Entries[0].ActionName);
        Assert.Equal("", log.Entries[0].Document.Text);
    }

    [Fact]
    public void The_id_is_the_files_hash_and_the_text_is_in_the_json_but_not_in_the_placeholders()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "abc");
            Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", SavedDocument.IdOf([file]));
            var document = new SavedDocument([file], Read, null, 1, SaveSource.Api, "Faktura nr 7", SavedDocument.IdOf([file]));
            var json = JsonDocument.Parse(document.Json()).RootElement;
            Assert.Equal("Faktura nr 7", json.GetProperty("text").GetString());
            Assert.Equal("api", json.GetProperty("source").GetString());
            Assert.DoesNotContain("Faktura nr 7", document.Values()["json"]);
            Assert.Equal(document.Id, document.Values()["id"]);
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>Answers each step by name; one with no answer fails.</summary>
    private sealed class Answers : Dictionary<string, string>, ISaveActionRunner
    {
        public List<string> Asked { get; } = [];

        public List<string> Questions { get; } = [];

        public Task<SaveActionResult> RunAsync(SaveAction action, SavedDocument saved, CancellationToken cancellationToken) => throw new InvalidOperationException();

        public Task<string> AskAsync(SaveAction action, string json, SavedDocument document, CancellationToken cancellationToken)
        {
            Asked.Add(action.Name);
            Questions.Add(json);
            return TryGetValue(action.Name, out var answer) ? Task.FromResult(answer) : throw new DomainException(ErrorCode.SaveActionFailed, action.Name, "exit code 1");
        }
    }

    private sealed class MemoryLog : ISaveActionLogStore
    {
        public List<SaveActionLogEntry> Saved { get; private set; } = [];

        public IReadOnlyList<SaveActionLogEntry> Load() => Saved;

        public void Save(IReadOnlyList<SaveActionLogEntry> entries) => Saved = entries.ToList();
    }
}

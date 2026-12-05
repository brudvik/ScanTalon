using System.Text.Json;
using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Insights;
using ScanTalon.Application.Documents.Naming;
using ScanTalon.Application.Documents.Queries;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Application.Documents.Actions;

/// <summary>The plan after the steps before saving, and those that did not answer.</summary>
/// <param name="Plan">The plan with the answers applied.</param>
/// <param name="Failures">Each step that failed or answered something that is not JSON, with what went wrong; the save goes on without it.</param>
public sealed record PreparedSave(SavePlan Plan, IReadOnlyList<SaveActionOutcome> Failures);

/// <summary>
/// Asks the steps before saving about each planned file, in their order, and applies their answers: other
/// details, a name, a folder. The next step gets the details as the previous one left them.
/// </summary>
/// <remarks>
/// The question is the same JSON as after saving, without files (none is written yet), with the
/// suggested <c>name</c>, the recognised <c>text</c> of the first pages and <c>"stage": "before"</c>. A step
/// that fails never stops the save: the file is saved as ScanTalon would have named it, and the user is told.
/// </remarks>
/// <param name="Hooks">The actions, with their secrets readable; those with <see cref="SaveAction.BeforeSave"/> that apply are asked.</param>
/// <param name="Plan">The plan made by <see cref="PlanSaveQuery"/>.</param>
/// <param name="OcrLanguage">The language the text was read in, for the text sent; null sends none.</param>
/// <param name="Profile">The scan profile's name.</param>
/// <param name="Source">Where the save was started.</param>
public sealed record PrepareSaveCommand(IReadOnlyList<SaveAction> Hooks, SavePlan Plan, string? OcrLanguage, string? Profile, SaveSource Source)
    : IRequest<PreparedSave>;

/// <summary>Asks one step before saving about a saved document, for the test button.</summary>
/// <param name="Hook">The step, with its secrets readable.</param>
/// <param name="Document">The document saved last.</param>
public sealed record AskSaveHookCommand(SaveAction Hook, SavedDocument Document) : IRequest<SaveHookAnswer>;

/// <summary>Handles <see cref="PrepareSaveCommand"/> and <see cref="AskSaveHookCommand"/>.</summary>
internal sealed class BeforeSaveHandler(IDocumentSession session, PageTextReader textReader, ISaveActionRunner runner, SaveActionLog log, ILogger<BeforeSaveHandler> logger)
    : IRequestHandler<PrepareSaveCommand, PreparedSave>, IRequestHandler<AskSaveHookCommand, SaveHookAnswer>
{
    /// <summary>Asks every applying step about every part.</summary>
    /// <param name="request">The steps and the plan.</param>
    /// <param name="cancellationToken">Stops waiting for a step.</param>
    /// <returns>The plan as the steps left it.</returns>
    public async Task<PreparedSave> Handle(PrepareSaveCommand request, CancellationToken cancellationToken)
    {
        var hooks = request.Hooks.Where(h => h.BeforeSave && h.CanRunBeforeSave).ToList();
        if (hooks.Count == 0) return new PreparedSave(request.Plan, []);

        var failures = new List<SaveActionOutcome>();
        var parts = new List<SavePart>(request.Plan.Parts.Count);
        foreach (var planned in request.Plan.Parts)
        {
            var part = planned;
            var text = await TextAsync(part, request.OcrLanguage, cancellationToken);
            foreach (var hook in hooks)
            {
                var insights = part.Insights ?? DocumentInsights.None;
                if (!hook.AppliesTo(insights.Kind, insights.Sender, request.Profile)) continue;
                var document = new SavedDocument([], insights, request.Profile, part.PageIds.Count, request.Source, text);
                try
                {
                    var answer = await AskAsync(hook, document, part.Name, cancellationToken);
                    part = answer.ApplyTo(part);
                    log.Add(hook.Name, document, SaveActionLogKind.BeforeSave, true, answer.Describe());
                }
                catch (Exception ex) when (ex is DomainException { Code: ErrorCode.SaveActionFailed or ErrorCode.SaveActionUnavailable } or JsonException)
                {
                    var detail = ex is DomainException domain ? domain.Arguments.ElementAtOrDefault(1)?.ToString() ?? "" : ex.Message;
                    logger.LogWarning("Before saving, {Action} failed: {Detail}", hook.Name, detail);
                    log.Add(hook.Name, document, SaveActionLogKind.BeforeSave, false, detail);
                    failures.Add(new SaveActionOutcome(hook, false, detail));
                }
            }
            parts.Add(part);
        }
        return new PreparedSave(new SavePlan(parts), failures);
    }

    /// <summary>Asks the step about the saved document, with its own name as the suggestion.</summary>
    /// <param name="request">The step and the document.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>What it answered.</returns>
    /// <exception cref="DomainException">The step failed.</exception>
    /// <exception cref="JsonException">It answered something that is not JSON.</exception>
    public Task<SaveHookAnswer> Handle(AskSaveHookCommand request, CancellationToken cancellationToken) =>
        AskAsync(request.Hook, request.Document, Path.GetFileNameWithoutExtension(request.Document.Files.FirstOrDefault() ?? ""), cancellationToken);

    private async Task<SaveHookAnswer> AskAsync(SaveAction hook, SavedDocument document, string name, CancellationToken cancellationToken)
    {
        var question = document.Json(new Dictionary<string, object?> { ["name"] = name, ["stage"] = "before" });
        return SaveHookAnswer.Parse(await runner.AskAsync(hook, question, document, cancellationToken));
    }

    /// <summary>The text of the part's first pages: those read for the name and the details, from the cache.</summary>
    private async Task<string> TextAsync(SavePart part, string? language, CancellationToken cancellationToken)
    {
        if (language is null) return "";
        List<ScannedPage> pages;
        lock (session.Lock)
            pages = session.Document.Pages.Where(p => part.PageIds.Contains(p.Id)).Take(DocumentInsightsHandler.PagesRead).ToList();
        var texts = new List<string>();
        foreach (var page in pages)
            if (await textReader.ReadAsync(page, language, cancellationToken) is { } text)
                texts.Add(string.Join(Environment.NewLine, DocumentFacts.Lines(text).Select(l => l.Text)));
        return string.Join(Environment.NewLine + Environment.NewLine, texts).Trim();
    }
}

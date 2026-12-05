using System.Globalization;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Insights;
using ScanTalon.Domain.Documents;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace ScanTalon.App.ViewModels;

// Paying an invoice from the document details: correcting a number that was read wrongly (and learning
// the sender's layout from it), and putting account, KID and sum on the clipboard in one go.
public sealed partial class MainViewModel
{
    /// <summary>The numbers the user corrected in this document; a null value removes what was read.</summary>
    private readonly Dictionary<InsightField, string?> _corrections = [];

    /// <summary>The first page of the document the corrections belong to; other pages mean another document.</summary>
    private Guid? _correctionsFor;

    /// <summary>What was read, with the user's corrections in place: what the details show and the PDF gets.</summary>
    public DocumentInsights ShownInsights => _corrections.Aggregate(Insights, (i, c) => InsightValues.With(i, c.Key, c.Value));

    /// <summary>There is something to pay: the account and at least the sum or the KID.</summary>
    public bool CanPay => ShownInsights is { Account: not null } i && (i.Amount is not null || i.Kid is not null);

    /// <summary>Drops the corrections when the document they were made in is gone (a new document, or its first page deleted).</summary>
    private void ForgetCorrectionsOfOtherDocument()
    {
        var first = Pages.FirstOrDefault()?.Id;
        if (_correctionsFor == first) return;
        _corrections.Clear();
        _correctionsFor = first;
        OnInsightsCorrected();
    }

    private void OnInsightsCorrected()
    {
        OnPropertyChanged(nameof(ShownInsights));
        OnPropertyChanged(nameof(InsightRows));
        OnPropertyChanged(nameof(InsightHeadline));
        OnPropertyChanged(nameof(HasInsights));
        OnPropertyChanged(nameof(CanPay));
    }

    /// <summary>
    /// Asks for the right value of a number, checks it (check digits for account, KID and organisation
    /// number) and shows it; then learns the label the sender writes next to it, for their next document.
    /// </summary>
    [RelayCommand]
    private async Task EditInsightAsync(InsightRow? row)
    {
        if (row is null) return;
        var text = await _dialogs.AskTextAsync(Strings.Insight_Edit_Title, Text.Format(Strings.Insight_Edit_Prompt, row.Label), row.Value, Strings.Insight_Edit_Button);
        if (text is null) return;
        if (!InsightValues.TryParse(row.Field, text, CultureInfo.CurrentCulture, out var value))
        {
            ShowWarning(() => Strings.Insight_Invalid_Title, () => Text.Format(Strings.Insight_Invalid, text.Trim(), row.Label));
            return;
        }

        _correctionsFor = Pages.FirstOrDefault()?.Id;
        _corrections[row.Field] = value;
        OnInsightsCorrected();

        FieldHint? hint = null;
        if (value is not null && HasOcr && SelectedOcrLanguage is { } language)
        {
            try
            {
                hint = await _mediator.Send(new LearnFieldHintCommand(language.Tag, row.Field, value));
            }
            catch (Exception ex)
            {
                // Learning is a bonus: the correction itself is made.
                _logger.LogWarning(ex, "Could not learn where the sender writes {Field}", row.Field);
            }
        }
        if (hint is not null)
        {
            FieldHint.Remember(_settings.FieldHints, hint);
            ShowSuccess(() => Strings.Insight_Corrected_Title, () => Text.Format(Strings.Insight_Learned, row.Label, hint.Sender));
        }
        else ShowSuccess(() => Strings.Insight_Corrected_Title, () => Text.Format(Strings.Insight_Corrected, row.Label));
    }

    /// <summary>
    /// Puts what the bank asks for on the clipboard. With Windows' clipboard history on, the account,
    /// the KID and the sum go in as three entries, the account last so that Ctrl+V pastes it first and
    /// Win+V offers the other two; without it, one text with all three.
    /// </summary>
    [RelayCommand]
    private async Task PayAsync()
    {
        var rows = InsightRows.Where(r => !r.IsMissing && r.Field is InsightField.Account or InsightField.Kid or InsightField.Amount).ToList();
        if (rows.Count == 0) return;
        try
        {
            if (ClipboardHistoryIsOn())
            {
                // Pasted in the bank's order (account, KID, sum), so put on the clipboard the other way round.
                foreach (var field in new[] { InsightField.Amount, InsightField.Kid, InsightField.Account })
                {
                    if (rows.FirstOrDefault(r => r.Field == field) is not { } row) continue;
                    Clipboard.SetText(row.CopyValue);
                    // Clipboard history keeps an entry only when the clipboard stayed unchanged for a moment.
                    await Task.Delay(700);
                }
                ShowInfo(() => Strings.Pay_Ready_Title, () => Strings.Pay_ReadyHistory);
            }
            else
            {
                Clipboard.SetText(string.Join(Environment.NewLine, rows.Select(r => $"{r.Label}: {r.CopyValue}")));
                ShowInfo(() => Strings.Pay_Ready_Title, () => Strings.Pay_ReadyText);
            }
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            _logger.LogWarning(ex, "The clipboard was busy");
        }
    }

    /// <summary>Whether Windows keeps a clipboard history (Settings → System → Clipboard), so several entries can be offered.</summary>
    private static bool ClipboardHistoryIsOn()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Clipboard");
        return key?.GetValue("EnableClipboardHistory") is int and 1;
    }

    /// <summary>
    /// The PDF details for one file of a save: the Save card's details, plus what was read from the file
    /// when "Write details into the PDF" is on. The user's corrections count when the file is the whole document.
    /// </summary>
    private Application.Abstractions.PdfDetails DetailsFor(Application.Abstractions.PdfDetails details, Application.Documents.Queries.SavePart part, bool wholeDocument)
    {
        if (!WriteDocumentFacts || part.Insights is not { } insights) return details;
        if (wholeDocument) insights = _corrections.Aggregate(insights, (i, c) => InsightValues.With(i, c.Key, c.Value));
        var subject = (insights.Kind, insights.Sender) switch
        {
            ({ } kind, { } sender) => Text.Format(Strings.Insight_KindFrom, kind, sender),
            ({ } kind, null) => kind,
            (null, { } sender) => sender,
            _ => null
        };
        return InsightMetadata.Apply(details, insights, subject);
    }
}

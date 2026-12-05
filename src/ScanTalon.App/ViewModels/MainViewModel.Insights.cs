using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Application.Documents.Insights;
using ScanTalon.Domain.Documents;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.ViewModels;

/// <summary>One line in the document details: what it is, the value shown, and the value copied.</summary>
/// <param name="Field">Which number it is, for correcting it.</param>
/// <param name="Label">"Amount", "KID", …</param>
/// <param name="Value">As shown: "12 500,00"; empty when it was not found.</param>
/// <param name="CopyValue">As pasted into the bank: "12500,00", digits without spaces for a KID.</param>
public sealed record InsightRow(InsightField Field, string Label, string Value, string CopyValue)
{
    /// <summary>The number was not found; the row is there so the user can fill it in.</summary>
    public bool IsMissing => Value.Length == 0;

    /// <summary>"Not found" for a missing value, else the value.</summary>
    public string Shown => IsMissing ? Strings.Insight_NotFound : Value;
}

// Reading the pages' text in the background while scanning, and the details read from it: what the
// document is, who sent it and the numbers needed to pay it, each with a copy button.
public sealed partial class MainViewModel
{
    /// <summary>Waits until the pages have been still for a moment before reading, so a scan's pages are not read twice.</summary>
    private DispatcherTimer? _readAheadTimer;

    /// <summary>Stops the background reading when the pages change again.</summary>
    private CancellationTokenSource? _readAheadCts;

    /// <summary>What was read from the document; <see cref="DocumentInsights.None"/> before its text is read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownInsights), nameof(InsightRows), nameof(InsightHeadline), nameof(HasInsights), nameof(CanPay))]
    public partial DocumentInsights Insights { get; set; } = DocumentInsights.None;

    /// <summary>True when there is anything to show in the details.</summary>
    public bool HasInsights => InsightHeadline.Length > 0 || InsightRows.Count > 0;

    /// <summary>"Faktura from Example AS", "Example AS" or "Faktura".</summary>
    public string InsightHeadline => (ShownInsights.Kind, ShownInsights.Sender) switch
    {
        ({ } kind, { } sender) => Text.Format(Strings.Insight_KindFrom, kind, sender),
        ({ } kind, null) => kind,
        (null, { } sender) => sender,
        _ => ""
    };

    /// <summary>The numbers found, in the order a bank payment asks for them.</summary>
    public IReadOnlyList<InsightRow> InsightRows
    {
        get
        {
            var i = ShownInsights;
            var culture = CultureInfo.CurrentCulture;
            // On an invoice, the four numbers a payment needs are always listed, so a missing one can be filled in.
            var invoice = i.HasPaymentDetails;
            var rows = new List<InsightRow>();
            void Add(InsightField which, string label, string? shown, string? copy, bool always = false)
            {
                if (shown is not null) rows.Add(new(which, label, shown, copy ?? shown));
                else if (always && invoice) rows.Add(new(which, label, "", ""));
            }
            Add(InsightField.Amount, Strings.Insight_Amount, i.Amount?.ToString("N2", culture), i.Amount?.ToString("0.00", culture), always: true);
            Add(InsightField.DueDate, Strings.Insight_DueDate, i.DueDate?.ToString("d", culture), null, always: true);
            Add(InsightField.Account, Strings.Insight_Account, i.Account, i.Account?.Replace(".", ""), always: true);
            Add(InsightField.Kid, Strings.Insight_Kid, i.Kid, null, always: true);
            Add(InsightField.InvoiceNumber, Strings.Insight_InvoiceNumber, i.InvoiceNumber, null);
            Add(InsightField.Date, Strings.Insight_Date, i.Date?.ToString("d", culture), null);
            Add(InsightField.OrganisationNumber, Strings.Insight_OrganisationNumber, i.OrganisationNumber, i.OrganisationNumber?.Replace(" ", ""));
            return rows;
        }
    }

    /// <summary>Puts a value from the details on the clipboard, ready to paste into the bank.</summary>
    [RelayCommand]
    private void CopyInsight(InsightRow? row)
    {
        if (row is null || row.IsMissing) return;
        try
        {
            Clipboard.SetText(row.CopyValue);
            ShowInfo(() => Strings.Msg_Copied_Title, () => Text.Format(Strings.Msg_Copied, row.Label, row.CopyValue));
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            // Another program holds the clipboard open; trying again a moment later works.
            _logger.LogWarning(ex, "The clipboard was busy");
        }
    }

    /// <summary>
    /// Starts reading the pages' text a moment after the last change. Called for every change to the
    /// pages, also in the middle of a scan, and when the text language changes.
    /// </summary>
    private void ScheduleReadAhead()
    {
        _readAheadCts?.Cancel();
        if (_readAheadTimer is null)
        {
            _readAheadTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _readAheadTimer.Tick += async (_, _) => await ReadAheadAsync();
        }
        _readAheadTimer.Stop();
        _readAheadTimer.Start();
    }

    /// <summary>Reads the pages not read yet, then shows what was found. Never shown as busy, never reports failures.</summary>
    private async Task ReadAheadAsync()
    {
        _readAheadTimer!.Stop();
        ForgetCorrectionsOfOtherDocument();
        if (Pages.Count == 0 || !HasOcr || SelectedOcrLanguage is not { } language)
        {
            Insights = DocumentInsights.None;
            return;
        }

        _readAheadCts?.Cancel();
        var cts = _readAheadCts = new CancellationTokenSource();
        try
        {
            // What is read already shows at once; the rest follows when the reading is done.
            var query = new DocumentInsightsQuery(language.Tag, OnlyIfRead: true, Hints: _settings.FieldHints.ToList());
            Insights = await _mediator.Send(query, cts.Token);
            if (await _mediator.Send(new ReadTextAheadCommand(language.Tag), cts.Token) > 0)
                Insights = await _mediator.Send(query, cts.Token);
        }
        catch (OperationCanceledException)
        {
            // The pages changed again; the next round reads them.
        }
        catch (Exception ex)
        {
            // Reading ahead is a convenience: a failure here shows up again, with a message, when the text is needed.
            _logger.LogWarning(ex, "Reading the text in the background failed");
        }
        finally
        {
            if (ReferenceEquals(_readAheadCts, cts)) _readAheadCts = null;
            cts.Dispose();
        }
    }
}

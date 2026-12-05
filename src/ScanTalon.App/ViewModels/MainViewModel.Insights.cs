using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Application.Documents.Insights;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.ViewModels;

/// <summary>One line in the document details: what it is, the value shown, and the value copied.</summary>
/// <param name="Label">"Amount", "KID", …</param>
/// <param name="Value">As shown: "12 500,00".</param>
/// <param name="CopyValue">As pasted into the bank: "12500,00", digits without spaces for a KID.</param>
public sealed record InsightRow(string Label, string Value, string CopyValue);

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
    [NotifyPropertyChangedFor(nameof(InsightRows), nameof(InsightHeadline), nameof(HasInsights))]
    public partial DocumentInsights Insights { get; set; } = DocumentInsights.None;

    /// <summary>True when there is anything to show in the details.</summary>
    public bool HasInsights => InsightHeadline.Length > 0 || InsightRows.Count > 0;

    /// <summary>"Faktura from Example AS", "Example AS" or "Faktura".</summary>
    public string InsightHeadline => (Insights.Kind, Insights.Sender) switch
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
            var i = Insights;
            var culture = CultureInfo.CurrentCulture;
            var rows = new List<InsightRow>();
            if (i.Amount is { } amount)
                rows.Add(new(Strings.Insight_Amount, amount.ToString("N2", culture), amount.ToString("0.00", culture)));
            if (i.DueDate is { } due) rows.Add(new(Strings.Insight_DueDate, due.ToString("d", culture), due.ToString("d", culture)));
            if (i.Account is { } account) rows.Add(new(Strings.Insight_Account, account, account.Replace(".", "")));
            if (i.Kid is { } kid) rows.Add(new(Strings.Insight_Kid, kid, kid));
            if (i.InvoiceNumber is { } number) rows.Add(new(Strings.Insight_InvoiceNumber, number, number));
            if (i.Date is { } date) rows.Add(new(Strings.Insight_Date, date.ToString("d", culture), date.ToString("d", culture)));
            if (i.OrganisationNumber is { } org) rows.Add(new(Strings.Insight_OrganisationNumber, org, org.Replace(" ", "")));
            return rows;
        }
    }

    /// <summary>Puts a value from the details on the clipboard, ready to paste into the bank.</summary>
    [RelayCommand]
    private void CopyInsight(InsightRow? row)
    {
        if (row is null) return;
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
            Insights = await _mediator.Send(new DocumentInsightsQuery(language.Tag, OnlyIfRead: true), cts.Token);
            if (await _mediator.Send(new ReadTextAheadCommand(language.Tag), cts.Token) > 0)
                Insights = await _mediator.Send(new DocumentInsightsQuery(language.Tag, OnlyIfRead: true), cts.Token);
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

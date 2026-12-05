using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Search;

namespace ScanTalon.App.ViewModels;

// Searching the document's text (Ctrl+F): the bar over the page, the hits drawn on the pages and
// stepping from hit to hit.
public sealed partial class MainViewModel
{
    /// <summary>The hits of the last search, in document order; empty before a search or after a change to the pages.</summary>
    private IReadOnlyList<SearchHit> _hits = [];

    /// <summary>The text the hits were found for, so Enter on the same text steps on instead of searching again.</summary>
    private string? _hitsFor;

    /// <summary>The hit shown; -1 when none.</summary>
    private int _hitIndex = -1;

    /// <summary>True while the search bar is open over the page.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    public partial bool IsSearchOpen { get; set; }

    /// <summary>What to look for.</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    /// <summary>"3 of 12", "No hits", or empty before searching.</summary>
    [ObservableProperty]
    public partial string SearchStatus { get; set; } = "";

    /// <summary>Opens the search bar (Ctrl+F); the view puts the cursor in it.</summary>
    [RelayCommand(CanExecute = nameof(CanSearchText))]
    private void OpenSearch()
    {
        IsSearchOpen = true;
        SearchFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Asks the view to put the cursor in the search box, also when it is open already.</summary>
    public event EventHandler? SearchFocusRequested;

    /// <summary>Text recognition is what makes pages searchable.</summary>
    private bool CanSearchText() => HasPages && HasOcr && SelectedOcrLanguage is not null;

    /// <summary>Searches (Enter), or goes to the next hit when the text has not changed (Enter, F3).</summary>
    [RelayCommand]
    private Task FindNextAsync() => FindAsync(+1);

    /// <summary>Goes to the previous hit (Shift+Enter, Shift+F3).</summary>
    [RelayCommand]
    private Task FindPreviousAsync() => FindAsync(-1);

    /// <summary>Closes the search bar and takes the marks off the pages.</summary>
    [RelayCommand]
    private void CloseSearch()
    {
        IsSearchOpen = false;
        ClearSearchHits();
        SearchStatus = "";
    }

    private async Task FindAsync(int step)
    {
        var text = SearchText.Trim();
        if (text.Length == 0 || !CanSearchText() || IsBusy) return;
        if (text != _hitsFor)
        {
            await RunAsync(() => Strings.Busy_Searching, async ct =>
            {
                var hits = await _mediator.Send(new SearchDocumentQuery(text, SelectedOcrLanguage!.Tag), ct);
                ShowHits(hits, text);
            }, blocking: false);
            return;
        }
        if (_hits.Count == 0) return;
        GoToHit((_hitIndex + step + _hits.Count) % _hits.Count);
    }

    /// <summary>Marks every hit on its page and goes to the first one on or after the page shown.</summary>
    private void ShowHits(IReadOnlyList<SearchHit> hits, string text)
    {
        ClearSearchHits();
        _hits = hits;
        _hitsFor = text;
        foreach (var page in Pages)
            page.Highlights = hits.Where(h => h.PageId == page.Id).SelectMany(h => h.Boxes).Select(ToRect).ToList();
        if (hits.Count == 0)
        {
            SearchStatus = Strings.Search_NoHits;
            return;
        }
        var from = SelectedPage is null ? 0 : Pages.IndexOf(SelectedPage);
        var first = hits.Select((h, i) => (Index: i, Page: Pages.ToList().FindIndex(p => p.Id == h.PageId))).FirstOrDefault(h => h.Page >= from);
        GoToHit(first.Page >= from ? first.Index : 0);
    }

    /// <summary>Shows the page of hit <paramref name="index"/> with that hit drawn strongly.</summary>
    private void GoToHit(int index)
    {
        foreach (var page in Pages) page.CurrentHighlight = [];
        _hitIndex = index;
        var hit = _hits[index];
        if (Pages.FirstOrDefault(p => p.Id == hit.PageId) is not { } target) return;
        target.CurrentHighlight = hit.Boxes.Select(ToRect).ToList();
        SelectedPage = target;
        ShowPreview = false;
        SearchStatus = Text.Format(Strings.Search_HitOf, index + 1, _hits.Count);
    }

    /// <summary>
    /// Takes the marks off the pages. Called when the pages change: a turned, cropped or moved page would
    /// leave marks in the wrong place. The text stays, so Enter searches again.
    /// </summary>
    private void ClearSearchHits()
    {
        if (_hitsFor is null && _hits.Count == 0) return;
        foreach (var page in Pages)
        {
            page.Highlights = [];
            page.CurrentHighlight = [];
        }
        _hits = [];
        _hitsFor = null;
        _hitIndex = -1;
        if (IsSearchOpen) SearchStatus = "";
    }

    private static Rect ToRect(TextBox box) => new(box.Left, box.Top, box.Width, box.Height);
}

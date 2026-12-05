using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Search;

namespace ScanTalon.Tests.Application;

/// <summary>
/// Searching the recognized text: case and punctuation do not matter, a word is found inside compounds,
/// phrases must follow each other, and the hit's boxes are fractions of the page.
/// </summary>
public class SearchTests
{
    /// <summary>A 1000 × 2000 page with the words in one line, each 100 px wide.</summary>
    private static RecognizedText Page(params string[] words) =>
        new(1000, 2000, words.Select((w, i) => new RecognizedWord(w, i * 100, 200, 90, 40)).ToList());

    [Fact]
    public void A_word_is_found_whatever_its_case_and_punctuation()
    {
        var hits = TextSearch.Find(Page("Faktura:", "nr.", "1234"), "FAKTURA");
        var box = Assert.Single(Assert.Single(hits));
        Assert.Equal(new TextBox(0, 0.1, 0.09, 0.02), box);
    }

    [Fact]
    public void A_word_is_found_inside_a_compound() =>
        Assert.Single(TextSearch.Find(Page("Sparebanken", "Vest"), "bank"));

    [Fact]
    public void A_phrase_must_follow_in_order_and_gives_a_box_per_word()
    {
        var page = Page("Til", "betaling:", "kr", "1200", "betaling", "til");
        var hit = Assert.Single(TextSearch.Find(page, "til betaling"));
        Assert.Equal(2, hit.Count);
        Assert.Equal(0, hit[0].Left);
    }

    [Fact]
    public void The_middle_words_of_a_phrase_must_be_whole()
    {
        var page = Page("forfall", "dato", "15.12.");
        Assert.Single(TextSearch.Find(page, "forfall dato 15"));
        Assert.Empty(TextSearch.Find(Page("forfall", "datoen", "15.12."), "forfall dato 15"));
    }

    [Fact]
    public void Punctuation_on_its_own_is_stepped_over_and_an_empty_query_finds_nothing()
    {
        Assert.Single(TextSearch.Find(Page("Oslo", "-", "Bergen"), "oslo bergen"));
        Assert.Empty(TextSearch.Find(Page("Oslo"), "  "));
        Assert.Empty(TextSearch.Find(Page("Oslo"), "-"));
    }
}

using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Text;

namespace ScanTalon.Tests.Application;

/// <summary>Recognised lines back into paragraphs and headings, for the Word document.</summary>
public class TextParagraphsTests
{
    /// <summary>One line of words at <paramref name="top"/>, each word as tall as <paramref name="height"/>.</summary>
    private static IEnumerable<RecognizedWord> Line(double top, double height, string text) =>
        text.Split(' ').Select((w, i) => new RecognizedWord(w, 100 + i * 80, top, 70, height));

    [Fact]
    public void Lines_close_together_make_one_paragraph_and_a_wide_gap_starts_the_next()
    {
        var text = new RecognizedText(1000, 1400, [
            .. Line(100, 20, "First line of the"),
            .. Line(128, 20, "first paragraph."),
            .. Line(190, 20, "Second paragraph here."),
        ]);

        var paragraphs = TextParagraphs.Of(text);

        Assert.Equal(["First line of the first paragraph.", "Second paragraph here."], paragraphs.Select(p => p.Text));
        Assert.All(paragraphs, p => Assert.False(p.IsHeading));
    }

    [Fact]
    public void Clearly_larger_letters_make_a_heading_of_their_own()
    {
        var text = new RecognizedText(1000, 1400, [
            .. Line(60, 40, "Annual report"),
            .. Line(110, 20, "The year began well."),
            .. Line(138, 20, "It ended better."),
        ]);

        var paragraphs = TextParagraphs.Of(text);

        Assert.Equal(2, paragraphs.Count);
        Assert.True(paragraphs[0].IsHeading);
        Assert.Equal("Annual report", paragraphs[0].Text);
        Assert.Equal("The year began well. It ended better.", paragraphs[1].Text);
    }

    [Theory]
    [InlineData("a docu-", "ment here", "a document here")]
    [InlineData("from Oslo-", "Bergen", "from Oslo- Bergen")]
    [InlineData("pages 10-", "12", "pages 10- 12")]
    [InlineData("one", "two", "one two")]
    public void A_word_split_at_the_line_end_is_joined_only_before_a_small_letter(string first, string second, string joined) =>
        Assert.Equal(joined, TextParagraphs.Join([first, second]));

    [Fact]
    public void A_page_without_text_has_no_paragraphs() =>
        Assert.Empty(TextParagraphs.Of(new RecognizedText(100, 100, [])));
}

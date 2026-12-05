using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Naming;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Tests.Application;

/// <summary>
/// Suggested file names: the pattern with its placeholders, and the title and date guessed from the
/// text of a scanned letter or invoice.
/// </summary>
public class NamingTests
{
    private static readonly DateTime Now = new(2026, 12, 5, 14, 30, 0);

    [Theory]
    [InlineData("{docdate} {title}", "2026-11-20 Faktura Acme AS")]
    [InlineData("{date} {time}", "2026-12-05 1430")]
    [InlineData("Scan {n} {profile}", "Scan 3 Kvitteringer")]
    [InlineData("{TITLE}", "Faktura Acme AS")]
    [InlineData("{unknown} x", "{unknown} x")]
    public void Placeholders_are_filled_in(string pattern, string expected)
    {
        var values = new FileNameValues(Now, new DateOnly(2026, 11, 20), "Faktura Acme AS", 3, "Kvitteringer");
        Assert.Equal(expected, FileNameTemplate.Build(pattern, values, "Skann"));
    }

    [Fact]
    public void Without_a_title_or_date_the_fallbacks_are_used()
    {
        Assert.Equal("2026-12-05 Skann", FileNameTemplate.Build("{docdate} {title}", new FileNameValues(Now), "Skann"));
        Assert.Equal("Skann", FileNameTemplate.Build("{profile}", new FileNameValues(Now), "Skann"));
        Assert.Equal("2026-12-05 Skann", FileNameTemplate.Build("", new FileNameValues(Now), "Skann"));
    }

    [Theory]
    [InlineData("Faktura: 12/2026", "Faktura 12 2026")]
    [InlineData("  a\tb  ", "a b")]
    [InlineData("name...", "name")]
    [InlineData("CON", "_CON")]
    public void Names_are_made_valid_for_windows(string raw, string expected) =>
        Assert.Equal(expected, FileNameTemplate.Clean(raw));

    [Fact]
    public void Long_names_are_shortened() =>
        Assert.Equal(FileNameTemplate.MaxLength, FileNameTemplate.Clean(new string('x', 300)).Length);

    [Theory]
    [InlineData("{title}", true)]
    [InlineData("{docdate}", true)]
    [InlineData("{date} {n}", false)]
    public void The_pattern_says_whether_the_text_must_be_read(string pattern, bool needs) =>
        Assert.Equal(needs, FileNameTemplate.NeedsText(pattern));

    /// <summary>A page with words at the given positions; each tuple is (text, x, y, height).</summary>
    private static RecognizedText Page(params (string Text, double X, double Y, double Height)[] words) =>
        new(1240, 1754, words.Select(w => new RecognizedWord(w.Text, w.X, w.Y, w.Text.Length * w.Height * 0.5, w.Height)).ToList());

    [Fact]
    public void An_invoice_is_named_by_its_kind_and_its_sender()
    {
        var page = Page(
            ("Acme", 100, 80, 60), ("AS", 300, 82, 58),              // the logo text, large
            ("Storgata", 100, 160, 20), ("1", 260, 160, 20),          // the address, small
            ("FAKTURA", 800, 300, 36),
            ("Fakturadato:", 800, 360, 20), ("20.11.2026", 1000, 360, 20),
            ("Forfall:", 800, 390, 20), ("04.12.2026", 1000, 390, 20),
            ("Beløp", 100, 900, 20), ("1", 200, 900, 20));

        Assert.Equal("Faktura Acme AS", DocumentFacts.GuessTitle(page));
        Assert.Equal(new DateOnly(2026, 11, 20), DocumentFacts.FindDate(page, new DateOnly(2026, 12, 5)));
    }

    [Fact]
    public void A_letter_without_a_document_word_is_named_by_its_sender()
    {
        var page = Page(("Horten", 100, 80, 50), ("kommune", 330, 80, 50), ("Hei", 100, 600, 20), ("Ola", 180, 600, 20));

        Assert.Equal("Horten kommune", DocumentFacts.GuessTitle(page));
        Assert.Null(DocumentFacts.FindDate(page, new DateOnly(2026, 12, 5)));
    }

    [Fact]
    public void A_sender_on_the_same_row_as_the_document_word_is_found()
    {
        var page = Page(
            ("Eksempel", 100, 80, 40), ("Kontor", 280, 80, 40), ("AS", 420, 80, 40),
            ("Faktura", 900, 82, 40),
            ("Storgata", 100, 150, 20), ("1", 260, 150, 20));

        Assert.Equal("Faktura Eksempel Kontor AS", DocumentFacts.GuessTitle(page));
    }

    [Fact]
    public void Of_two_lines_in_the_same_size_the_top_one_is_the_sender()
    {
        var page = Page(
            ("Eksempel", 100, 80, 30), ("Kontor", 235, 80, 30), ("AS", 340, 80, 30),
            ("Beskrivelse", 100, 500, 31), ("Antall", 600, 500, 31), ("Pris", 900, 500, 31));

        Assert.Equal("Eksempel Kontor AS", DocumentFacts.GuessTitle(page));
    }

    [Theory]
    [InlineData("Purring på faktura 1234", "Purring")]
    [InlineData("Kreditnota til faktura", "Kreditnota")]
    [InlineData("Credit note", "Credit note")]
    public void The_document_type_named_first_wins(string line, string kind) =>
        Assert.Equal(kind, DocumentFacts.GuessTitle(Page((line, 100, 300, 30))));

    [Theory]
    [InlineData("Oslo, 5. desember 2026", 2026, 12, 5)]
    [InlineData("Date: December 5, 2026", 2026, 12, 5)]
    [InlineData("2026-12-05", 2026, 12, 5)]
    [InlineData("05/12/26", 2026, 12, 5)]
    [InlineData("1.mars 2025 er ikke en dato her, men 1. mars 2025 er", 2025, 3, 1)]
    public void Dates_are_found_in_the_usual_spellings(string line, int year, int month, int day) =>
        Assert.Equal(new DateOnly(year, month, day), DocumentFacts.FindDates(line)[0]);

    [Theory]
    [InlineData("Kundenummer 31.31.2026")]
    [InlineData("Telefon 22 33 44 55")]
    [InlineData("Ordre 12345-67-89")]
    public void Things_that_only_look_like_dates_are_ignored(string line) => Assert.Empty(DocumentFacts.FindDates(line));

    [Fact]
    public void Dates_far_from_today_are_not_the_document_date()
    {
        var page = Page(("Kunde", 100, 100, 20), ("siden", 200, 100, 20), ("01.01.1901", 300, 100, 20), ("Brev", 100, 200, 20), ("03.12.2026", 300, 200, 20));

        Assert.Equal(new DateOnly(2026, 12, 3), DocumentFacts.FindDate(page, new DateOnly(2026, 12, 5)));
    }
}

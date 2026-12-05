using ScanTalon.Infrastructure.Ocr;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Finding which way up a page is, with Windows' own text recognition: the test page shown upside
/// down or on its side is turned back, and pages without text are left alone.
/// </summary>
public class UprightTests
{
    private readonly WindowsTextRecognizer _recognizer = new();

    private string Language => (_recognizer.Languages.FirstOrDefault(l => l.Tag.StartsWith("nb")) ?? _recognizer.DefaultLanguage)?.Tag
                               ?? throw new InvalidOperationException("No OCR language is installed in Windows.");

    [Theory]
    [InlineData(0, 0)]
    [InlineData(180, 180)]
    [InlineData(90, 270)]
    [InlineData(270, 90)]
    public async Task A_page_shown_turned_is_turned_back(int shownAt, int expectedTurn)
    {
        var turn = await _recognizer.FindUprightTurnAsync(ImagingTests.Page("text.jpg"), shownAt, Language, CancellationToken.None);
        Assert.Equal(expectedTurn, turn);
    }

    [Fact]
    public async Task A_page_without_text_is_left_alone()
    {
        Assert.Equal(0, await _recognizer.FindUprightTurnAsync(ImagingTests.Page("blank-glass.jpg"), 0, Language, CancellationToken.None));
    }
}

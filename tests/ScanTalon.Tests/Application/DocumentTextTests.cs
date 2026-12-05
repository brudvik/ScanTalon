using Microsoft.Extensions.Logging.Abstractions;
using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents;
using ScanTalon.Application.Documents.Queries;
using ScanTalon.Domain.Documents;
using ScanTalon.Infrastructure.Ocr;
using ScanTalon.Tests.Infrastructure;

namespace ScanTalon.Tests.Application;

/// <summary>The document's text for the clipboard: read with Windows OCR, line by line, pages apart.</summary>
public class DocumentTextTests
{
    [Fact]
    public async Task The_text_of_the_pages_comes_out_line_by_line_with_an_empty_line_between_pages()
    {
        var recognizer = new WindowsTextRecognizer();
        var language = (recognizer.Languages.FirstOrDefault(l => l.Tag.StartsWith("nb")) ?? recognizer.DefaultLanguage)!.Tag;
        var session = new DocumentSession();
        session.Document.Add(new ScannedPage(Guid.NewGuid(), ImagingTests.Page("text.jpg"), 300));
        session.Document.Add(new ScannedPage(Guid.NewGuid(), ImagingTests.Page("text.jpg"), 300));
        var handler = new GetDocumentTextHandler(session, new PageTextReader(recognizer, NullLogger<PageTextReader>.Instance), new NoPublisher());

        var text = await handler.Handle(new GetDocumentTextQuery(language), CancellationToken.None);

        var pages = text.Split(Environment.NewLine + Environment.NewLine);
        Assert.Equal(2, pages.Length);
        Assert.True(pages[0].Split(Environment.NewLine).Length > 3, text);
        Assert.Equal(pages[0], pages[1]);
    }

    /// <summary>A publisher that drops every notification.</summary>
    private sealed class NoPublisher : MediatR.IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : MediatR.INotification => Task.CompletedTask;
    }
}

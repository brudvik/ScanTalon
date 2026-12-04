using ScanTalon.Application.Abstractions;
using MediatR;

namespace ScanTalon.Application.Documents.Queries;

/// <summary>The languages text can be recognized in on this computer (Windows OCR language packs).</summary>
public sealed record GetOcrLanguagesQuery : IRequest<OcrLanguages>;

/// <summary>The installed OCR languages and the one to preselect.</summary>
/// <param name="Languages">Every installed language; empty when none is, and searchable export is then unavailable.</param>
/// <param name="Default">The language to preselect (see <see cref="ITextRecognizer.DefaultLanguage"/>); null when none is installed.</param>
public sealed record OcrLanguages(IReadOnlyList<OcrLanguage> Languages, OcrLanguage? Default);

/// <summary>Handles <see cref="GetOcrLanguagesQuery"/> by asking the text recognizer.</summary>
internal sealed class GetOcrLanguagesHandler(ITextRecognizer recognizer) : IRequestHandler<GetOcrLanguagesQuery, OcrLanguages>
{
    /// <summary>Returns the recognizer's languages and default.</summary>
    /// <param name="request">The query (no data).</param>
    /// <param name="cancellationToken">Not used; the list is read from the system without waiting.</param>
    /// <returns>The languages.</returns>
    public Task<OcrLanguages> Handle(GetOcrLanguagesQuery request, CancellationToken cancellationToken) =>
        Task.FromResult(new OcrLanguages(recognizer.Languages, recognizer.DefaultLanguage));
}

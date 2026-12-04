using ScanTalon.Application.Abstractions;
using MediatR;

namespace ScanTalon.Application.Documents.Queries;

/// <summary>The languages text can be recognized in on this computer (Windows OCR language packs).</summary>
public sealed record GetOcrLanguagesQuery : IRequest<OcrLanguages>;

public sealed record OcrLanguages(IReadOnlyList<OcrLanguage> Languages, OcrLanguage? Default);

internal sealed class GetOcrLanguagesHandler(ITextRecognizer recognizer) : IRequestHandler<GetOcrLanguagesQuery, OcrLanguages>
{
    public Task<OcrLanguages> Handle(GetOcrLanguagesQuery request, CancellationToken cancellationToken) =>
        Task.FromResult(new OcrLanguages(recognizer.Languages, recognizer.DefaultLanguage));
}

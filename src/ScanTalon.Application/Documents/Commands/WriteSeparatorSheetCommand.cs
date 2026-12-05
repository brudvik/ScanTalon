using ScanTalon.Application.Abstractions;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Writes a printable separator sheet, which splits a stack into documents when saved.</summary>
/// <param name="Path">The PDF to write.</param>
/// <param name="Title">The heading on the sheet, in the user's language.</param>
/// <param name="Instructions">How to use it, in the user's language.</param>
public sealed record WriteSeparatorSheetCommand(string Path, string Title, string Instructions) : IRequest;

/// <summary>Handles <see cref="WriteSeparatorSheetCommand"/> through <see cref="ISeparatorSheets"/>.</summary>
internal sealed class WriteSeparatorSheetHandler(ISeparatorSheets sheets) : IRequestHandler<WriteSeparatorSheetCommand>
{
    /// <summary>Writes the sheet.</summary>
    /// <param name="request">Where, and the texts.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    public Task Handle(WriteSeparatorSheetCommand request, CancellationToken cancellationToken) =>
        sheets.WriteAsync(request.Path, request.Title, request.Instructions, cancellationToken);
}

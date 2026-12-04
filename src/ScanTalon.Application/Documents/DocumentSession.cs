using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Application.Documents;

/// <summary>The single in-memory document of the application; registered as a singleton.</summary>
/// <remarks>The document lives only as long as the app; nothing is saved until the user exports a PDF.</remarks>
internal sealed class DocumentSession : IDocumentSession
{
    /// <inheritdoc />
    public ScanDocument Document { get; } = new();

    /// <inheritdoc />
    /// <remarks>A private object rather than the document itself, so no other code can take the lock by accident.</remarks>
    public object Lock { get; } = new();
}

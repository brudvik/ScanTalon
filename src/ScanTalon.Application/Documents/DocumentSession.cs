using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Application.Documents;

internal sealed class DocumentSession : IDocumentSession
{
    public ScanDocument Document { get; } = new();

    public object Lock { get; } = new();
}

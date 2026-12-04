using System.Runtime.CompilerServices;

// The handlers are internal (they are reached only through MediatR); the tests call them directly.
[assembly: InternalsVisibleTo("ScanTalon.Tests")]

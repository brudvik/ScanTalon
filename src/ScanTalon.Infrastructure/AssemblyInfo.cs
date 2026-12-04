using System.Runtime.CompilerServices;

// The infrastructure types are internal (only DependencyInjection and ScannerAddress are public),
// but the tests exercise them directly: the eSCL client against a fake HTTP handler, the image
// detectors on synthetic pages, and the PDF exporter on real files.
[assembly: InternalsVisibleTo("ScanTalon.Tests")]

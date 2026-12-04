# ScanTalon

A Windows scanning app for network scanners over eSCL: C# / .NET 10, WPF + WPF-UI, CQRS with MediatR.
The user writes Norwegian; answer in Norwegian. Everything in the repository is English: code, comments, CHANGELOG, README and commit messages. Only the Norwegian UI texts in Strings.nb.resx are Norwegian.

Follow the rules in @CONTRIBUTING.md. In short:

- **No code file over 300 lines.** Split by responsibility before adding to a large file.
- **Document everything in English** with XML doc comments, explaining why, not only what.
- **No user text in code.** Add it to both `Strings.resx` and `Strings.nb.resx`; lower layers throw `DomainException(ErrorCode)`.
- **Update `CHANGELOG.md`** under `[Unreleased]`.

Run `dotnet build ScanTalon.slnx` and `dotnet test`. The repository rule tests fail when a rule is broken.

# Rules for the code

These rules apply to everyone who changes the code, people and AI assistants alike.
Most of them are checked by tests in `tests/ScanTalon.Tests/Repository`, so `dotnet test` fails when one is broken.

## 1. No file over 300 lines

Code, markup, scripts and build files (`.cs`, `.xaml`, `.ps1`, `.csproj`, `.props`, `.slnx`)
are at most **300 lines**. When a file grows past that, split it by responsibility:

- a view model into partial classes per feature (`MainViewModel.Scanning.cs`, …) or into its own child view models,
- a XAML view into user controls (`Views/ControlPanel.xaml`, …) with shared styles in `Themes/`,
- a class with several jobs into one class per job.

Resource files (`.resx`), test fixtures and Markdown are not limited.
*Checked by* `No_code_file_is_longer_than_the_limit`.

## 2. Code is documented, in English

- Every type, and every member that is not private, has an XML doc comment (`/// <summary>`).
  Overrides inherit the documentation of the base member.
- Explain *why*, not just *what*: protocol quirks, hardware behaviour, thresholds and trade-offs
  belong in `<remarks>` or in comments next to the code.
- Private members get comments too when their purpose or behaviour is not obvious.
- Comments, log messages and exception messages for developers are in English.
  So are the README, the CHANGELOG and commit messages: the only Norwegian in the repository is the
  Norwegian UI text in `Strings.nb.resx`.

*Checked by* `Every_type_and_non_private_member_in_src_is_documented`.

## 3. The app speaks Norwegian and English

- User-facing text lives only in `src/ScanTalon.App/Resources/Strings.resx` (English, the fallback)
  and `Strings.nb.resx` (Norwegian Bokmål). Both files have the same keys and the same placeholders.
- XAML uses `{loc:Tr Key}`, C# uses the generated `Strings.Key` (with `string.Format` for placeholders).
- The domain, application and infrastructure layers never produce user text: they throw a
  `DomainException` with an `ErrorCode`, and the app shows the text for `Error_<Code>`.
- The language follows Windows (Norwegian for nb/nn/no, otherwise English) unless the user picks one.
  The theme follows Windows unless the user picks light or dark.

*Checked by* `Src_contains_no_Norwegian_text_outside_the_resource_files` and the tests in `LocalizationTests`.

## 4. Changes are recorded

Every change visible to users goes into `CHANGELOG.md` under `[Unreleased]`
([Keep a Changelog](https://keepachangelog.com/en/1.1.0/)).
The changelog, README and commit messages are written in English, like the code.

## 5. Licences

ScanTalon is under the MIT License (see `LICENSE`); contributions are accepted under the same licence.
MediatR stays on 12.x (Apache 2.0) and PDFsharp on 6.2.x (MIT); later versions have commercial or AGPL licences.
New dependencies must have a permissive licence (MIT, Apache 2.0, BSD).

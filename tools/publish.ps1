<#
.SYNOPSIS
    Builds ScanTalon as one self-contained ScanTalon.exe for 64-bit Windows, zips it, and can publish it
    as a release on GitHub.

.DESCRIPTION
    The program is published self-contained (the .NET runtime is inside the file, so nothing needs to be
    installed first) and as a single file: the Norwegian satellite assembly and the native libraries are
    bundled too, and unpacked to a temporary folder the first time the program starts.

    The exe is written to artifacts\ScanTalon-<version>-<runtime>\, together with LICENSE.txt and
    THIRD-PARTY-NOTICES.txt (the licences of ScanTalon and of the components inside the exe ask for
    their notices to go with every copy). The zip of that folder is written to
    releases\ScanTalon-<version>-<runtime>.zip.

    The version lives in Directory.Build.props, and the app shows it in its title bar and About dialog.
    A release in one go:

        tools\publish.ps1 -Version 0.4.0 -Release

    sets the version, turns [Unreleased] in CHANGELOG.md into the 0.4.0 section, commits "Release 0.4.0",
    runs the tests, builds and zips, tags v0.4.0, pushes the commit and the tag, and creates the GitHub
    release with the zip and the changelog section as its notes. Without -Release it stops after the zip,
    so the result can be tried first; running again with only -Release then publishes that commit.

.PARAMETER Version
    A new version such as 0.4.0 (or 0.4.0-beta.1, published as a pre-release). Sets it in
    Directory.Build.props, moves the changelog notes under it and commits both.

.PARAMETER Release
    Tags the commit, pushes it and creates the GitHub release. Needs a clean working tree, the GitHub CLI
    (gh) signed in, and changelog notes for the version.

.PARAMETER SkipTests
    Leaves out the test run before a release. Meant for trying the script, not for real releases.

.PARAMETER Configuration
    Release (default) or Debug.

.PARAMETER Runtime
    The .NET runtime identifier; win-x64 (default) or win-arm64.
#>
param(
    [string]$Version,
    [switch]$Release,
    [switch]$SkipTests,
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64"
)
$ErrorActionPreference = "Stop"

$root = (Resolve-Path "$PSScriptRoot\..").Path
. (Join-Path $PSScriptRoot "ReleaseTools.ps1")

if ($Version -or $Release) { Assert-CleanTree $root }
if ($Release) { Assert-GitHubCli }

# 1. A new version: in the project and in the changelog, as one commit.
if ($Version) {
    Set-ProjectVersion $root $Version
    Add-ChangelogRelease $root $Version
    git -C $root add Directory.Build.props CHANGELOG.md
    git -C $root commit -m "Release $Version"
    if ($LASTEXITCODE -ne 0) { throw "Could not commit the release." }
}

$projectVersion = Get-ProjectVersion $root
if ($Release) {
    # Checked before building, so a missing changelog section stops it early.
    $null = Get-ChangelogNotes $root $projectVersion
}

# 2. The tests, so a release is never made from a broken commit.
if (($Version -or $Release) -and -not $SkipTests) {
    dotnet test "$root\ScanTalon.slnx" --configuration $Configuration
    if ($LASTEXITCODE -ne 0) { throw "The tests failed; nothing was published." }
}

# 3. The exe, with the licences next to it.
$name = "ScanTalon-$projectVersion-$Runtime"
$out = Join-Path $root "artifacts\$name"
if (Test-Path $out) { Remove-Item -Recurse -Force $out }

dotnet publish "$root\src\ScanTalon.App\ScanTalon.App.csproj" `
    --configuration $Configuration `
    --runtime $Runtime `
    --self-contained true `
    --output $out `
    -p:Version=$projectVersion `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

Copy-Item (Join-Path $root "LICENSE") (Join-Path $out "LICENSE.txt") -Force
Copy-Item (Join-Path $root "THIRD-PARTY-NOTICES.txt") (Join-Path $out "THIRD-PARTY-NOTICES.txt") -Force

# 4. The zip, in releases\ (ignored by git).
$releases = Join-Path $root "releases"
New-Item -ItemType Directory -Force $releases | Out-Null
$zip = Join-Path $releases "$name.zip"
if (Test-Path $zip) { Remove-Item -Force $zip }
Compress-Archive -Path "$out\*" -DestinationPath $zip

$exe = Get-Item "$out\ScanTalon.exe"
Write-Host ("Published {0} ({1:N1} MB)" -f $exe.FullName, ($exe.Length / 1MB))
Write-Host "Zip: $zip"

# 5. The GitHub release.
if ($Release) {
    Publish-GitHubRelease $root $projectVersion $zip
    Write-Host "Released v$projectVersion on GitHub."
}
elseif ($Version) {
    Write-Host "Committed 'Release $projectVersion'. Try the zip, then run tools\publish.ps1 -Release to publish it."
}

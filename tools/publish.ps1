<#
.SYNOPSIS
    Builds ScanTalon's installer (Setup.exe), a portable zip and the update packages with Velopack, and
    can publish them as a release on GitHub.

.DESCRIPTION
    The program is published self-contained (the .NET runtime comes along, so nothing needs to be
    installed first) to artifacts\ScanTalon-<version>-<runtime>\, together with LICENSE.txt and
    THIRD-PARTY-NOTICES.txt (the licences of ScanTalon and of the components it includes ask for their
    notices to go with every copy).

    Velopack (the vpk tool, pinned in dotnet-tools.json) packs that folder into releases\<version>\:
    ScanTalon-Setup.exe installs per user without administrator rights, ScanTalon-Portable.zip runs from
    any folder, and the .nupkg packages and releases.win.json are what installed copies download when
    they update themselves from the GitHub releases.

    The version lives in Directory.Build.props, and the app shows it in its title bar and About dialog.
    A release in one go:

        tools\publish.ps1 -Version 0.4.0 -Release

    sets the version, turns [Unreleased] in CHANGELOG.md into the 0.4.0 section, commits "Release 0.4.0",
    runs the tests, builds and packs, tags v0.4.0, pushes the commit and the tag, and creates the GitHub
    release with the changelog section as its notes and the installer, the portable zip and the update
    packages attached. Without -Release it stops after packing, so Setup can be tried first; running again
    with only -Release then publishes that commit.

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

# 3. The app folder, with the licences next to it. Not a single file: Velopack installs the folder, and
#    the app starts faster when nothing has to be unpacked first.
$name = "ScanTalon-$projectVersion-$Runtime"
$out = Join-Path $root "artifacts\$name"
if (Test-Path $out) { Remove-Item -Recurse -Force $out }

dotnet publish "$root\src\ScanTalon.App\ScanTalon.App.csproj" `
    --configuration $Configuration `
    --runtime $Runtime `
    --self-contained true `
    --output $out `
    -p:Version=$projectVersion `
    -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

Copy-Item (Join-Path $root "LICENSE") (Join-Path $out "LICENSE.txt") -Force
Copy-Item (Join-Path $root "THIRD-PARTY-NOTICES.txt") (Join-Path $out "THIRD-PARTY-NOTICES.txt") -Force

# 4. Setup.exe, the portable zip and the update packages, in releases\<version> (ignored by git). For a
#    release, the previous version's package is fetched first so the update can be a small delta.
$releaseDir = Join-Path $root "releases\$projectVersion"
if (Test-Path $releaseDir) { Remove-Item -Recurse -Force $releaseDir }
New-Item -ItemType Directory -Force $releaseDir | Out-Null
if ($Release) { Get-PreviousRelease $root $releaseDir }
New-VelopackRelease $root $projectVersion $out $releaseDir $Runtime

Write-Host "Setup:    $(Join-Path $releaseDir 'ScanTalon-Setup.exe')"
Write-Host "Portable: $(Join-Path $releaseDir 'ScanTalon-Portable.zip')"

# 5. The GitHub release.
if ($Release) {
    Publish-GitHubRelease $root $projectVersion $releaseDir
    Write-Host "Released v$projectVersion on GitHub."
}
elseif ($Version) {
    Write-Host "Committed 'Release $projectVersion'. Try Setup, then run tools\publish.ps1 -Release to publish it."
}

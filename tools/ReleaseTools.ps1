<#
.SYNOPSIS
    Helpers for tools/publish.ps1: the version in Directory.Build.props, the release sections of
    CHANGELOG.md, and publishing a release on GitHub with the GitHub CLI (gh).

.DESCRIPTION
    Dot-sourced by publish.ps1; not meant to be run by itself. Kept apart so publish.ps1 reads as the
    steps of a release, and each step here can be read on its own.

    The version lives in one place, <Version> in Directory.Build.props. The app reads it from its own
    assembly (title bar, About, the local API), so setting it here is all a release needs.
#>

# Semantic version, optionally with a pre-release part: 1.2.3 or 1.2.3-beta.1.
$script:SemVer = '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$'

function Get-ProjectVersion([string]$Root) {
    [xml]$props = Get-Content (Join-Path $Root "Directory.Build.props")
    return [string]$props.Project.PropertyGroup.Version
}

function Set-ProjectVersion([string]$Root, [string]$Version) {
    if ($Version -notmatch $script:SemVer) { throw "'$Version' is not a version such as 1.2.3." }
    $path = Join-Path $Root "Directory.Build.props"
    $text = [IO.File]::ReadAllText($path)
    $new = [regex]::Replace($text, '<Version>[^<]*</Version>', "<Version>$Version</Version>")
    if ($new -eq $text -and (Get-ProjectVersion $Root) -ne $Version) { throw "Found no <Version> in $path." }
    [IO.File]::WriteAllText($path, $new)
}

# Turns the [Unreleased] section into the release's own section, dated today, and leaves an empty
# [Unreleased] above it for the next changes. A release without any listed change is refused: the notes
# on GitHub are taken from this section.
function Add-ChangelogRelease([string]$Root, [string]$Version) {
    $path = Join-Path $Root "CHANGELOG.md"
    $text = [IO.File]::ReadAllText($path)
    if ($text -match "(?m)^## \[$([regex]::Escape($Version))\]") { throw "CHANGELOG.md already has a section for $Version." }
    $unreleased = [regex]::Match($text, '(?ms)^## \[Unreleased\]\s*$(.*?)(?=^## \[)')
    if (-not $unreleased.Success) { throw "CHANGELOG.md has no [Unreleased] section above the last release." }
    if ($unreleased.Groups[1].Value -notmatch '(?m)^- ') { throw "The [Unreleased] section of CHANGELOG.md lists no changes." }
    $newline = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
    $date = Get-Date -Format "yyyy-MM-dd"
    $heading = [regex]::Match($text, '(?m)^## \[Unreleased\][^\r\n]*')
    $text = $text.Remove($heading.Index, $heading.Length).Insert($heading.Index, "## [Unreleased]$newline$newline## [$Version] - $date")
    [IO.File]::WriteAllText($path, $text)
}

# The text of the release's section in CHANGELOG.md, without its heading, for the GitHub release notes.
function Get-ChangelogNotes([string]$Root, [string]$Version) {
    # One kind of line ending, so the patterns need not care whether the checkout has CRLF.
    $text = [IO.File]::ReadAllText((Join-Path $Root "CHANGELOG.md")) -replace "`r`n", "`n"
    $pattern = '(?ms)^## \[' + [regex]::Escape($Version) + '\][^\n]*$(.*?)(?=^## \[|\z)'
    $section = [regex]::Match($text, $pattern)
    if (-not $section.Success -or $section.Groups[1].Value.Trim().Length -eq 0) {
        throw "CHANGELOG.md has no notes for $Version. Release with -Version to turn [Unreleased] into them."
    }
    return $section.Groups[1].Value.Trim()
}

function Assert-CleanTree([string]$Root) {
    $changes = git -C $Root status --porcelain
    if ($changes) { throw "Commit or stash the changes first; a release is made from a commit:`n$($changes -join "`n")" }
}

function Assert-GitHubCli {
    # gh and git write progress and "not found" to stderr. Under the caller's "Stop", Windows PowerShell 5.1
    # turns any stderr line into an error, so this function relies on the exit codes instead.
    $ErrorActionPreference = "Continue"
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { throw "The GitHub CLI (gh) is needed: winget install GitHub.cli" }
    gh auth status 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "The GitHub CLI is not signed in: run gh auth login." }
}

# Tags the current commit v<version> (or keeps that tag when it is already there), pushes the commit and
# the tag, and creates the GitHub release with the zip and the changelog notes. An existing release, or
# the tag on another commit, stops it: a published version is never replaced.
function Publish-GitHubRelease([string]$Root, [string]$Version, [string]$Zip) {
    # gh and git write progress and "not found" to stderr. Under the caller's "Stop", Windows PowerShell 5.1
    # turns any stderr line into an error, so this function relies on the exit codes instead.
    $ErrorActionPreference = "Continue"
    $tag = "v$Version"
    gh release view $tag 2>&1 | Out-Null
    if ($LASTEXITCODE -eq 0) { throw "GitHub already has the release $tag. Raise the version with -Version." }

    $head = git -C $Root rev-parse HEAD
    $tagged = git -C $Root rev-parse --verify --quiet "refs/tags/$tag^{commit}"
    if ($tagged -and $tagged -ne $head) { throw "The tag $tag points at another commit ($tagged)." }
    if (-not $tagged) {
        git -C $Root tag -a $tag -m "ScanTalon $Version"
        if ($LASTEXITCODE -ne 0) { throw "Could not tag $tag." }
    }

    $branch = git -C $Root rev-parse --abbrev-ref HEAD
    git -C $Root push origin $branch
    if ($LASTEXITCODE -ne 0) { throw "Could not push $branch." }
    git -C $Root push origin $tag
    if ($LASTEXITCODE -ne 0) { throw "Could not push the tag $tag." }

    $notesFile = Join-Path ([IO.Path]::GetTempPath()) "ScanTalon-$Version-notes.md"
    [IO.File]::WriteAllText($notesFile, (Get-ChangelogNotes $Root $Version))
    try {
        $prerelease = @()
        if ($Version.Contains("-")) { $prerelease = @("--prerelease") }
        gh release create $tag $Zip --verify-tag --title "ScanTalon $Version" --notes-file $notesFile @prerelease
        if ($LASTEXITCODE -ne 0) { throw "gh release create failed with exit code $LASTEXITCODE." }
    }
    finally {
        Remove-Item $notesFile -ErrorAction SilentlyContinue
    }
}

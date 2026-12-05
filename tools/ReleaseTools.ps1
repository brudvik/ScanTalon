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

# The Velopack app id. It names the install folder (%LOCALAPPDATA%\ScanTalonApp), which uninstalling deletes,
# so it must not be "ScanTalon": that folder holds the settings and the log, which are kept.
$script:PackId = "ScanTalonApp"

# The names the downloads get on GitHub, the same in every release, so ".../releases/latest/download/
# ScanTalon-Setup.exe" always gives the newest. Velopack finds updates by its own files, not by these.
$script:SetupName = "ScanTalon-Setup.exe"
$script:PortableName = "ScanTalon-Portable.zip"

function Get-RepositoryUrl([string]$Root) {
    [xml]$props = Get-Content (Join-Path $Root "Directory.Build.props")
    return [string]$props.Project.PropertyGroup.RepositoryUrl
}

# Fetches the newest release's full package from GitHub into $Dir, so vpk pack can make a delta package
# (only what changed) next to the full one. The first Velopack release has nothing to fetch, which is fine.
function Get-PreviousRelease([string]$Root, [string]$Dir) {
    $ErrorActionPreference = "Continue"
    $token = gh auth token 2>$null
    dotnet vpk download github --repoUrl (Get-RepositoryUrl $Root) --token $token --outputDir $Dir
    if ($LASTEXITCODE -ne 0) { Write-Host "No earlier Velopack release to make a delta package from; the full package is used." }
}

# Packs the published app folder into Setup.exe, a portable zip and the update packages, in $Dir, and
# copies Setup and the zip to the names they get on GitHub.
function New-VelopackRelease([string]$Root, [string]$Version, [string]$PackDir, [string]$Dir, [string]$Runtime) {
    $ErrorActionPreference = "Continue"
    [xml]$props = Get-Content (Join-Path $Root "Directory.Build.props")
    $notes = Join-Path $Dir "release-notes.md"
    $notesArg = @()
    try { [IO.File]::WriteAllText($notes, (Get-ChangelogNotes $Root $Version)); $notesArg = @("--releaseNotes", $notes) } catch { }
    dotnet vpk pack --packId $script:PackId --packVersion $Version --packDir $PackDir --mainExe ScanTalon.exe `
        --packTitle ScanTalon --packAuthors ([string]$props.Project.PropertyGroup.Authors) `
        --icon (Join-Path $Root "assets\icon\scantalon.ico") --aumid "ScanTalon.App" `
        --runtime $Runtime --outputDir $Dir @notesArg
    if ($LASTEXITCODE -ne 0) { throw "vpk pack failed with exit code $LASTEXITCODE." }
    Copy-Item (Get-ChildItem $Dir -Filter "*-Setup.exe" | Select-Object -First 1).FullName (Join-Path $Dir $script:SetupName) -Force
    Copy-Item (Get-ChildItem $Dir -Filter "*-Portable.zip" | Select-Object -First 1).FullName (Join-Path $Dir $script:PortableName) -Force
}

# Tags the current commit v<version> (or keeps that tag when it is already there), pushes the commit and
# the tag, creates the GitHub release with the changelog notes, and lets vpk upload the installer, the
# portable zip and the update packages into it. An existing release, or the tag on another commit, stops
# it: a published version is never replaced.
function Publish-GitHubRelease([string]$Root, [string]$Version, [string]$Dir) {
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

    $prerelease = @()
    if ($Version.Contains("-")) { $prerelease = @("--prerelease") }
    gh release create $tag --verify-tag --title "ScanTalon $Version" --notes-file (Join-Path $Dir "release-notes.md") @prerelease
    if ($LASTEXITCODE -ne 0) { throw "gh release create failed with exit code $LASTEXITCODE." }

    $repo = Get-RepositoryUrl $Root
    $token = gh auth token
    dotnet vpk upload github --repoUrl $repo --token $token --outputDir $Dir --merge --tag $tag --releaseName "ScanTalon $Version"
    if ($LASTEXITCODE -ne 0) { throw "vpk upload failed with exit code $LASTEXITCODE; the release $tag exists without all its files." }

    # Velopack names the downloads after the app id; give them the steady names (see $SetupName).
    $slug = ([Uri]$repo).AbsolutePath.Trim('/')
    # No double quotes in the jq filter: Windows PowerShell 5.1 strips them on the way to a native program.
    $assets = gh api "repos/$slug/releases/tags/$tag" --jq '.assets[] | [.id, .name] | @tsv'
    foreach ($line in $assets) {
        $id, $name = $line -split "`t", 2
        $new = $null
        if ($name -like "*-Setup.exe") { $new = $script:SetupName }
        elseif ($name -like "*-Portable.zip") { $new = $script:PortableName }
        if ($new -and $name -ne $new) {
            gh api -X PATCH "repos/$slug/releases/assets/$id" -f "name=$new" | Out-Null
            if ($LASTEXITCODE -ne 0) { Write-Warning "Could not rename $name to $new." }
        }
    }
}

<#
.SYNOPSIS
    Builds ScanTalon as one self-contained ScanTalon.exe for 64-bit Windows, ready to copy and run.

.DESCRIPTION
    The program is published self-contained (the .NET runtime is inside the file, so nothing needs to be
    installed first) and as a single file: the Norwegian satellite assembly and the native libraries are
    bundled too, and unpacked to a temporary folder the first time the program starts.

    The result is written to artifacts\ScanTalon-<version>-win-x64\ScanTalon.exe, with a zip of that
    folder next to it. The version comes from Directory.Build.props, which is kept in step with
    CHANGELOG.md.

.PARAMETER Configuration
    Release (default) or Debug.

.PARAMETER Runtime
    The .NET runtime identifier; win-x64 (default) or win-arm64.
#>
param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64"
)
$ErrorActionPreference = "Stop"

$root = Resolve-Path "$PSScriptRoot\.."
[xml]$props = Get-Content "$root\Directory.Build.props"
$version = $props.Project.PropertyGroup.Version
$name = "ScanTalon-$version-$Runtime"
$out = Join-Path $root "artifacts\$name"

if (Test-Path $out) { Remove-Item -Recurse -Force $out }

dotnet publish "$root\src\ScanTalon.App\ScanTalon.App.csproj" `
    --configuration $Configuration `
    --runtime $Runtime `
    --self-contained true `
    --output $out `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

# The MIT licence asks for its notice to go with every copy, so it travels with the exe.
Copy-Item (Join-Path $PSScriptRoot "..\LICENSE") (Join-Path $out "LICENSE.txt") -Force

$zip = "$out.zip"
if (Test-Path $zip) { Remove-Item -Force $zip }
Compress-Archive -Path "$out\*" -DestinationPath $zip

$exe = Get-Item "$out\ScanTalon.exe"
Write-Host ("Published {0} ({1:N1} MB)" -f $exe.FullName, ($exe.Length / 1MB))
Write-Host "Zip: $zip"

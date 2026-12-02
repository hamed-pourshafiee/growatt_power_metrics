# Builds a Velopack release of Power Meter into windows\Releases: a self-contained win-x64 publish
# (no .NET needed on the user's machine), then vpk pack, which writes the installer
# (GrowattPowerMeter-win-Setup.exe), the full and delta packages, and the feed the app updates from
# (releases.win.json). Upload all of them to a GitHub release; see windows/README.md.
#   powershell -ExecutionPolicy Bypass -File windows\scripts\pack.ps1 [-Version 1.0.1]
param(
    # Defaults to <Version> in windows\Directory.Build.props.
    [string]$Version,
    [string]$Output
)
$ErrorActionPreference = 'Stop'
$vpkVersion = '1.2.161'   # keep in step with the Velopack package in PowerMeter.App.csproj

# GetFullPath, not Resolve-Path: on a \\wsl.localhost path Resolve-Path leaves '..' in place.
$windows = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $Output) { $Output = Join-Path $windows 'Releases' }
$repo = Split-Path $windows -Parent
$project = Join-Path $windows 'src\PowerMeter.App\PowerMeter.App.csproj'

# The SDK may be on PATH, or user-scoped without being on PATH (as on the machine this was built on).
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe' }
if (-not (Test-Path $dotnet)) { throw 'The .NET 10 SDK was not found: install it, or put dotnet on PATH.' }
$env:DOTNET_ROOT = Split-Path $dotnet -Parent

if (-not $Version) { $Version = (& $dotnet msbuild $project -getProperty:Version).Trim() }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version '$Version' is not MAJOR.MINOR.PATCH." }

# Build on a local disk: tools refuse to run from a network path such as \\wsl.localhost.
$work = Join-Path $env:LOCALAPPDATA 'PowerMeterBuild'
$publish = Join-Path $work "publish\$Version"
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
& $dotnet publish $project -c Release -r win-x64 --self-contained -p:Version=$Version -o $publish -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

$tools = Join-Path $work 'tools'
$vpk = Join-Path $tools 'vpk.exe'
$installed = if (Test-Path $vpk) { & $dotnet tool list --tool-path $tools | Select-String "vpk\s+$([regex]::Escape($vpkVersion))" }
if (-not $installed) {
    & $dotnet tool update vpk --version $vpkVersion --tool-path $tools
    if ($LASTEXITCODE -ne 0) { throw "could not install vpk $vpkVersion" }
}

New-Item -ItemType Directory -Force -Path $Output | Out-Null
$pack = @(
    'pack',
    '--packId', 'GrowattPowerMeter',          # not 'PowerMeter': see project-docs/windows-plan.md §11.1
    '--packVersion', $Version,
    '--packTitle', 'Power Meter',
    '--packAuthors', 'Hamed Pourshafiee',
    '--packDir', $publish,
    '--runtime', 'win-x64',
    '--mainExe', 'PowerMeter.exe',
    '--icon', (Join-Path $windows 'src\PowerMeter.App\Assets\PowerMeter.ico'),
    '--aumid', 'Growatt.PowerMeter',          # the toasts' identity, so the shortcut and the toasts agree
    '--noPortable',
    '--outputDir', [System.IO.Path]::GetFullPath($Output)
)
$notes = Join-Path $repo "project-docs\release-notes\windows-v$Version.md"
if (Test-Path $notes) { $pack += @('--releaseNotes', $notes) } else { Write-Warning "No release notes at $notes" }
& $vpk @pack
if ($LASTEXITCODE -ne 0) { throw "vpk pack failed with exit code $LASTEXITCODE" }
"Power Meter $Version packed into $([System.IO.Path]::GetFullPath($Output))"

[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime = 'win-x64',

    # Version for the installer; defaults to the <Version> in autclis.csproj.
    [string]$Version,

    # Also build the installer (needs Inno Setup 6: https://jrsoftware.org/isinfo.php).
    [switch]$Installer
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'autclis.csproj'
$output = Join-Path $root "dist\$Runtime"

if (-not $Version) { $Version = ([xml](Get-Content $project)).Project.PropertyGroup.Version | Select-Object -First 1 }

& dotnet publish $project -c Release -r $Runtime --self-contained true `
    -p:PublishSingleFile=true `
    -p:EnableCompressionInSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -p:Version=$Version `
    -o $output

if ($LASTEXITCODE -ne 0) { throw "autclis publishing failed (exit code $LASTEXITCODE)." }

# The single-file build extracts its native libraries at startup, so only autclis.exe is needed.
Get-ChildItem $output -File | Where-Object { $_.Name -notin 'autclis.exe', 'autclis-setup.exe', 'SHA256SUMS.txt' } | Remove-Item

$artifacts = @(Join-Path $output 'autclis.exe')

if ($Installer) {
    $iscc = @(
        (Get-Command iscc -ErrorAction SilentlyContinue).Source,
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    ) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
    if (-not $iscc) { throw 'Inno Setup 6 (ISCC.exe) was not found. Install it from https://jrsoftware.org/isinfo.php or run without -Installer.' }

    & $iscc "/DAppVersion=$Version" "/DSourceExe=$(Join-Path $output 'autclis.exe')" "/O$output" (Join-Path $root 'installer\autclis.iss')
    if ($LASTEXITCODE -ne 0) { throw "Installer build failed (exit code $LASTEXITCODE)." }
    $artifacts += Join-Path $output 'autclis-setup.exe'
}

$sums = foreach ($file in $artifacts) { "$((Get-FileHash -Algorithm SHA256 $file).Hash) *$(Split-Path $file -Leaf)" }
Set-Content -Path (Join-Path $output 'SHA256SUMS.txt') -Value $sums

foreach ($file in $artifacts) { Write-Output "Published: $file ($([math]::Round((Get-Item $file).Length / 1MB, 1)) MB)" }
Write-Output "SHA-256:"
$sums | ForEach-Object { Write-Output "  $_" }

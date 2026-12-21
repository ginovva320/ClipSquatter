# Builds ClipSquatter and its installer.
#   .\build.ps1                    -> publish\ and dist\ClipSquatter-Setup-<version>.exe (version from the .csproj)
#   .\build.ps1 -Version 1.2.3     -> same, stamped with that version (used by the release workflow)
#   .\build.ps1 -SkipInstaller     -> publish\ only
param(
    [string]$Version,
    [switch]$SkipInstaller
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

# HandBrakeCLI comes from HandBrake's official GitHub releases. It's not committed to git.
# To upgrade: change both values. The hash is SHA-256 of the win-x86_64 zip.
$hbVersion = '1.12.0'
$hbSha256 = '1B2E6B7DBD78E434D681A5171F779358EA0B4B73392FC182804C146BD37AF4B7'

if (-not $Version) {
    [xml]$proj = Get-Content (Join-Path $root 'src\ClipSquatter.csproj')
    $Version = $proj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
}
Write-Host "Building ClipSquatter $Version"

# 1. HandBrakeCLI
$hbDir = Join-Path $root 'vendor\handbrake'
if (-not (Test-Path (Join-Path $hbDir 'HandBrakeCLI.exe'))) {
    Write-Host "Downloading HandBrakeCLI $hbVersion..."
    New-Item -ItemType Directory -Force $hbDir | Out-Null
    $zip = Join-Path ([IO.Path]::GetTempPath()) "HandBrakeCLI-$hbVersion.zip"
    Invoke-WebRequest "https://github.com/HandBrake/HandBrake/releases/download/$hbVersion/HandBrakeCLI-$hbVersion-win-x86_64.zip" -OutFile $zip
    $actual = (Get-FileHash $zip -Algorithm SHA256).Hash
    if ($actual -ne $hbSha256) { throw "HandBrakeCLI download hash mismatch: expected $hbSha256, got $actual" }
    Expand-Archive $zip -DestinationPath $hbDir -Force
}

# 2. App
$publish = Join-Path $root 'publish'
if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }
dotnet publish (Join-Path $root 'src\ClipSquatter.csproj') -c Release -o $publish "-p:Version=$Version"
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

if ($SkipInstaller) { return }

# 3. Installer
$iscc = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 not found. Install it with: winget install JRSoftware.InnoSetup" }

& $iscc "/DAppVersion=$Version" (Join-Path $root 'installer\ClipSquatter.iss')
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed" }

param(
    [string]$Configuration = "Release",
    [string]$OutputZip = "Ember-win-x64.zip",
    [switch]$SkipPublish
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$resolvedZip = if ([System.IO.Path]::IsPathRooted($OutputZip)) {
    $OutputZip
}
else {
    Join-Path $repoRoot $OutputZip
}

$distDir = Join-Path $repoRoot "dist"
$projectPath = Join-Path $repoRoot "Ember.csproj"
$shortcutScript = Join-Path $PSScriptRoot "Create-Shortcut.ps1"

if (-not (Test-Path -LiteralPath $shortcutScript -PathType Leaf)) {
    throw "Required helper script not found: $shortcutScript"
}

if (-not $SkipPublish) {
    if (Test-Path -LiteralPath $distDir) {
        Remove-Item -LiteralPath $distDir -Recurse -Force
    }

    Write-Host "Publishing Ember ($Configuration) to $distDir ..."
    & dotnet publish $projectPath -c $Configuration -o $distDir --self-contained false
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed with exit code $LASTEXITCODE."
    }
}

$exePath = Join-Path $distDir "Ember.exe"
$runtimeConfigPath = Join-Path $distDir "Ember.runtimeconfig.json"

if (-not (Test-Path -LiteralPath $exePath -PathType Leaf)) {
    throw "Expected published executable not found: $exePath"
}
if (-not (Test-Path -LiteralPath $runtimeConfigPath -PathType Leaf)) {
    throw "Expected runtime config not found: $runtimeConfigPath"
}

$staging = Join-Path ([System.IO.Path]::GetTempPath()) ("ember-pkg-" + [guid]::NewGuid().ToString("N"))

try {
    New-Item -ItemType Directory -Path $staging -Force | Out-Null

    Copy-Item -Path (Join-Path $distDir "*") -Destination $staging -Recurse -Force -Exclude "*.pdb"
    Get-ChildItem -Path $staging -Filter "*.pdb" -Recurse -File | Remove-Item -Force

    Copy-Item -LiteralPath $shortcutScript -Destination (Join-Path $staging "Create-Shortcut.ps1") -Force

    $cmdContent = "@echo off`r`npowershell -NoProfile -ExecutionPolicy Bypass -File `"%~dp0Create-Shortcut.ps1`"`r`n"
    [System.IO.File]::WriteAllText((Join-Path $staging "Create-Desktop-Shortcut.cmd"), $cmdContent, [System.Text.Encoding]::ASCII)

    $quickstart = @"
Ember - Path of Exile 2 Companion (Portable Windows x64)
========================================================

1. Extract Everything Together
   Extract all files from this archive into a folder of your choice
   (for example: C:\Games\Ember). Keep all DLL and JSON files alongside Ember.exe.

2. Prerequisite: .NET 10 Desktop Runtime (Windows x64)
   Ember is framework-dependent and requires the .NET 10 Desktop Runtime:
   https://dotnet.microsoft.com/en-us/download/dotnet/10.0

3. Launch & Optional Shortcuts
   - Double-click Ember.exe to start the overlay.
   - Double-click Create-Desktop-Shortcut.cmd to add an Ember shortcut to your Desktop.
   - Power users can also run Create-Shortcut.ps1 -StartMenu for a Start Menu shortcut.

4. Default Hotkeys (while PoE 2 is focused)
   - Alt+Q : Show or hide the Ember overlay
   - Alt+W : Price check the item under your cursor
   - Alt+D : Copy item and open local Item Workbench analysis
   - Alt+S : Capture a game screenshot for chat/stash review
   - Alt+P : Toggle overlay click-through

5. Privacy & Safety
   - Client.txt is read locally (read-only) for zone/level/whisper detection.
   - Ember never reads POESESSID or session cookies, and never clicks or acts in game.
   - AI chat is optional and only active when you enter your own OpenRouter API key in Settings.
"@
    [System.IO.File]::WriteAllText((Join-Path $staging "QUICKSTART.txt"), $quickstart, (New-Object System.Text.UTF8Encoding($false)))

    $zipParent = Split-Path -Parent $resolvedZip
    if (-not [string]::IsNullOrWhiteSpace($zipParent) -and -not (Test-Path -LiteralPath $zipParent)) {
        New-Item -ItemType Directory -Path $zipParent -Force | Out-Null
    }
    if (Test-Path -LiteralPath $resolvedZip) {
        Remove-Item -LiteralPath $resolvedZip -Force
    }

    Compress-Archive -Path (Join-Path $staging "*") -DestinationPath $resolvedZip -Force

    $stagedFiles = @(Get-ChildItem -Path $staging -Recurse -File)
    $zipInfo = Get-Item -LiteralPath $resolvedZip
    $sizeMb = [Math]::Round($zipInfo.Length / 1MB, 2)
    Write-Host "Packaged $($stagedFiles.Count) files into $($zipInfo.FullName) ($($zipInfo.Length) bytes / $sizeMb MB)"
}
finally {
    if (Test-Path -LiteralPath $staging) {
        Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
    }
}

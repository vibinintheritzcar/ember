param(
    [switch]$StartMenu,
    [switch]$NoDesktop,
    [string]$TargetDir = $PSScriptRoot
)

$ErrorActionPreference = 'Stop'

$candidate = Join-Path $TargetDir "Ember.exe"
if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) {
    $fallback = Join-Path $TargetDir "..\dist\Ember.exe"
    if (Test-Path -LiteralPath $fallback -PathType Leaf) {
        $candidate = $fallback
    }
    else {
        throw "Ember.exe was not found in '$TargetDir' or '$($TargetDir)\..\dist'. Extract the full Ember archive or run tools/package.ps1 first."
    }
}

$exePath = (Resolve-Path -LiteralPath $candidate).Path
$workingDir = Split-Path -Parent $exePath
$description = "Ember · Path of Exile 2 Companion"

$shell = New-Object -ComObject WScript.Shell
$created = @()

try {
    if (-not $NoDesktop) {
        $desktopDir = [Environment]::GetFolderPath('Desktop')
        if ([string]::IsNullOrWhiteSpace($desktopDir) -or -not (Test-Path -LiteralPath $desktopDir)) {
            throw "Could not resolve the Windows Desktop folder."
        }
        $desktopLinkPath = Join-Path $desktopDir "Ember.lnk"
        $shortcut = $shell.CreateShortcut($desktopLinkPath)
        $shortcut.TargetPath = $exePath
        $shortcut.WorkingDirectory = $workingDir
        $shortcut.IconLocation = "$exePath,0"
        $shortcut.Description = $description
        $shortcut.Save()
        $created += $desktopLinkPath
    }

    if ($StartMenu) {
        $programsDir = [Environment]::GetFolderPath('Programs')
        if ([string]::IsNullOrWhiteSpace($programsDir) -or -not (Test-Path -LiteralPath $programsDir)) {
            throw "Could not resolve the Windows Start Menu Programs folder."
        }
        $startLinkPath = Join-Path $programsDir "Ember.lnk"
        $shortcut = $shell.CreateShortcut($startLinkPath)
        $shortcut.TargetPath = $exePath
        $shortcut.WorkingDirectory = $workingDir
        $shortcut.IconLocation = "$exePath,0"
        $shortcut.Description = $description
        $shortcut.Save()
        $created += $startLinkPath
    }
}
finally {
    if ($null -ne $shell) {
        [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($shell)
    }
}

foreach ($path in $created) {
    Write-Host "Created shortcut: $path -> $exePath"
}

if ($created.Count -eq 0) {
    Write-Host "No shortcuts created (both Desktop skipped and StartMenu not requested)."
}

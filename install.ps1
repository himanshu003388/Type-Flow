param(
    [switch]$AutoStart,
    [switch]$NoAutoStart,
    [switch]$Uninstall
)

$ErrorActionPreference = "Stop"

$InstallDir = Join-Path $env:LOCALAPPDATA "Programs\Type Flow"
$ExePath = Join-Path $InstallDir "Type Flow.exe"
$StartMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$ShortcutPath = Join-Path $StartMenuDir "Type Flow.lnk"
$DesktopShortcutPath = Join-Path ([Environment]::GetFolderPath("DesktopDirectory")) "Type Flow.lnk"
$RunKeyPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
$UninstallKeyPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\TypeFlow"
$ConfigDir = Join-Path $env:LOCALAPPDATA "Type Flow"
$ConfigPath = Join-Path $ConfigDir "config.json"

function Stop-RunningTypeFlow {
    $procs = Get-Process -Name "Type Flow" -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $ExePath -or $_.Path -eq "$PSScriptRoot\dist\Type Flow.exe" }
    if ($procs) {
        Write-Host "Closing running Type Flow..." -ForegroundColor Yellow
        $procs | Stop-Process -Force
        Start-Sleep -Milliseconds 350
    }
}

if ($Uninstall) {
    Stop-RunningTypeFlow
    Remove-ItemProperty -Path $RunKeyPath -Name "Type Flow" -ErrorAction SilentlyContinue
    if (Test-Path $UninstallKeyPath) { Remove-Item $UninstallKeyPath -Recurse -Force }
    if (Test-Path $ShortcutPath) { Remove-Item $ShortcutPath -Force }
    if (Test-Path $DesktopShortcutPath) { Remove-Item $DesktopShortcutPath -Force }
    if (Test-Path $InstallDir) { Remove-Item $InstallDir -Recurse -Force }
    Write-Host "Type Flow uninstalled cleanly. (Your settings/history remain in $ConfigDir.)" -ForegroundColor Green
    exit 0
}

Write-Host "=== Type Flow Installer ===" -ForegroundColor Cyan

# Locate dotnet
$localDotnet = Join-Path $env:LOCALAPPDATA "dotnet-sdk\dotnet.exe"
if (Test-Path $localDotnet) {
    $dotnet = $localDotnet
    $env:DOTNET_ROOT = Split-Path $localDotnet -Parent
    $env:PATH = "$($env:DOTNET_ROOT);$env:PATH"
} else {
    $dotnet = "dotnet"
}

Stop-RunningTypeFlow

Write-Host "1/4 Publishing Type Flow..." -ForegroundColor Cyan
New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
& $dotnet publish "$PSScriptRoot\src\TypeFlow.App\TypeFlow.App.csproj" `
    -c Release `
    -r win-x64 `
    --no-self-contained `
    -o $InstallDir
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "2/4 Creating Start Menu and Desktop shortcuts..." -ForegroundColor Cyan
New-Item -ItemType Directory -Path $StartMenuDir -Force | Out-Null
$shell = New-Object -ComObject WScript.Shell
foreach ($lnkPath in @($ShortcutPath, $DesktopShortcutPath)) {
    $shortcut = $shell.CreateShortcut($lnkPath)
    $shortcut.TargetPath = $ExePath
    $shortcut.WorkingDirectory = $InstallDir
    $shortcut.Description = "Type Flow Voice Dictation"
    $shortcut.Save()
}

# 3/4 Ask user whether to turn on/start Type Flow automatically when PC starts
$enableStartup = $true
if ($AutoStart) {
    $enableStartup = $true
} elseif ($NoAutoStart) {
    $enableStartup = $false
} else {
    Write-Host ""
    $answer = Read-Host "3/4 Start Type Flow automatically when your PC/laptop turns on? (Y/n) [Default: Y]"
    if ($answer -match '^[nN]') {
        $enableStartup = $false
    }
}

if ($enableStartup) {
    if (-not (Test-Path -LiteralPath $RunKeyPath)) {
        New-Item -Path $RunKeyPath -Force | Out-Null
    }
    Set-ItemProperty -Path $RunKeyPath -Name "Type Flow" -Value "`"$ExePath`" --minimized"
    Write-Host "    -> Auto-start ON: Type Flow will start quietly in tray on Windows boot." -ForegroundColor Green
} else {
    Remove-ItemProperty -Path $RunKeyPath -Name "Type Flow" -ErrorAction SilentlyContinue
    Write-Host "    -> Auto-start OFF: Open Type Flow from Start Menu whenever you want it." -ForegroundColor Yellow
}

# Sync Startup preference + StartupPromptAsked in config.json without overwriting user keys
New-Item -ItemType Directory -Path $ConfigDir -Force | Out-Null
$cfg = [ordered]@{}
if (Test-Path $ConfigPath) {
    try {
        $loaded = Get-Content $ConfigPath -Raw | ConvertFrom-Json
        foreach ($prop in $loaded.PSObject.Properties) {
            $cfg[$prop.Name] = $prop.Value
        }
    } catch {
        throw "Could not read existing Type Flow settings at $ConfigPath. The installer preserved the file. $($_.Exception.Message)"
    }
}
$cfg["LaunchAtStartup"] = $enableStartup
$cfg["StartupPromptAsked"] = $true
$tempConfig = Join-Path $ConfigDir ("config." + [guid]::NewGuid().ToString("N") + ".tmp")
try {
    $cfg | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $tempConfig -Encoding UTF8
    if (Test-Path -LiteralPath $ConfigPath) {
        [IO.File]::Replace($tempConfig, $ConfigPath, [System.Management.Automation.Language.NullString]::Value)
    } else {
        [IO.File]::Move($tempConfig, $ConfigPath)
    }
} finally {
    if (Test-Path -LiteralPath $tempConfig) { Remove-Item -LiteralPath $tempConfig }
}

Write-Host "4/4 Installed cleanly to $InstallDir" -ForegroundColor Green

# Register with Windows Settings -> Apps -> Installed apps
$estKb = [int][Math]::Max(1, ((Get-ChildItem $InstallDir -Recurse -File | Measure-Object -Property Length -Sum).Sum / 1KB))
New-Item -Path $UninstallKeyPath -Force | Out-Null
Set-ItemProperty -Path $UninstallKeyPath -Name "DisplayName" -Value "Type Flow"
Set-ItemProperty -Path $UninstallKeyPath -Name "DisplayVersion" -Value "1.0.5"
Set-ItemProperty -Path $UninstallKeyPath -Name "Publisher" -Value "himanshu003388"
Set-ItemProperty -Path $UninstallKeyPath -Name "DisplayIcon" -Value "`"$ExePath`",0"
Set-ItemProperty -Path $UninstallKeyPath -Name "InstallLocation" -Value $InstallDir
Set-ItemProperty -Path $UninstallKeyPath -Name "UninstallString" -Value "`"$ExePath`" --uninstall"
Set-ItemProperty -Path $UninstallKeyPath -Name "QuietUninstallString" -Value "`"$ExePath`" --uninstall --quiet"
Set-ItemProperty -Path $UninstallKeyPath -Name "URLInfoAbout" -Value "https://github.com/himanshu003388/Type-Flow"
Set-ItemProperty -Path $UninstallKeyPath -Name "NoModify" -Value 1 -Type DWord
Set-ItemProperty -Path $UninstallKeyPath -Name "NoRepair" -Value 1 -Type DWord
Set-ItemProperty -Path $UninstallKeyPath -Name "EstimatedSize" -Value $estKb -Type DWord

if (-not $AutoStart -and -not $NoAutoStart) {
    $launchNow = Read-Host "Launch Type Flow now? (Y/n) [Default: Y]"
    if ($launchNow -notmatch '^[nN]') {
        Start-Process -FilePath $ExePath -WorkingDirectory $InstallDir
    }
} else {
    Start-Process -FilePath $ExePath -WorkingDirectory $InstallDir
}

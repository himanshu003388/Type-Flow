param(
    [switch]$TestOnly,
    [switch]$PublishOnly
)

$ErrorActionPreference = "Stop"

$localDotnet = Join-Path $env:LOCALAPPDATA "dotnet-sdk\dotnet.exe"
if (Test-Path $localDotnet) {
    $dotnet = $localDotnet
    $env:DOTNET_ROOT = Split-Path $localDotnet -Parent
    $env:PATH = "$($env:DOTNET_ROOT);$env:PATH"
} else {
    $dotnet = "dotnet"
}

Write-Host "Running unit tests..." -ForegroundColor Cyan
& $dotnet build "$PSScriptRoot\Type Flow.slnx" --configuration Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& $dotnet test "$PSScriptRoot\Type Flow.slnx" --configuration Release --no-build
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if ($TestOnly) { exit 0 }

Write-Host "Publishing Type Flow to dist\..." -ForegroundColor Cyan
$running = Get-Process -Name "Type Flow" -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq "$PSScriptRoot\dist\Type Flow.exe" }
if ($running) {
    Write-Host "Closing running Type Flow instance to update dist\..." -ForegroundColor Yellow
    $running | Stop-Process -Force
    Start-Sleep -Milliseconds 300
}

& $dotnet publish "$PSScriptRoot\src\TypeFlow.App\TypeFlow.App.csproj" `
    -c Release `
    -r win-x64 `
    --no-self-contained `
    -o "$PSScriptRoot\dist"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if ($PublishOnly) {
    Write-Host "Published to $PSScriptRoot\dist\Type Flow.exe" -ForegroundColor Green
    exit 0
}

Write-Host "Launching Type Flow..." -ForegroundColor Green
Start-Process -FilePath "$PSScriptRoot\dist\Type Flow.exe"

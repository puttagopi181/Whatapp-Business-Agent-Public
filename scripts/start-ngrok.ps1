# Run this script in your own PowerShell window (not inside Cursor sandbox).
# Requires: ngrok installed, API running on port 5098

$ngrokExe = "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\Ngrok.Ngrok_Microsoft.Winget.Source_8wekyb3d8bbwe\ngrok.exe"
if (-not (Test-Path $ngrokExe)) {
    $ngrokExe = (Get-Command ngrok -ErrorAction SilentlyContinue).Source
}

if (-not $ngrokExe -or -not (Test-Path $ngrokExe)) {
    Write-Error "ngrok not found. Install with: winget install Ngrok.Ngrok"
    exit 1
}

Write-Host "Using ngrok: $ngrokExe" -ForegroundColor Cyan
Write-Host ""
Write-Host "If authtoken is not configured yet, run once:" -ForegroundColor Yellow
Write-Host "  ngrok config add-authtoken YOUR_TOKEN_FROM_NGROK_DASHBOARD"
Write-Host ""
Write-Host "Starting tunnel to http://localhost:5098 ..." -ForegroundColor Green
Write-Host "Your Meta callback URL will be: https://<shown-below>.ngrok-free.app/api/webhooks/whatsapp"
Write-Host ""

& $ngrokExe http 5098

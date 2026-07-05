# Push to GitHub → Render auto-deploys the API (if connected).
# Usage:
#   .\scripts\deploy-api.ps1
#   .\scripts\deploy-api.ps1 -Message "fix webhook handling"

param(
    [string]$Message = "Deploy API to Render",
    [string]$Branch = "master"
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

$status = git status --porcelain
if ($status) {
    git add -A
    git reset HEAD scripts/meta.env src/backend/WhatsAppAI.Api/appsettings.local.json 2>$null
    $stillDirty = git status --porcelain
    if ($stillDirty) {
        git commit -m $Message
        Write-Host "Committed changes." -ForegroundColor Green
    } else {
        Write-Host "No committable changes (only local secrets)." -ForegroundColor Yellow
    }
} else {
    Write-Host "No file changes. Pushing current branch to trigger deploy anyway." -ForegroundColor Yellow
}

git push origin $Branch
Write-Host ""
Write-Host "Pushed to origin/$Branch. Render will rebuild if auto-deploy is enabled." -ForegroundColor Green
Write-Host "Webhook URL: https://YOUR-SERVICE.onrender.com/api/webhooks/whatsapp" -ForegroundColor Cyan
Write-Host "Health check:  https://YOUR-SERVICE.onrender.com/health" -ForegroundColor Cyan

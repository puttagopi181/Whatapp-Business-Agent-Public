# Public tunnel for local API (no ngrok install needed).
# Requires: Node.js/npx, API running on port 5098
#
# Usage (keep this window open):
#   .\scripts\start-tunnel.ps1
#
# Meta callback URL:
#   https://<shown-url>/api/webhooks/whatsapp
# Verify token (set in appsettings.local.json / user secrets):
#   your-webhook-verify-token

Write-Host "Starting localtunnel on port 5098..." -ForegroundColor Cyan
Write-Host "Meta callback URL: https://<tunnel-host>/api/webhooks/whatsapp" -ForegroundColor Yellow
Write-Host "Verify token: (value from your local config)" -ForegroundColor Yellow
Write-Host ""

npx --yes localtunnel --port 5098

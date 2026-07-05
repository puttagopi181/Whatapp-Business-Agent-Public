# Configure WhatsApp secrets + Meta webhook from this repo (minimal Meta UI).
#
# Usage:
#   1. Copy meta.env.example → meta.env and fill values
#   2. Ensure API is running on port 5098 (for webhook verify)
#   3. .\scripts\meta-setup.ps1
#
# Or pass parameters:
#   .\scripts\meta-setup.ps1 -AppId "123" -AppSecret "abc" -CallbackUrl "https://....loca.lt/api/webhooks/whatsapp"

param(
    [string]$EnvFile = "$PSScriptRoot\meta.env",
    [string]$AppId,
    [string]$AppSecret,
    [string]$PhoneNumberId,
    [string]$WabaId,
    [string]$AccessToken,
    [string]$CallbackUrl,
    [string]$VerifyToken = "your-webhook-verify-token",
    [string]$ApiProject = "$PSScriptRoot\..\src\backend\WhatsAppAI.Api"
)

function Read-EnvFile($path) {
    $vars = @{}
    if (-not (Test-Path $path)) { return $vars }
    Get-Content $path | ForEach-Object {
        if ($_ -match '^\s*#' -or $_ -notmatch '=') { return }
        $k, $v = $_ -split '=', 2
        $vars[$k.Trim()] = $v.Trim()
    }
    return $vars
}

$envVars = Read-EnvFile $EnvFile
if (-not $AppId) { $AppId = $envVars['META_APP_ID'] }
if (-not $AppSecret) { $AppSecret = $envVars['META_APP_SECRET'] }
if (-not $PhoneNumberId) { $PhoneNumberId = $envVars['META_PHONE_NUMBER_ID'] }
if (-not $WabaId) { $WabaId = $envVars['META_WABA_ID'] }
if (-not $AccessToken) { $AccessToken = $envVars['META_ACCESS_TOKEN'] }
if (-not $CallbackUrl) { $CallbackUrl = $envVars['META_CALLBACK_URL'] }
if ($envVars['META_VERIFY_TOKEN']) { $VerifyToken = $envVars['META_VERIFY_TOKEN'] }

$missing = @()
if (-not $AppId) { $missing += 'META_APP_ID' }
if (-not $AppSecret) { $missing += 'META_APP_SECRET' }
if (-not $PhoneNumberId) { $missing += 'META_PHONE_NUMBER_ID' }
if (-not $AccessToken) { $missing += 'META_ACCESS_TOKEN' }
if (-not $CallbackUrl) { $missing += 'META_CALLBACK_URL' }

if ($missing.Count -gt 0) {
    Write-Host "Missing required values: $($missing -join ', ')" -ForegroundColor Red
    Write-Host "Copy scripts/meta.env.example to scripts/meta.env and fill them in." -ForegroundColor Yellow
    exit 1
}

Write-Host "Saving dotnet user-secrets..." -ForegroundColor Cyan
Push-Location $ApiProject
dotnet user-secrets set "WhatsApp:PhoneNumberId" $PhoneNumberId | Out-Null
dotnet user-secrets set "WhatsApp:AccessToken" $AccessToken | Out-Null
dotnet user-secrets set "WhatsApp:VerifyToken" $VerifyToken | Out-Null
dotnet user-secrets set "WhatsApp:AppSecret" $AppSecret | Out-Null
if ($WabaId) {
    dotnet user-secrets set "WhatsApp:BusinessAccountId" $WabaId | Out-Null
}
Pop-Location
Write-Host "User secrets saved." -ForegroundColor Green

Write-Host "Registering webhook with Meta Graph API..." -ForegroundColor Cyan
Write-Host "Callback URL: $CallbackUrl"

$appAccessToken = "$AppId|$AppSecret"
$graphUrl = "https://graph.facebook.com/v25.0/$AppId/subscriptions"

try {
    $response = Invoke-RestMethod -Method Post -Uri $graphUrl -Body @{
        object       = "whatsapp_business_account"
        callback_url = $CallbackUrl
        verify_token = $VerifyToken
        fields       = "messages"
        access_token = $appAccessToken
    }
    Write-Host "Webhook registered successfully." -ForegroundColor Green
    if ($response.success) {
        Write-Host "Meta response: success=$($response.success)"
    }
}
catch {
    Write-Host "Webhook registration failed:" -ForegroundColor Red
    Write-Host $_.Exception.Message
    if ($_.ErrorDetails.Message) { Write-Host $_.ErrorDetails.Message }
    Write-Host ""
    Write-Host "Common fixes:" -ForegroundColor Yellow
    Write-Host "  - API must be running and reachable at CallbackUrl before registering"
    Write-Host "  - Verify token in meta.env must match what Meta expects"
    Write-Host "  - Check META_APP_ID and META_APP_SECRET in App settings → Basic"
    exit 1
}

Write-Host ""
Write-Host "Done. Restart API if it was already running:" -ForegroundColor Green
Write-Host "  dotnet run --project src/backend/WhatsAppAI.Api"
Write-Host ""
Write-Host "Test: message +1 555 196 1100 from a phone listed under Meta → API Setup → To"

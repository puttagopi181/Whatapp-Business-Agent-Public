# WhatsApp Cloud API Setup

This guide connects Meta WhatsApp Business Cloud API to the webhook at `/api/webhooks/whatsapp`.

## What you need from Meta

Create or use an app in [Meta for Developers](https://developers.facebook.com/) with **WhatsApp** product enabled.

| Value | Config key | Where to find it |
|-------|------------|------------------|
| Phone Number ID | `WhatsApp:PhoneNumberId` | WhatsApp → API Setup → Phone number ID |
| Access Token | `WhatsApp:AccessToken` | WhatsApp → API Setup → Temporary token (or System User token for production) |
| Verify Token | `WhatsApp:VerifyToken` | **You choose this** — any secret string used during webhook registration |
| App Secret | `WhatsApp:AppSecret` | App Settings → Basic → App Secret |
| Business Account ID | `WhatsApp:BusinessAccountId` | WhatsApp → API Setup (optional, for reference) |
| API Version | `WhatsApp:ApiVersion` | Default `v19.0` (match Meta docs) |

## Configure locally (user secrets)

```powershell
cd src/backend/WhatsAppAI.Api

dotnet user-secrets set "WhatsApp:PhoneNumberId" "YOUR_PHONE_NUMBER_ID"
dotnet user-secrets set "WhatsApp:AccessToken" "YOUR_ACCESS_TOKEN"
dotnet user-secrets set "WhatsApp:VerifyToken" "my-secret-verify-token"
dotnet user-secrets set "WhatsApp:AppSecret" "YOUR_APP_SECRET"
dotnet user-secrets set "WhatsApp:BusinessAccountId" "YOUR_WABA_ID"
```

## Local webhook with ngrok

1. Start the API: `dotnet run --project WhatsAppAI.Api`
2. Expose it: `ngrok http 5098` (or your launch port)
3. In Meta → WhatsApp → Configuration → Webhook:
   - **Callback URL:** `https://<ngrok-id>.ngrok.io/api/webhooks/whatsapp`
   - **Verify token:** same as `WhatsApp:VerifyToken`
   - Subscribe to **messages** field

## Test without WhatsApp (development)

Use the debug endpoint (Development only):

```http
POST /api/debug/message
Content-Type: application/json

{
  "phoneNumber": "919999999999",
  "message": "romantic gifts under 1000"
}
```

This runs the full conversation flow without sending WhatsApp messages.

## Webhook security

- **GET** `/api/webhooks/whatsapp` — Meta verification (`hub.mode`, `hub.verify_token`, `hub.challenge`)
- **POST** — validates `X-Hub-Signature-256` when `WhatsApp:AppSecret` is configured

If App Secret is not set (local dev only), signature validation is skipped.

## Message flow

```
Customer WhatsApp → Meta Cloud API → POST webhook
  → MessageOrchestrator (intent + search + cart)
  → MetaWhatsAppClient (text + product images)
  → Customer WhatsApp
```

Supported intents: greeting, search, add_to_cart, view_cart, confirm_order, cancel, help.

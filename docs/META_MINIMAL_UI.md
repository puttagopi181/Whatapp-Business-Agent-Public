# Meta setup — minimum UI clicks

Most confusion comes from redoing Meta UI every time. **You only need Meta UI once.** After that, run scripts from this repo.

## What you MUST do in Meta UI (one time only)

| # | Where in Meta | Action |
|---|---------------|--------|
| 1 | developers.facebook.com → Create App | Use case: **Connect with customers through WhatsApp** |
| 2 | WhatsApp → Step 5 | **Add / migrate** your business phone number |
| 3 | App settings → Basic | Copy **App ID** and **App Secret** (for our script) |

That's it for Meta UI.

## What we do from this project (no Meta UI)

| Task | How |
|------|-----|
| Save tokens & IDs | `scripts/meta-setup.ps1` |
| Register webhook URL | Same script (Graph API) |
| Run bot | `dotnet run --project src/backend/WhatsAppAI.Api` |
| Public URL (dev) | `scripts/start-tunnel.ps1` |
| Public URL (production) | Deploy to Railway/Render — **URL never changes** |

## Quick start from Cursor / terminal

### 1. Copy config template

```powershell
copy scripts\meta.env.example scripts\meta.env
```

Edit `scripts/meta.env` — fill in App ID, App Secret, tokens, callback URL.

### 2. Start API + tunnel (local dev)

```powershell
# Terminal 1
dotnet run --project src/backend/WhatsAppAI.Api

# Terminal 2
.\scripts\start-tunnel.ps1
```

Copy the `https://....loca.lt` URL into `meta.env`:

```
META_CALLBACK_URL=https://YOUR-TUNNEL.loca.lt/api/webhooks/whatsapp
```

### 3. Run one command — secrets + webhook

```powershell
.\scripts\meta-setup.ps1
```

No Meta webhook UI needed.

## Stop the token / URL loop

| Problem | Fix |
|---------|-----|
| URL keeps changing | **Deploy API to cloud** (Railway/Render) — fixed HTTPS URL |
| Token expires daily | Create **System User permanent token** in business.facebook.com |

## Phone numbers reminder

| Number | Role |
|--------|------|
| Your business number | **Business (From)** — customers message this |
| Your test numbers | **Personal** — add under Meta → To for testing only |

## Values cheat sheet

| Name | Where to find (one time) |
|------|--------------------------|
| App ID | App settings → Basic |
| App Secret | App settings → Basic |
| Phone Number ID | WhatsApp → API Setup → From |
| WABA ID | WhatsApp → API Setup |
| Access Token | API Setup → Generate (or System User token) |

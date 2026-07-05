# Deploy API to Render (admin stays local)

Only the **ASP.NET API** goes to Render. Angular admin runs on your PC. Webhook URL stays fixed.

## Architecture

```
WhatsApp (Meta)  →  https://whatsapp-ai-api.onrender.com  →  Supabase
Your PC admin     →  http://localhost:4200  →  Render API (CORS allowed)
```

## Deploy options

| Option | How you deploy | Best for |
|--------|----------------|----------|
| **A. Auto-deploy on push** (recommended) | `git push` or `.\scripts\deploy-api.ps1` | Easiest day-to-day |
| **B. Render Blueprint** | One-time setup from `render.yaml` | Reproducible config |
| **C. Manual redeploy** | Render Dashboard → **Manual Deploy** | No git push needed |
| **D. Render CLI** | `render deploy` | Scripting / CI later |

### Option A — Auto-deploy on push (recommended)

1. One-time: connect GitHub repo in Render (Blueprint or Web Service).
2. Enable **Auto-Deploy** for branch `master`.
3. Every code change:

```powershell
.\scripts\deploy-api.ps1 -Message "describe your change"
```

Or ask in Cursor: **"deploy api"** — commit + push triggers Render build (~3–8 min).

### Option B — Blueprint (first-time setup)

1. [render.com](https://render.com) → **New** → **Blueprint**
2. Connect repo `whatsapp-business-agent`
3. Render reads `render.yaml` and creates `whatsapp-ai-api`
4. Paste secrets when prompted (from your `appsettings.local.json`)
5. After deploy, copy URL: `https://whatsapp-ai-api.onrender.com`

### Option C — Manual redeploy

Render Dashboard → your service → **Manual Deploy** → Deploy latest commit.

Use when push succeeded but you want to retry without new commits.

### Option D — Render CLI

```powershell
# One-time: install + login
npm install -g render-cli
render login

# From repo root
render deploys create --service whatsapp-ai-api --confirm
```

## One-time Meta webhook (never change again)

| Field | Value |
|-------|--------|
| Callback URL | `https://YOUR-SERVICE.onrender.com/api/webhooks/whatsapp` |
| Verify token | Same as `WhatsApp__VerifyToken` in Render env |
| Subscribe | `messages` |

## Local admin → cloud API

After Render URL is known, update once:

`src/frontend/src/environments/environment.cloud-api.ts` → set `apiUrl` to your Render URL + `/api`.

Run admin against cloud API:

```powershell
cd src/frontend
npm run start:cloud
```

Default `npm start` still uses local API via proxy.

## Environment variables

Set in Render → **Environment** (never commit secrets). Names match `appsettings.local.json` with `__`:

- `ConnectionStrings__DefaultConnection`
- `AI__ApiKey`
- `WhatsApp__AccessToken`, `WhatsApp__PhoneNumberId`, etc.
- `Admin__Email`, `Admin__Password`
- `Jwt__Secret`
- `Cors__AllowedOrigins` = `http://localhost:4200,http://127.0.0.1:4200`

## Free tier tips

- **Sleep:** service sleeps after ~15 min idle. First WhatsApp reply may be slow.
- **Keep awake (optional):** [UptimeRobot](https://uptimerobot.com) ping `https://YOUR-SERVICE.onrender.com/health` every 5 minutes.
- **Logs:** Render Dashboard → Logs (webhook errors, AI failures).

## Verify deploy

```powershell
curl https://YOUR-SERVICE.onrender.com/health
```

Should return `"status": "healthy"` and `"database": "connected"`.

## Render + Supabase connection (if deploy fails on startup)

Render often **cannot** reach Supabase on the direct host `db.PROJECT_REF.supabase.co` (IPv6-only). Use the **Session pooler** instead:

1. Supabase Dashboard → **Project Settings** → **Database**
2. Scroll to **Connection pooling** → **Session mode**
3. Copy the URI or fields. For Render env var `ConnectionStrings__DefaultConnection`, use:

```
Host=aws-0-REGION.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.YOUR_PROJECT_REF;Password=YOUR_DB_PASSWORD;SSL Mode=Require;Trust Server Certificate=true
```

Replace `REGION` and password from your Supabase dashboard (region varies, e.g. `ap-south-1`).

**Important:** Pooler username is `postgres.PROJECT_REF`, **not** `postgres`.

Also check Supabase project is **Active** (not paused). Paused projects refuse connections.

After updating the env var in Render → **Manual Deploy** → Deploy latest commit.

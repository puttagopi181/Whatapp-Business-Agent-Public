# Push to the public repository

Public repo: [Whatapp-Business-Agent-Public](https://github.com/puttagopi181/Whatapp-Business-Agent-Public)

This workspace is sanitized for public sharing (placeholders only). **Never commit** `appsettings.local.json`, `scripts/meta.env`, or `scripts/razorpay.env`.

## One-time: add the public remote

From this repo root (private `origin` can stay as-is):

```powershell
git remote add public https://github.com/puttagopi181/Whatapp-Business-Agent-Public.git
```

If `public` already exists:

```powershell
git remote set-url public https://github.com/puttagopi181/Whatapp-Business-Agent-Public.git
```

Verify:

```powershell
git remote -v
```

## Before you push

1. Confirm no secrets are staged:

```powershell
git status
git diff --cached
```

2. Ensure these are **not** tracked (they should be gitignored):

   - `src/backend/WhatsAppAI.Api/appsettings.local.json`
   - `scripts/meta.env`
   - `scripts/razorpay.env`

3. Set your real values locally in `appsettings.local.json` (never push that file).

## Push your branch to public `main`

When ready on `feature/copilot-agent` (or your current branch):

```powershell
git add -A
git status   # review — no secret files
git commit -m "Your message"
git push -u public HEAD:main
```

To push a different branch name on the public repo:

```powershell
git push -u public feature/copilot-agent:main
```

## After push

1. On GitHub → **Whatapp-Business-Agent-Public** → confirm README and no secret files in the tree.
2. Set Render / Azure / Meta secrets in each provider’s dashboard — not in git.
3. For local admin UI against your deployed API, set `src/frontend/src/environments/environment.cloud-api.ts` to your Render URL (do not commit real URL if you prefer; use a local override).

## Optional: separate folder (public-only clone)

Use this if you want a **second directory** that only tracks the public repo (keeps your private `whatsapp-business-agent` repo unchanged).

```powershell
cd c:\Users\gopikrishna.putta\Videos\WhatsappAgent
git clone https://github.com/puttagopi181/Whatapp-Business-Agent-Public.git
cd Whatapp-Business-Agent-Public
```

Copy sanitized files from your private repo (excludes secrets and build output):

```powershell
$src = "..\whatsapp-business-agent"
$dest = "."
robocopy $src $dest /E /XD .git node_modules bin obj .angular dist .vs /XF appsettings.local.json meta.env razorpay.env *.user
```

Review before commit:

```powershell
git status
# Confirm appsettings.local.json, scripts\meta.env, scripts\razorpay.env are NOT listed
```

Then commit and push:

```powershell
git add -A
git commit -m "Initial public release: WhatsApp AI commerce platform"
git push origin main
```

Usually pushing from this repo via the `public` remote (above) is enough and avoids maintaining two folders.


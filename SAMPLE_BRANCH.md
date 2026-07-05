# Sample branch export (`master` snapshot)

This folder is a **sanitized public copy** of the private repo’s **`master`** branch (commit snapshot). It is meant for the public repo’s **`sample`** branch — a simpler baseline than `main` (which tracks `feature/copilot-agent`).

| Folder | Source branch | Public branch |
|--------|---------------|---------------|
| `Whatapp-Business-Agent-Public` | `feature/copilot-agent` | `main` |
| `Whatapp-Business-Agent-Public-sample-branch` | `master` | `sample` |

**No secrets** — placeholders only. Never copy `appsettings.local.json` or `scripts/*.env` here.

## Push (you run this)

```powershell
cd c:\Users\gopikrishna.putta\Videos\WhatsappAgent\Whatapp-Business-Agent-Public-sample-branch

git status
# Must NOT list appsettings.local.json, meta.env, razorpay.env

git add -A
git commit -m "Sample branch: sanitized master snapshot"
git push -u origin sample
```

## Refresh from private `master` later

From the private repo:

```powershell
cd c:\Users\gopikrishna.putta\Videos\WhatsappAgent\whatsapp-business-agent
git worktree add ..\whatsapp-master-worktree-temp master
robocopy ..\whatsapp-master-worktree-temp ..\Whatapp-Business-Agent-Public-sample-branch /E /XD .git node_modules bin obj .angular dist .vs /XF appsettings.local.json meta.env razorpay.env *.user
git worktree remove --force ..\whatsapp-master-worktree-temp
```

Then re-apply sanitization (passwords, Render URLs, Meta IDs) and commit in the sample folder.

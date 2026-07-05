# Supabase Setup for WhatsApp AI Commerce

## 1. Create a Supabase project (one-time)

1. Go to [https://supabase.com/dashboard](https://supabase.com/dashboard) and sign in
2. Click **New project**
3. Choose organization, name (e.g. `whatsapp-ai-commerce`), region, and set a **database password**
   - Save that password — you need it for the connection string
4. Wait until the project status is **Active** (~2 minutes)

## 2. Enable pgvector

In Supabase: **SQL Editor → New query**, paste and run:

```sql
CREATE EXTENSION IF NOT EXISTS vector;
```

Or run the script: `scripts/supabase-init.sql`

## 3. Get your connection details

**Project Settings → Database → Connection string → URI**

You will see something like:

```
postgresql://postgres:[YOUR-PASSWORD]@db.abcdefghijklmnop.supabase.co:5432/postgres
```

Note these values:

| Field | Example | Your app uses |
|-------|---------|---------------|
| Host | `db.abcdefghijklmnop.supabase.co` | `Host=...` |
| Port | `5432` | `Port=5432` |
| Database | `postgres` | `Database=postgres` |
| User | `postgres` | `Username=postgres` |
| Password | (your DB password) | User Secrets only |

**Important:** The database username is always `postgres`, not your Supabase login name.

## 4. Configure the API (do not commit passwords)

From `src/backend/WhatsAppAI.Api`:

```powershell
# Replace YOUR_PROJECT_REF with the id from your host (db.YOUR_PROJECT_REF.supabase.co)
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=db.YOUR_PROJECT_REF.supabase.co;Port=5432;Database=postgres;Username=postgres;Password=YOUR_DB_PASSWORD;SSL Mode=Require;Trust Server Certificate=true;Include Error Detail=true"
```

User secrets override `appsettings.Development.json` and are stored locally (not in git).

## 5. Run the API

```powershell
cd src/backend/WhatsAppAI.Api
dotnet run
```

On startup the app will:

- Apply EF Core migrations (create tables)
- Seed 18 sample gift products (Development only)

## 6. Verify

- `GET http://localhost:5098/health`
- `GET http://localhost:5098/api/debug/products`
- `POST http://localhost:5098/api/debug/search` with body `{ "query": "romantic", "maxPrice": 1000 }`

## Security

- Never commit database passwords to git
- Use **User Secrets** locally and environment variables in production
- Rotate your password if it was shared in chat or committed by mistake

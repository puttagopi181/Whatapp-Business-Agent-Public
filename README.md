# WhatsApp AI Commerce Platform

AI-powered gift shop on WhatsApp: customers chat naturally to search, view products, cart, and checkout; shop owners manage catalog, orders, and tracking in an Angular admin dashboard.

**Active branch:** `feature/copilot-agent` — Semantic Kernel **Copilot agent** (tool-calling LLM). No intent classifier or hybrid routing for normal chat.

## What it does

| Channel | Role |
|---------|------|
| **WhatsApp** | Customer-facing concierge — search, media, cart, checkout, order status |
| **Admin UI** | Products, categories, orders, conversations, agent activity, shop settings |
| **API** | Webhooks, queue worker, SK agent, RAG, payments, embeddings |

## Architecture

```text
Customer WhatsApp
        ↓
Meta WhatsApp Cloud API (webhook)
        ↓
ASP.NET Core API
        ↓
Message queue (async worker) ──→ MessageOrchestrator
        ↓
Semantic Kernel agent (AutoInvokeKernelFunctions)
        ↓
GiftShopKernelPlugin (~46 tools) + session state
        ↓
Azure OpenAI (chat + RAG)     PostgreSQL + pgvector (catalog + orders)
        ↓
Outbound: text, images, videos, interactive buttons
```

**Design principles**

- The **model chooses tools** from `[KernelFunction]` descriptions — not a separate intent router.
- **Session state** (cart, checkout phase, last search results, focused product) lives in the DB; tools read/write it.
- **RAG** personalizes search intros, captions, and replies — not template-only shopping responses.
- **No secrets in git** — use `appsettings.local.json` (gitignored) locally and Render env vars in production.

## Tech stack

| Layer | Stack |
|-------|--------|
| Backend | ASP.NET Core 9, Clean Architecture, EF Core, Semantic Kernel |
| AI | **Azure OpenAI only** (`gpt-5-mini` chat, `text-embedding-3-small` embeddings) |
| Database | PostgreSQL + pgvector (Supabase in production) |
| Media | Cloudinary (product images; normalized for WhatsApp delivery) |
| Payments | Razorpay (online) + COD |
| WhatsApp | Meta Cloud API |
| Frontend | Angular 17, Angular Material |
| Deploy | Docker on Render (`render.yaml`); admin UI runs locally |

## Project structure

```text
whatsapp-business-agent/
├── src/
│   ├── backend/
│   │   ├── WhatsAppAI.Api/           # Webhooks, controllers, Program.cs
│   │   ├── WhatsAppAI.Application/   # Orchestrator, formatters, options
│   │   ├── WhatsAppAI.Domain/
│   │   └── WhatsAppAI.Infrastructure/ # SK agent, plugin, RAG, search, WhatsApp client
│   └── frontend/                     # Angular admin dashboard
├── docs/                             # Setup, Azure, Render, WhatsApp, Copilot branch notes
├── scripts/                          # Meta setup, tunnels, SQL helpers (not committed secrets)
├── render.yaml                       # Render blueprint (secrets via dashboard)
├── Dockerfile
└── README.md
```

## Quick start

### Prerequisites

- .NET 9 SDK
- Node.js 18+
- PostgreSQL 15+ with `vector` extension (or Supabase)
- Azure OpenAI resource with chat + embedding deployments
- Meta WhatsApp Business app (Cloud API)

### Backend

```powershell
cd src/backend
dotnet restore
dotnet build

# Database migrations
dotnet ef database update --project WhatsAppAI.Infrastructure --startup-project WhatsAppAI.Api
```

**Local secrets** — copy and fill (never commit):

```powershell
copy src\backend\WhatsAppAI.Api\appsettings.local.example.json src\backend\WhatsAppAI.Api\appsettings.local.json
# Edit appsettings.local.json OR use user secrets — see docs/AZURE_OPENAI.md, docs/WHATSAPP_SETUP.md
```

```powershell
dotnet run --project src/backend/WhatsAppAI.Api
```

Health: `GET /health`  
Dev test (no WhatsApp): `POST /api/debug/message` with `{ "phoneNumber": "...", "message": "gift for my father" }`

### Admin UI

```powershell
cd src/frontend
npm install
npm run start          # local API proxy → http://localhost:5098/api
npm run start:cloud    # Render API → set URL in environment.cloud-api.ts
```

Open [http://localhost:4200](http://localhost:4200). Login uses `Admin:Email` / `Admin:Password` from API config (set strong values on Render).

## WhatsApp customer flow

1. Customer messages the business number.
2. Webhook enqueues the message (`WhatsApp:ProcessMessagesAsync=true` on Render for fast Meta 200).
3. Background worker runs the SK agent for that turn.
4. Agent calls tools as needed, e.g.:
   - `search_products` / `filter_by_occasion` — hybrid vector + keyword search
   - `show_product_media` — real image/video messages (not LLM-only claims)
   - `add_to_cart` → `start_checkout` → delivery → payment → order
   - `get_order_status` — status, **tracking ID**, admin comments
5. Orchestrator sends consolidated text, media, and context-aware quick-action buttons.

**Checkout-aware UX (Copilot-safe)**

- Dynamic buttons: hide empty-cart actions; show Checkout / Continue checkout when relevant.
- Single button sender (orchestrator) — no duplicate with welcome overview.
- `get_shop_overview` blocked mid-flow (active search / cart / checkout).
- Product Q&A uses one resolved item; media requests route to `show_product_media`.
- Search ranking boosts recipient/occasion fit; captions sanitize conflicting catalog tags.

## Configuration

| Setting | Local | Production |
|---------|-------|--------------|
| Secrets | `appsettings.local.json` (gitignored) | Render Environment |
| AI | `AI:ApiKey`, `AI:AzureOpenAI:*` | `AI__ApiKey`, `AI__AzureOpenAI__*` |
| WhatsApp | `WhatsApp:AccessToken`, `PhoneNumberId`, … | `WhatsApp__*` |
| DB | `ConnectionStrings:DefaultConnection` | `ConnectionStrings__DefaultConnection` |
| Admin / JWT | `Admin:*`, `Jwt:Secret` | `Admin__*`, `Jwt__Secret` |

See [docs/AZURE_OPENAI.md](docs/AZURE_OPENAI.md), [docs/WHATSAPP_SETUP.md](docs/WHATSAPP_SETUP.md), [docs/SUPABASE_SETUP.md](docs/SUPABASE_SETUP.md).

**Do not commit:** `appsettings.local.json`, `scripts/meta.env`, `scripts/razorpay.env`, or any file with live API keys.

## Deploy API to Render

Admin UI stays on your machine; only the API is deployed.

1. Connect repo in Render (or use `render.yaml` blueprint).
2. Branch: `feature/copilot-agent` (see `render.yaml`).
3. Set all `sync: false` secrets in the Render dashboard.
4. Webhook callback: `https://<your-service>.onrender.com/api/webhooks/whatsapp`
5. Keep `WhatsApp__ProcessMessagesAsync=true` for reliable Meta webhooks.

Details: [docs/DEPLOY_RENDER.md](docs/DEPLOY_RENDER.md)

## Admin features

- Products (CRUD, images, embeddings, bulk import)
- Categories
- Orders (status updates, tracking ID, customer notification comments)
- Conversations transcript
- Agent activity log
- Shop settings (delivery pincodes, contact, WhatsApp templates)

## Key backend components

| Component | Purpose |
|-----------|---------|
| `MessageOrchestrator` | Persist messages, run agent, send WhatsApp outbound |
| `WhatsAppKernelAgentService` | SK agent + system prompt |
| `GiftShopKernelPlugin` | All shopping tools |
| `ProductRagService` | RAG intros, captions, conversational replies |
| `ProductSearchService` | pgvector hybrid search + occasion/recipient re-ranking |
| `WhatsAppMessageBackgroundService` | Queue worker with stale reclaim + timeouts |
| `OrderNotificationService` | WhatsApp notifications on status / tracking changes |

## Documentation

| Doc | Topic |
|-----|--------|
| [docs/SETUP.md](docs/SETUP.md) | Full local setup |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Layering and data flow |
| [docs/AZURE_OPENAI.md](docs/AZURE_OPENAI.md) | Azure OpenAI + Render env |
| [docs/WHATSAPP_SETUP.md](docs/WHATSAPP_SETUP.md) | Meta webhook and tokens |
| [docs/DEPLOY_RENDER.md](docs/DEPLOY_RENDER.md) | Render deploy |
| [docs/COPILOT_AGENT_BRANCH.md](docs/COPILOT_AGENT_BRANCH.md) | Copilot branch notes |
| [docs/META_MINIMAL_UI.md](docs/META_MINIMAL_UI.md) | Minimal Meta UI setup |

## Security

- JWT for admin API
- Meta webhook signature validation (`WhatsApp:AppSecret`)
- Secrets in environment / user secrets only
- CORS limited to localhost admin origins (configure `Cors:AllowedOrigins` for production UI if hosted)

Rotate any credential that was shared outside Render env vars (tokens, DB passwords, Azure keys).

## Repository

**Public:** https://github.com/puttagopi181/Whatapp-Business-Agent-Public

Private development may use a separate origin; see [docs/PUSH_TO_PUBLIC_REPO.md](docs/PUSH_TO_PUBLIC_REPO.md).

## License

MIT

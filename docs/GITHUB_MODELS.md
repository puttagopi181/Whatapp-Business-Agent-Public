# GitHub Models Setup

Use [GitHub Models](https://github.com/marketplace/models) for free/low-cost embeddings and chat during development.

## 1. Create a GitHub Personal Access Token

1. Go to [GitHub Settings → Developer settings → Personal access tokens](https://github.com/settings/tokens)
2. Create a **fine-grained** or **classic** token
3. Required scope: **`models:read`**
4. Copy the token (`ghp_...` or `github_pat_...`)

## 2. Configure the API

Store the token in **user secrets** (recommended):

```powershell
cd src/backend/WhatsAppAI.Api
dotnet user-secrets set "AI:Provider" "GitHubModels"
dotnet user-secrets set "AI:ApiKey" "github_pat_YOUR_TOKEN_HERE"
```

`appsettings.Development.json` is already set to use GitHub Models by default.

## 3. Models used

| Purpose | Config key | Default value |
|---------|------------|---------------|
| Embeddings | `AI:EmbeddingModel` | `openai/text-embedding-3-small` |
| Chat (Phase 3) | `AI:Model` | `openai/gpt-4o-mini` |

GitHub Models uses `{publisher}/{model}` format (e.g. `openai/text-embedding-3-small`).

## 4. Generate embeddings

```powershell
dotnet run
```

On startup, embeddings are generated for products missing them.

Or manually:

```http
POST http://localhost:5098/api/debug/embeddings/regenerate
```

## 5. Test vector search

```http
POST http://localhost:5098/api/debug/search
{
  "query": "romantic gift for anniversary",
  "maxPrice": 1000,
  "limit": 5
}
```

Response should include `"searchMethod": "vector"`.

## Switch back to OpenAI

```powershell
dotnet user-secrets set "AI:Provider" "OpenAI"
dotnet user-secrets set "AI:ApiKey" "sk-your-openai-key"
```

Set `AI:EmbeddingModel` to `text-embedding-3-small` (no publisher prefix).

## API endpoint

Embeddings: `POST https://models.github.ai/inference/embeddings`

Docs: https://docs.github.com/en/rest/models/embeddings

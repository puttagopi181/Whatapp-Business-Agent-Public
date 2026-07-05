# Azure OpenAI Setup

The API uses **Azure OpenAI only** for chat (Semantic Kernel agent + RAG) and embeddings (pgvector search).

## 1. Azure portal

1. Create **Azure OpenAI** resource (e.g. in **East US 2**).
2. Deploy models in **Azure OpenAI Studio → Deployments**:
   - Chat: `gpt-5-mini` (or your chosen chat model)
   - Embeddings: `text-embedding-3-small`
3. Copy **Endpoint** and **KEY** from **Keys and Endpoint**.

Deployment names must match config (`ChatDeployment` / `EmbeddingDeployment`).

## 2. Local configuration (user secrets)

Do **not** commit API keys. From `src/backend/WhatsAppAI.Api`:

```powershell
dotnet user-secrets set "AI:ApiKey" "YOUR_AZURE_KEY"
dotnet user-secrets set "AI:Model" "gpt-5-mini"
dotnet user-secrets set "AI:EmbeddingModel" "text-embedding-3-small"
dotnet user-secrets set "AI:AzureOpenAI:Endpoint" "https://YOUR-RESOURCE.openai.azure.com/"
dotnet user-secrets set "AI:AzureOpenAI:ChatDeployment" "gpt-5-mini"
dotnet user-secrets set "AI:AzureOpenAI:EmbeddingDeployment" "text-embedding-3-small"
dotnet user-secrets set "AI:AzureOpenAI:ApiVersion" "2024-10-21"
```

If chat fails with an API version error, try `2025-01-01-preview` or the version shown in Azure OpenAI Studio.

## 3. Render environment variables

| Key | Example |
|-----|---------|
| `AI__ApiKey` | (secret) |
| `AI__Model` | `gpt-5-mini` |
| `AI__EmbeddingModel` | `text-embedding-3-small` |
| `AI__AzureOpenAI__Endpoint` | `https://YOUR-RESOURCE.openai.azure.com/` |
| `AI__AzureOpenAI__ChatDeployment` | `gpt-5-mini` |
| `AI__AzureOpenAI__EmbeddingDeployment` | `text-embedding-3-small` |
| `AI__AzureOpenAI__ApiVersion` | `2024-10-21` |

### Remove old GitHub env vars (Render dashboard)

`render.yaml` does **not** delete variables that were set earlier. After switching to Azure, open **Render → whatsapp-ai-api → Environment** and **delete** any of these if present:

- `AI__Provider`
- `AI__GitHubModels__BaseUrl`
- `AI__GitHubModels__ApiVersion`
- `AI__GitHubModels__OpenAiCompatibleEndpoint`

Also **replace** `AI__ApiKey` if it is still a `github_pat_…` token — use your Azure OpenAI key instead. Update `AI__Model` to `gpt-5-mini` and `AI__EmbeddingModel` to `text-embedding-3-small` (not `openai/gpt-4o-mini` / `openai/text-embedding-3-small`).

Redeploy after saving.

## 4. Verify

Development only:

```http
POST http://localhost:5098/api/debug/ai-ping
```

Expect `ok: true`, `directChatPreview: "pong"`, and `toolsInvoked` containing `get_shop_overview`.

Regenerate product embeddings after first setup:

```http
POST http://localhost:5098/api/debug/embeddings/regenerate
```

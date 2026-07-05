# WhatsApp AI Commerce Platform - Architecture Guide

## 🏗️ System Architecture Overview

```
┌─────────────────┐
│   WhatsApp      │
│    Customer     │
└────────┬────────┘
         │
         │ Messages via Meta API
         │
┌────────▼──────────────────────────────────────────┐
│  ASP.NET Core Web API (Clean Architecture)        │
├────────┬──────────────────────────────────────────┤
│ Api    │ Controllers / Routes / DTOs               │
├────────┼──────────────────────────────────────────┤
│ App    │ Services / Commands / Queries / DTOs      │
├────────┼──────────────────────────────────────────┤
│Domain  │ Entities / Interfaces / Enums            │
├────────┼──────────────────────────────────────────┤
│Infra   │ DbContext / Services / Repositories      │
└────────┼──────────────────────────────────────────┘
         │
    ┌────┴─────────────────────────────┐
    │                                   │
    ▼                                   ▼
┌─────────────────┐          ┌──────────────────┐
│   PostgreSQL    │          │ External APIs    │
│   + pgvector    │          ├──────────────────┤
│  (Embeddings)   │          │ • OpenAI         │
│  (Products)     │          │ • Cloudinary     │
│  (Orders)       │          │ • Razorpay       │
│  (Messages)     │          └──────────────────┘
└─────────────────┘

┌──────────────────────────────────┐
│   Angular Admin Dashboard         │
├──────────────────────────────────┤
│ • Product Management              │
│ • Order Tracking                  │
│ • Conversation Monitoring         │
│ • Analytics & Settings            │
└──────────────────────────────────┘
```

## 📦 Clean Architecture Layers

### 1. Domain Layer (WhatsAppAI.Domain)
**Responsibility**: Contains core business logic and entities.

**Key Files**:
- `Entities/`: Product, Order, Conversation, Payment, etc.
- `Interfaces/`: Repository, Service contracts

**No External Dependencies** - only C# standard library.

**Key Entities**:
```csharp
- BaseEntity (Id, TenantId, CreatedAt, UpdatedAt, IsDeleted)
- Product (with embedding float[] support)
- Order & OrderItem
- Conversation & ConversationMessage
- Payment
```

### 2. Application Layer (WhatsAppAI.Application)
**Responsibility**: Application services, use cases, and data transfer objects.

**Key Files**:
- `Services/`: Business logic orchestration
- `DTOs/`: Data contracts for API
- `Commands/`: Write operations (MediatR)
- `Queries/`: Read operations (MediatR)

**Dependencies**: Domain layer only (loose coupling).

**Key Patterns**:
- CQRS pattern with MediatR
- FluentValidation for input validation
- AutoMapper for entity-to-DTO mapping

### 3. Infrastructure Layer (WhatsAppAI.Infrastructure)
**Responsibility**: Data access, external services, implementations.

**Key Files**:
- `Data/ApplicationDbContext`: EF Core DbContext with pgvector configuration
- `Services/`: 
  - EmbeddingService (OpenAI)
  - ProductSearchService (pgvector queries)
  - WhatsAppService (Meta Cloud API)
  - PaymentService (Razorpay)

**Dependencies**: Domain, Application, external packages (EF Core, Npgsql, Semantic Kernel).

### 4. API Layer (WhatsAppAI.Api)
**Responsibility**: HTTP endpoints, request handling, dependency injection.

**Key Files**:
- `Controllers/`: REST API endpoints
- `Program.cs`: Dependency injection configuration
- `appsettings.json`: Configuration

**Dependencies**: All layers.

## 🔄 Data Flow Examples

### Example 1: Product Search

```
1. Customer sends WhatsApp message:
   "Show romantic gifts under 1000"

2. Webhook Endpoint receives message
   POST /api/webhooks/whatsapp

3. AI Extraction (Semantic Kernel)
   - Intent: Search products
   - Query: "romantic gifts"
   - Budget constraint: < 1000

4. Generate Query Embedding
   EmbeddingService.GenerateEmbeddingAsync("romantic gifts")

5. Semantic Search
   ProductSearchService.SearchByEmbeddingAsync(
     embedding, 
     maxPrice: 1000,
     limit: 5
   )

6. Query pgvector
   SELECT * FROM products 
   WHERE embedding <-> query_embedding
   ORDER BY similarity DESC
   LIMIT 5

7. Format Response
   WhatsAppService.SendImageAsync() for each product

8. Store Conversation
   Save to ConversationMessage table
```

### Example 2: Product Upload

```
1. Admin uploads product in Angular Dashboard

2. API Endpoint
   POST /api/v1/products

3. Image Upload
   Cloudinary stores image, returns URL

4. Save Product
   ProductService.AddProductAsync()

5. Generate Embedding
   EmbeddingService.GenerateProductEmbeddingAsync(product)

6. Store in Database
   EF Core saves with embedding vector

7. Response
   Return ProductDto to frontend
```

### Example 3: Order to Payment

```
1. Customer confirms order

2. Create Order
   OrderService.CreateOrderAsync()
   - Create Order entity
   - Create OrderItem entities
   - Calculate total

3. Create Payment
   PaymentService.CreatePaymentLinkAsync()
   - Razorpay API call
   - Get payment link

4. Send Payment Link
   WhatsAppService.SendMessageAsync()

5. Payment Webhook
   Razorpay notifies us of payment status

6. Update Order Status
   Order -> Paid -> Shipped -> Delivered
```

## 🗄️ Database Schema (pgvector Integration)

### Key Tables

**products**
```sql
CREATE TABLE products (
    id UUID PRIMARY KEY,
    tenant_id UUID,
    name TEXT NOT NULL,
    description TEXT,
    category TEXT,
    tags TEXT[],
    price NUMERIC(18,2),
    stock_quantity INT,
    image_url TEXT,
    embedding VECTOR(1536),  -- pgvector column
    is_active BOOLEAN,
    is_deleted BOOLEAN,
    created_at TIMESTAMP,
    updated_at TIMESTAMP,
    INDEX ON tenant_id,
    INDEX ON is_active
);

-- Similarity search query
SELECT * FROM products 
WHERE embedding <-> $1 < 0.3
ORDER BY embedding <-> $1
LIMIT 5;
```

**orders**
```sql
CREATE TABLE orders (
    id UUID PRIMARY KEY,
    tenant_id UUID,
    customer_phone_number TEXT,
    status TEXT,
    total_amount NUMERIC(18,2),
    payment_id UUID,
    created_at TIMESTAMP,
    INDEX ON tenant_id,
    INDEX ON status
);
```

## 🤖 AI Integration Architecture

### Semantic Kernel Pipeline

```
Customer Message
      ↓
[Text Preprocessing]
      ↓
[Intent Extraction] ← Semantic Kernel + GPT-4o-mini
      ↓
[Query Understanding]
      ↓
[Embedding Generation] ← text-embedding-3-small
      ↓
[Vector Search] ← pgvector similarity
      ↓
[Filter Results]
      ↓
[Response Formatting] ← Semantic Kernel
      ↓
WhatsApp Message
```

### Configuration

**Embedding Model**: OpenAI `text-embedding-3-small`
- **Dimensions**: 1536
- **Cost**: ~$0.02 per 1M tokens
- **Latency**: ~100-200ms

**LLM Model**: OpenAI `gpt-4o-mini`
- **For**: Intent extraction, response formatting
- **Cost**: Low cost model suitable for frequent calls
- **Latency**: ~500ms-1s

## 🔐 Multi-Tenancy Design

All tables include `tenant_id` for SaaS scalability:

```csharp
public abstract class BaseEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }  // <- Multi-tenant support
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public bool IsDeleted { get; set; }
}
```

**Query Filter** (Automatic tenant isolation):
```csharp
modelBuilder.Entity<Product>()
    .HasQueryFilter(e => e.TenantId == _tenantId);
```

## 🔄 Integration Points

### WhatsApp Cloud API

**Webhook**:
- Receive messages
- Validate signatures
- Send responses

**Send API**:
- Text messages
- Images
- Interactive buttons
- List messages

### Cloudinary

**Image Upload**:
- Admin uploads product image
- Cloudinary stores and returns URL
- URL stored in database

### Razorpay

**Payment Links**:
- Create payment link
- Customer completes payment
- Webhook confirmation
- Order status update

### OpenAI

**Embeddings**:
- Generate 1536-dimensional vectors
- Stored in pgvector
- Used for similarity search

**Chat Completion**:
- Intent extraction
- Response generation
- Conversation context

## 📊 Performance Considerations

### Vector Search Optimization

```sql
-- Create index for similarity search
CREATE INDEX ON products USING ivfflat (embedding vector_cosine_ops)
WITH (lists = 100);
```

### Caching Strategy

- Cache product embeddings (rarely change)
- Cache popular search queries
- Invalidate on product updates

### Rate Limiting

- WhatsApp API: Rate limits per phone number
- OpenAI: Token limits and throttling
- Razorpay: API rate limits

## 🧪 Testing Strategy

### Unit Tests

- Domain entities
- Service methods
- DTOs

### Integration Tests

- Database operations
- API endpoints
- External service mocking

### E2E Tests

- Customer journey
- Order creation
- Payment flow

## 🔐 Security Architecture

### Authentication

- JWT for admin dashboard
- API key validation for internal services

### Authorization

- Role-based access control (RBAC)
- Tenant-based isolation
- Resource-level permissions

### Data Protection

- Encryption at rest (production)
- TLS in transit
- Sensitive data in environment variables

### API Security

- Input validation
- SQL injection prevention (EF Core parameterized)
- XSS protection (Angular built-in)
- CORS configuration

## 📈 Scalability Patterns

### Horizontal Scaling

- Stateless API servers
- Load balancer for distribution
- Database read replicas

### Caching Layers

- Redis for session/cache (future)
- CDN for images (Cloudinary)
- Database query caching

### Async Processing

- Background jobs for embeddings (future)
- Webhook processing queues (future)
- Order processing workflows

## 🚀 Deployment Architecture

### Development

```
Local Machine
├── ASP.NET Core (localhost:5000)
├── Angular (localhost:4200)
├── PostgreSQL (localhost:5432)
└── ngrok (for webhooks)
```

### Production

```
Cloud Provider (Azure/AWS/GCP)
├── API Server (App Service/Lambda)
├── Static Hosting (Static Web Apps/S3)
├── Database (Managed PostgreSQL/RDS)
├── Storage (Cloudinary)
└── CDN (for frontend assets)
```

---

**Last Updated**: May 2026

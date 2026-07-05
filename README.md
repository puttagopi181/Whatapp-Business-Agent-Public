# WhatsApp AI Commerce Platform

A low-cost AI-powered commerce platform where customers interact entirely through WhatsApp and shop owners manage products through an Angular admin dashboard.

## 🎯 MVP Use Case
Gift shop commerce assistant with AI-powered product discovery and recommendations.

## 🏗️ Architecture

```
Customer WhatsApp
        ↓
Meta WhatsApp Cloud API
        ↓
ASP.NET Core API (Webhook)
        ↓
AI Orchestration Layer (Semantic Kernel)
        ↓
Embeddings + Vector Search
        ↓
PostgreSQL + pgvector
```

## 📚 Tech Stack

### Backend
- ASP.NET Core 9 Web API
- Clean Architecture (Api, Application, Domain, Infrastructure)
- Entity Framework Core
- PostgreSQL with pgvector
- Semantic Kernel
- OpenAI/GitHub Models

### Frontend
- Angular (Latest)
- Angular Material
- Reactive Forms
- Standalone Components

### Infrastructure
- Supabase PostgreSQL
- Cloudinary (Image Storage)
- Razorpay (Payments)
- Meta WhatsApp Cloud API

## 📂 Project Structure

```
whatsapp-ai-commerce/
├── src/
│   ├── backend/              # ASP.NET Core API
│   │   ├── WhatsAppAI.Api/
│   │   ├── WhatsAppAI.Application/
│   │   ├── WhatsAppAI.Domain/
│   │   └── WhatsAppAI.Infrastructure/
│   └── frontend/             # Angular Admin Dashboard
│       ├── src/
│       ├── public/
│       └── angular.json
├── docs/
├── .github/
│   └── copilot-instructions.md
└── README.md
```

## 🚀 Getting Started

### Prerequisites
- .NET 9 SDK
- Node.js 18+
- PostgreSQL 15+
- Git

### Backend Setup
```bash
cd src/backend
dotnet restore
dotnet build
dotnet ef database update
```

### Frontend Setup
```bash
cd src/frontend
npm install
ng serve
```

## 🔄 Development Workflow

### Phase 1: WhatsApp Integration
- Webhook receive/send messages
- Meta webhook verification

### Phase 2: Product Management
- CRUD operations
- Image uploads to Cloudinary
- Embedding generation

### Phase 3: Search & Discovery
- Vector embeddings with pgvector
- Semantic search implementation
- Hybrid search (vector + metadata filtering)

### Phase 4: AI Conversation Layer
- Semantic Kernel orchestration
- Intent extraction
- Conversational responses

### Phase 5: Orders & Payments
- Order creation workflow
- Razorpay payment links
- Payment webhooks

### Phase 6: Admin Dashboard
- Product management
- Order tracking
- Analytics

## 🔐 Security
- JWT authentication for admin dashboard
- Webhook signature validation
- API key management (environment variables)
- Rate limiting
- Role-based authorization

## 📱 Customer Journey
1. Customer sends WhatsApp message
2. Webhook receives and processes
3. AI extracts intent and generates embedding
4. Semantic search retrieves matching products
5. Images sent via WhatsApp
6. Customer confirms order
7. Payment link generated
8. Order confirmation sent

## 🌐 Multi-Tenant Architecture
All entities support tenant_id for SaaS capability:
- Products
- Orders
- Conversations
- Payments
- Users

## 📊 Key Database Entities

### Products Table
```sql
CREATE TABLE products (
    id UUID PRIMARY KEY,
    tenant_id UUID,
    name TEXT NOT NULL,
    description TEXT,
    category TEXT,
    tags TEXT[],
    price NUMERIC,
    stock_quantity INT,
    image_url TEXT,
    embedding VECTOR(1536),
    is_active BOOLEAN DEFAULT TRUE,
    created_at TIMESTAMP,
    updated_at TIMESTAMP
);
```

## 🎓 AI Principles

### AI Should Handle
- Understanding customer intent
- Extracting search criteria
- Formatting conversational responses
- Multilingual support

### AI Should NOT Handle
- Direct database modifications
- Order creation
- Pricing calculations
- Inventory updates

## 📝 Logging & Monitoring
Log all:
- Webhook payloads (incoming/outgoing)
- AI requests and responses
- Embedding generation
- Vector search timings
- Payment events

## 🚀 Future Enhancements (V2+)
- Customer memory and personalization
- Recommendation engine
- Repeat orders
- Multilingual support
- Voice note ordering
- Marketing campaigns
- Autonomous agents

## 📖 Documentation
See [docs/](docs/) for detailed guides on:
- Setup instructions
- API documentation
- Database schema
- Deployment guide

## 🤝 Contributing
1. Clone the repository
2. Create a feature branch
3. Make changes
4. Commit with clear messages
5. Push and create pull request

## 📄 License
MIT

## 🔗 Repository
**Public (`main`):** https://github.com/puttagopi181/Whatapp-Business-Agent-Public  
**Public (`sample`, from `master`):** same repo, `sample` branch

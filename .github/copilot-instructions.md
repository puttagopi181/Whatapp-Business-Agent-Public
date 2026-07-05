# WhatsApp AI Commerce Platform - Development Guide

## Project Overview
Build a low-cost AI-powered commerce platform where customers interact through WhatsApp and shop owners manage products through an Angular admin dashboard.

### Tech Stack
- **Backend**: ASP.NET Core 9 Web API (Clean Architecture)
- **Frontend**: Angular with Material Design
- **Database**: PostgreSQL with pgvector
- **AI**: Semantic Kernel with OpenAI/GitHub Models
- **Storage**: Cloudinary
- **Payments**: Razorpay

## Architecture Principles
1. **Clean Architecture**: Api, Application, Domain, Infrastructure projects
2. **AI Constraints**: AI for understanding, conversation, recommendations only
3. **Deterministic Logic**: Business logic (pricing, inventory, orders) in backend services
4. **Hybrid Search**: Vector similarity + metadata filtering + price/stock filtering
5. **Multi-tenant**: All entities support tenant_id for SaaS capability

## Development Checklist

- [ ] Backend Project Structure
  - [ ] Create solution with Clean Architecture projects
  - [ ] Install Semantic Kernel, EF Core, pgvector packages
  - [ ] Set up database context and migrations
  
- [ ] Frontend Project Structure
  - [ ] Generate Angular project with Material
  - [ ] Create standalone components
  - [ ] Set up reactive forms and services

- [ ] WhatsApp Integration
  - [ ] Webhook receive endpoint (GET/POST /api/webhooks/whatsapp)
  - [ ] Meta webhook verification
  - [ ] Message processing pipeline

- [ ] Embeddings & Search
  - [ ] pgvector database schema
  - [ ] Embedding generation service
  - [ ] Semantic search implementation

- [ ] Product Management
  - [ ] CRUD endpoints
  - [ ] Image upload to Cloudinary
  - [ ] Embedding regeneration on updates

- [ ] Orders & Payments
  - [ ] Order creation workflow
  - [ ] Razorpay payment link generation
  - [ ] Payment webhook handling

- [ ] Admin Dashboard
  - [ ] Product management pages
  - [ ] Order tracking
  - [ ] Analytics dashboard

## Key Service Structure (Backend)
```
Application/Services/
├── WhatsAppService
├── EmbeddingService
├── ProductSearchService
├── ProductService
├── OrderService
├── PaymentService
└── AIConversationService
```

## Important Patterns
- Async/await throughout
- Repository pattern for data access
- DTOs for API contracts
- Structured logging (Serilog recommended)
- API versioning from start

## Local Development
- Use ngrok for WhatsApp webhook testing
- PostgreSQL with pgvector extension locally
- Cloudinary account for image storage
- Razorpay test API keys

## Git Workflow
Push to: https://github.com/puttagopi181/Whatapp-Business-Agent-Public (branch: `sample`)

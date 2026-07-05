# WhatsApp AI Commerce Platform - Setup Guide

## 📋 Project Overview

This is a complete implementation of a WhatsApp AI Commerce Platform built with:

- **Backend**: ASP.NET Core 9 Web API with Clean Architecture
- **Frontend**: Angular 17+ with Material Design
- **Database**: PostgreSQL with pgvector for semantic search
- **AI**: Semantic Kernel with OpenAI integration
- **Payments**: Razorpay integration
- **Images**: Cloudinary storage

## 🚀 Quick Start

### Prerequisites

- .NET 9 SDK
- Node.js 18+
- PostgreSQL 15+ (with pgvector extension)
- Git

### Backend Setup

```bash
cd src/backend

# Restore NuGet packages
dotnet restore

# Build the solution
dotnet build

# Create database (after configuring connection string)
dotnet ef database update

# Run the API
dotnet run --project WhatsAppAI.Api
```

**Backend runs on**: `http://localhost:5000`

### Frontend Setup

```bash
cd src/frontend

# Install dependencies
npm install

# Start development server
npm start

# Navigate to: http://localhost:4200
```

## 🛠️ Configuration

### 1. Environment Variables

Copy `.env.example` to `.env` and update values:

```bash
cp .env.example .env
```

Update these in `.env`:
- OpenAI API key
- WhatsApp credentials (Business Account ID, Phone Number ID, Access Token)
- Cloudinary credentials
- Razorpay credentials
- JWT secret

### 2. Database Configuration

**PostgreSQL Setup** (Local Development):

```bash
# Create database
createdb whatsapp_ai_commerce_dev

# Enable pgvector extension
psql -d whatsapp_ai_commerce_dev -c "CREATE EXTENSION IF NOT EXISTS vector"
```

**Connection String** in `appsettings.Development.json`:
```
Host=localhost;Port=5432;Database=whatsapp_ai_commerce_dev;Username=postgres;Password=postgres
```

### 3. WhatsApp Integration

Update `appsettings.json` with Meta WhatsApp Cloud API credentials:
- Business Account ID
- Phone Number ID
- Access Token
- Verify Token (for webhook validation)

### 4. Local Webhook Testing with ngrok

For WhatsApp webhook testing:

```bash
# Install ngrok
# https://ngrok.com/download

# Start ngrok tunnel
ngrok http 5000

# Use ngrok URL as webhook in Meta Business Manager:
# https://your-ngrok-url/api/webhooks/whatsapp
```

## 📁 Project Structure

```
whatsapp-ai-commerce/
├── src/
│   ├── backend/
│   │   ├── WhatsAppAI.Domain/           # Domain entities & interfaces
│   │   ├── WhatsAppAI.Application/      # Application services & DTOs
│   │   ├── WhatsAppAI.Infrastructure/   # Data access & external services
│   │   └── WhatsAppAI.Api/              # Web API controllers
│   └── frontend/
│       ├── src/
│       │   ├── app/
│       │   │   ├── core/                # Services, guards, interceptors
│       │   │   ├── features/            # Feature modules
│       │   │   └── shared/              # Shared components & pipes
│       │   └── environments/            # Environment configs
│       ├── angular.json
│       └── package.json
├── docs/                                # Documentation
├── .github/
│   └── copilot-instructions.md         # AI development guide
├── README.md
└── .gitignore
```

## 🔑 API Endpoints

### Products

- `GET /api/v1/products` - List all products
- `POST /api/v1/products` - Create product
- `GET /api/v1/products/{id}` - Get product details
- `PUT /api/v1/products/{id}` - Update product
- `DELETE /api/v1/products/{id}` - Delete product

### Orders

- `GET /api/v1/orders` - List orders
- `POST /api/v1/orders` - Create order
- `GET /api/v1/orders/{id}` - Get order details
- `PUT /api/v1/orders/{id}/status` - Update order status

### Search

- `POST /api/v1/search` - Semantic product search

### WhatsApp Webhooks

- `GET /api/webhooks/whatsapp` - Webhook verification
- `POST /api/webhooks/whatsapp` - Handle incoming messages

## 📊 Database Schema

Key entities already set up:

- **Products**: Product catalog with vector embeddings
- **Orders**: Order management with status tracking
- **OrderItems**: Line items for orders
- **Conversations**: WhatsApp message history
- **Payments**: Payment tracking

All entities support:
- Multi-tenant isolation (`tenant_id`)
- Soft delete (`is_deleted` flag)
- Timestamps (`created_at`, `updated_at`)

## 🤖 AI Integration

### Semantic Kernel Setup

The platform uses Microsoft Semantic Kernel for:
- Intent extraction from customer messages
- Conversational response generation
- Product recommendations
- Multilingual support

### Embeddings

Products are vectorized using OpenAI's `text-embedding-3-small`:
- Dimension: 1536
- Generated from: product name + description + category + tags
- Stored in PostgreSQL using pgvector

## 🔐 Security

### JWT Authentication

Admin dashboard uses JWT tokens. Update the JWT secret in configuration.

### Webhook Signature Validation

WhatsApp webhooks are validated using Meta's verification token.

### API Key Management

Store all sensitive credentials in environment variables:
- Never commit `.env` file
- Use `.env.example` as template

## 📱 Frontend Components

### Dashboard
- Overview of key metrics
- Recent orders
- Popular products

### Products Management
- Product grid/list view
- Add/Edit/Delete products
- Image upload
- Stock management

### Orders
- Order list with filters
- Order details
- Status tracking
- Payment information

### Conversations
- Customer chat history
- AI response logs
- Failed query tracking

### Settings
- WhatsApp configuration
- Payment settings
- API key management

## 🧪 Testing

### Backend Unit Tests

```bash
cd src/backend
dotnet test
```

### Frontend Unit Tests

```bash
cd src/frontend
npm test
```

### API Testing with cURL

```bash
# Test WhatsApp webhook
curl -X GET "http://localhost:5000/api/webhooks/whatsapp?hub.mode=subscribe&hub.verify_token=your-token&hub.challenge=test"
```

## 🚀 Deployment

### Backend Deployment

Recommended platforms:
- Azure App Service
- Render
- Railway

### Frontend Deployment

Recommended platforms:
- Azure Static Web Apps
- Vercel
- Netlify

### Database Deployment

Recommended:
- Supabase PostgreSQL
- AWS RDS
- Azure Database for PostgreSQL

## 📝 Development Workflow

1. **Create feature branch**: `git checkout -b feature/your-feature`
2. **Make changes**: Update backend and/or frontend
3. **Test locally**: Run tests and verify manually
4. **Commit changes**: `git commit -am "Add your feature"`
5. **Push to repository**: `git push origin feature/your-feature`
6. **Create pull request**: GitHub PR for review

## 🐛 Common Issues

### Database Connection Error
- Verify PostgreSQL is running
- Check connection string in `appsettings.json`
- Ensure pgvector extension is installed

### WhatsApp Webhook Not Triggering
- Verify ngrok tunnel is running
- Check webhook URL in Meta Business Manager
- Verify verify token matches configuration

### Angular Build Error
- Clear node_modules: `rm -rf node_modules`
- Reinstall: `npm install`
- Clear Angular cache: `ng cache clean`

## 📚 Additional Resources

- [ASP.NET Core Documentation](https://docs.microsoft.com/en-us/aspnet/core/)
- [Angular Documentation](https://angular.io/docs)
- [Semantic Kernel Docs](https://learn.microsoft.com/en-us/semantic-kernel/)
- [pgvector Documentation](https://github.com/pgvector/pgvector)
- [Meta WhatsApp API](https://developers.facebook.com/docs/whatsapp/cloud-api/get-started)

## 🤝 Contributing

1. Fork the repository
2. Create your feature branch
3. Commit your changes
4. Push to the branch
5. Create a pull request

## 📄 License

MIT License

## 🔗 Repository

[GitHub Repository](https://github.com/puttagopi181/Whatapp-Business-Agent-Public)

## 📧 Support

For issues and questions, please open an issue on GitHub.

---

**Last Updated**: May 2026

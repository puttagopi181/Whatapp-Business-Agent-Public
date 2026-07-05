# API-only image for Render (admin UI runs locally).
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY src/backend/WhatsAppAI.sln ./
COPY src/backend/WhatsAppAI.Api/WhatsAppAI.Api.csproj WhatsAppAI.Api/
COPY src/backend/WhatsAppAI.Application/WhatsAppAI.Application.csproj WhatsAppAI.Application/
COPY src/backend/WhatsAppAI.Domain/WhatsAppAI.Domain.csproj WhatsAppAI.Domain/
COPY src/backend/WhatsAppAI.Infrastructure/WhatsAppAI.Infrastructure.csproj WhatsAppAI.Infrastructure/

RUN dotnet restore WhatsAppAI.sln

COPY src/backend/ ./
RUN dotnet publish WhatsAppAI.Api/WhatsAppAI.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://0.0.0.0:10000
EXPOSE 10000

ENTRYPOINT ["dotnet", "WhatsAppAI.Api.dll"]

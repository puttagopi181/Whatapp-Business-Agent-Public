using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using WhatsAppAI.Api.Middleware;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure;
using WhatsAppAI.Infrastructure.AI;
using WhatsAppAI.Infrastructure.Auth;
using WhatsAppAI.Infrastructure.Data;
using WhatsAppAI.Infrastructure.Data.Seed;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Local secrets file (gitignored). Copy appsettings.local.example.json → appsettings.local.json
    builder.Configuration.AddJsonFile("appsettings.local.json", optional: true, reloadOnChange: true);

    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console());

    builder.Services.AddControllers();
    builder.Services.Configure<HostOptions>(options =>
    {
        // Queue worker errors must not stop the whole API (admin UI, webhooks, login).
        options.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore;
    });
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new() { Title = "WhatsApp AI Commerce API", Version = "v1" });
    });

    builder.Services.AddInfrastructure(builder.Configuration);

    var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = jwtOptions.Issuer,
                ValidAudience = jwtOptions.Audience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Secret)),
                RoleClaimType = System.Security.Claims.ClaimTypes.Role
            };
        });
    builder.Services.AddAuthorization();

    builder.Services.AddCors(options =>
    {
        var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
        if (allowedOrigins is null || allowedOrigins.Length == 0)
        {
            var rawOrigins = builder.Configuration["Cors:AllowedOrigins"];
            allowedOrigins = string.IsNullOrWhiteSpace(rawOrigins)
                ? ["http://localhost:4200", "http://127.0.0.1:4200"]
                : rawOrigins.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        options.AddPolicy("AdminCors", policy =>
        {
            policy.WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
        });
    });

    var app = builder.Build();

    app.UseSerilogRequestLogging();
    app.UseMiddleware<ExceptionHandlingMiddleware>();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.UseCors("AdminCors");

    app.UseAuthentication();
    app.UseAuthorization();
    app.UseHttpsRedirection();
    app.MapControllers();

    app.MapGet("/health", async (ApplicationDbContext dbContext, CancellationToken cancellationToken) =>
    {
        var canConnect = await dbContext.Database.CanConnectAsync(cancellationToken);

        if (!canConnect)
        {
            return Results.Problem(
                title: "Database unavailable",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        try
        {
            // Ensures schema matches the model (e.g. SessionContextSince column exists).
            _ = await dbContext.Conversations.AsNoTracking().CountAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            return Results.Problem(
                title: "Database schema mismatch",
                detail: ex.Message,
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return Results.Ok(new
        {
            status = "healthy",
            database = "connected",
            timestamp = DateTime.UtcNow
        });
    })
    .WithName("HealthCheck")
    .WithOpenApi();

    await InitializeDatabaseAsync(app);

    Log.Information("WhatsApp AI Commerce API starting");
    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

static async Task InitializeDatabaseAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("DatabaseInitialization");

    var context = services.GetRequiredService<ApplicationDbContext>();
    var configuration = services.GetRequiredService<IConfiguration>();
    var connectionString = configuration.GetConnectionString("DefaultConnection");
    var hostHint = TryGetConnectionHost(connectionString);
    const int maxAttempts = 6;

    for (var attempt = 1; attempt <= maxAttempts; attempt++)
    {
        try
        {
            await context.Database.MigrateAsync();
            logger.LogInformation("Database migrations applied.");

            if (app.Environment.IsDevelopment())
            {
                await CatalogSeeder.TryResetCatalogOnceAsync(
                    context, configuration, app.Environment.ContentRootPath, logger);
                await DataSeeder.SeedAsync(context, configuration, logger);
                await CategorySeeder.SeedAsync(context, configuration, logger);
            }

            return;
        }
        catch (Exception ex) when (attempt < maxAttempts)
        {
            logger.LogWarning(
                ex,
                "Database connect/migrate attempt {Attempt}/{MaxAttempts} failed for host {Host}. Retrying in 10s...",
                attempt,
                maxAttempts,
                hostHint);
            await Task.Delay(TimeSpan.FromSeconds(10));
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Database initialization failed for host {Host}. " +
                "From Render, use Supabase Session pooler (IPv4): Settings → Database → Connection pooling. " +
                "Username must be postgres.PROJECT_REF, not postgres alone.",
                hostHint);
            throw;
        }
    }
}

static string TryGetConnectionHost(string? connectionString)
{
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        return "(not configured)";
    }

    var parts = connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    foreach (var part in parts)
    {
        if (part.StartsWith("Host=", StringComparison.OrdinalIgnoreCase))
        {
            return part["Host=".Length..];
        }
    }

    return "(unknown)";
}

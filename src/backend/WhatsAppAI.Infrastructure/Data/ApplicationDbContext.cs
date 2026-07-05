using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Pgvector;
using WhatsAppAI.Domain.Entities;

namespace WhatsAppAI.Infrastructure.Data;

/// <summary>
/// Database context for WhatsApp AI Commerce Platform
/// </summary>
public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
    {
    }

    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<OrderStatusUpdate> OrderStatusUpdates => Set<OrderStatusUpdate>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ConversationMessage> ConversationMessages => Set<ConversationMessage>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<ShopSettings> ShopSettings => Set<ShopSettings>();
    public DbSet<ProcessedWhatsAppMessage> ProcessedWhatsAppMessages => Set<ProcessedWhatsAppMessage>();
    public DbSet<AgentInteractionLog> AgentInteractionLogs => Set<AgentInteractionLog>();
    public DbSet<QueuedWhatsAppMessage> QueuedWhatsAppMessages => Set<QueuedWhatsAppMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasPostgresExtension("vector");

        // Configure Product entity with vector support
        modelBuilder.Entity<Product>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(500);
            entity.Property(e => e.Description).IsRequired();
            entity.Property(e => e.Category).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Brand).HasMaxLength(200);
            entity.Property(e => e.Version).HasMaxLength(100);
            entity.Property(e => e.Sku).HasMaxLength(100);
            entity.Property(e => e.Material).HasMaxLength(200);
            entity.Property(e => e.Color).HasMaxLength(100);
            entity.Property(e => e.Price).HasPrecision(18, 2);
            entity.Property(e => e.ListPrice).HasPrecision(18, 2);
            entity.Property(e => e.DiscountPercent).HasPrecision(5, 2);
            entity.Property(e => e.LengthCm).HasPrecision(10, 2);
            entity.Property(e => e.WidthCm).HasPrecision(10, 2);
            entity.Property(e => e.HeightCm).HasPrecision(10, 2);
            entity.Property(e => e.WeightGrams).HasPrecision(10, 2);
            entity.Property(e => e.Tags).HasConversion(
                v => string.Join(",", v),
                v => v.Split(",", StringSplitOptions.RemoveEmptyEntries).ToList()
            ).Metadata.SetValueComparer(new ValueComparer<List<string>>(
                (left, right) => (left == null && right == null) || (left != null && right != null && left.SequenceEqual(right)),
                v => v == null ? 0 : v.Aggregate(0, (hash, value) => HashCode.Combine(hash, value.GetHashCode())),
                v => v == null ? null! : v.ToList()));
            entity.Property(e => e.ImageUrls).HasConversion(
                v => string.Join("|", v),
                v => v.Split("|", StringSplitOptions.RemoveEmptyEntries).ToList()
            ).Metadata.SetValueComparer(new ValueComparer<List<string>>(
                (left, right) => (left == null && right == null) || (left != null && right != null && left.SequenceEqual(right)),
                v => v == null ? 0 : v.Aggregate(0, (hash, value) => HashCode.Combine(hash, value.GetHashCode())),
                v => v == null ? null! : v.ToList()));
            entity.Property(e => e.VideoUrls).HasConversion(
                v => string.Join("|", v),
                v => v.Split("|", StringSplitOptions.RemoveEmptyEntries).ToList()
            ).Metadata.SetValueComparer(new ValueComparer<List<string>>(
                (left, right) => (left == null && right == null) || (left != null && right != null && left.SequenceEqual(right)),
                v => v == null ? 0 : v.Aggregate(0, (hash, value) => HashCode.Combine(hash, value.GetHashCode())),
                v => v == null ? null! : v.ToList()));
            // pgvector column for embeddings
            entity.Property(e => e.Embedding)
                .HasConversion(
                    v => v == null ? null : new Vector(v),
                    v => v == null ? null : v.ToArray())
                .HasColumnType("vector(1536)")
                .IsRequired(false)
                .Metadata.SetValueComparer(new ValueComparer<float[]>(
                    (left, right) =>
                        (left == null && right == null)
                        || (left != null && right != null && left.SequenceEqual(right)),
                    v => v == null ? 0 : v.Aggregate(0, (hash, value) => HashCode.Combine(hash, value.GetHashCode())),
                    v => v == null ? null! : v.ToArray()));
            entity.HasIndex(e => e.TenantId);
            entity.HasIndex(e => e.IsActive);
            entity.HasIndex(e => new { e.TenantId, e.Sku }).IsUnique();
            entity.HasOne(e => e.ProductCategory)
                .WithMany()
                .HasForeignKey(e => e.CategoryId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ProductCategory>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            entity.HasIndex(e => e.TenantId);
            entity.HasIndex(e => new { e.TenantId, e.Name }).IsUnique();
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.CustomerPhoneNumber).IsRequired();
            entity.Property(e => e.RecipientName).HasMaxLength(200);
            entity.Property(e => e.DeliveryContactPhone).HasMaxLength(15);
            entity.Property(e => e.TrackingId).HasMaxLength(100);
            entity.Property(e => e.TotalAmount).HasPrecision(18, 2);
            entity.HasMany(e => e.Items)
                .WithOne(oi => oi.Order)
                .HasForeignKey(oi => oi.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.StatusUpdates)
                .WithOne(u => u.Order)
                .HasForeignKey(u => u.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.TenantId);
            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.CustomerPhoneNumber);
            entity.HasIndex(e => e.ConversationId);
            entity.HasIndex(e => e.DeliveryContactPhone);
        });

        modelBuilder.Entity<OrderStatusUpdate>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.PreviousStatus).IsRequired().HasMaxLength(50);
            entity.Property(e => e.NewStatus).IsRequired().HasMaxLength(50);
            entity.Property(e => e.TrackingId).HasMaxLength(100);
            entity.HasIndex(e => e.OrderId);
            entity.HasIndex(e => e.CreatedAt);
        });

        modelBuilder.Entity<ShopSettings>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ShopAddress).HasColumnType("text");
            entity.Property(e => e.ShopPhone).HasMaxLength(20);
            entity.HasIndex(e => e.TenantId).IsUnique();
        });

        modelBuilder.Entity<ProcessedWhatsAppMessage>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.MessageId).IsRequired();
            entity.HasIndex(e => e.MessageId).IsUnique();
        });

        // Configure OrderItem entity
        modelBuilder.Entity<OrderItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.UnitPrice).HasPrecision(18, 2);
            entity.Property(e => e.TotalPrice).HasPrecision(18, 2);
            entity.HasOne(e => e.Product)
                .WithMany()
                .HasForeignKey("ProductId")
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => e.TenantId);
        });

        // Configure Conversation entity
        modelBuilder.Entity<Conversation>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.CustomerPhoneNumber).IsRequired();
            entity.Property(e => e.SessionState).HasColumnType("jsonb");
            entity.HasMany(e => e.Messages)
                .WithOne(m => m.Conversation)
                .HasForeignKey(m => m.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.TenantId);
            entity.HasIndex(e => e.CustomerPhoneNumber);
        });

        // Configure ConversationMessage entity
        modelBuilder.Entity<ConversationMessage>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Content).IsRequired();
            entity.Property(e => e.SenderPhoneNumber).IsRequired();
            entity.HasIndex(e => e.TenantId);
        });

        // Configure Payment entity
        modelBuilder.Entity<Payment>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Amount).HasPrecision(18, 2);
            entity.HasOne(e => e.Order)
                .WithMany()
                .HasForeignKey("OrderId")
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => e.TenantId);
            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.ExternalPaymentId);
        });

        // Configure soft delete query filter
        modelBuilder.Entity<Product>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<ProductCategory>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<Order>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<OrderItem>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<OrderStatusUpdate>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<Conversation>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<ConversationMessage>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<Payment>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<ShopSettings>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<ProcessedWhatsAppMessage>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<AgentInteractionLog>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.CreatedAt);
            entity.HasIndex(e => e.CustomerPhoneNumber);
        });
        modelBuilder.Entity<AgentInteractionLog>().HasQueryFilter(e => !e.IsDeleted);

        modelBuilder.Entity<QueuedWhatsAppMessage>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.CustomerPhoneNumber).IsRequired();
            entity.Property(e => e.MessageText).IsRequired();
            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.CreatedAt);
            entity.HasIndex(e => e.WhatsAppMessageId).IsUnique();
        });
        modelBuilder.Entity<QueuedWhatsAppMessage>().HasQueryFilter(e => !e.IsDeleted);
    }
}

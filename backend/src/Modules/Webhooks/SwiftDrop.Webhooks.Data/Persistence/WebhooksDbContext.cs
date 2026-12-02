using Microsoft.EntityFrameworkCore;
using SwiftDrop.Webhooks.Data.Entities;

namespace SwiftDrop.Webhooks.Data.Persistence;

public sealed class WebhooksDbContext(DbContextOptions<WebhooksDbContext> options) : DbContext(options)
{
    public DbSet<WebhookEndpoint> WebhookEndpoints => Set<WebhookEndpoint>();
    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (Database.IsNpgsql())
            modelBuilder.HasDefaultSchema("webhooks");

        modelBuilder.Entity<WebhookEndpoint>(e =>
        {
            e.ToTable("webhook_endpoints");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.MerchantId).IsUnique();
            e.Property(x => x.Url).HasMaxLength(1000);
            e.Property(x => x.SigningSecret).IsRequired().HasMaxLength(200);
        });

        modelBuilder.Entity<WebhookDelivery>(e =>
        {
            e.ToTable("webhook_deliveries");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.EventId, x.MerchantId }).IsUnique();
            e.HasIndex(x => new { x.MerchantId, x.CreatedAtUtc });
            e.HasIndex(x => new { x.MerchantId, x.ParcelId, x.CreatedAtUtc });
            e.HasIndex(x => new { x.Status, x.NextRetryAtUtc });
            e.Property(x => x.TrackingNumber).HasMaxLength(64);
            e.Property(x => x.EventType).IsRequired().HasMaxLength(100);
            e.Property(x => x.PreviousStatus).HasMaxLength(64);
            e.Property(x => x.NewStatus).HasMaxLength(64);
            e.Property(x => x.TargetUrl).IsRequired().HasMaxLength(1000);
            e.Property(x => x.PayloadJson).IsRequired();
            e.Property(x => x.SignatureHeader).IsRequired().HasMaxLength(200);
            e.Property(x => x.Status).IsRequired().HasMaxLength(32);
            e.Property(x => x.ResponseBody).HasMaxLength(1000);
            e.Property(x => x.ErrorMessage).HasMaxLength(500);
        });
    }
}

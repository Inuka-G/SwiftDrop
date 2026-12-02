using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SwiftDrop.SharedKernel.Persistence;
using SwiftDrop.Webhooks.Data.Persistence;
using SwiftDrop.Webhooks.Data.Repositories;

namespace SwiftDrop.Webhooks.Data;

public static class WebhooksDataExtensions
{
    public static IServiceCollection AddWebhooksData(this IServiceCollection services, IConfiguration config)
    {
        services.AddModuleDbContext<WebhooksDbContext>(config, "Webhooks");
        services.AddScoped<IWebhookRepository, WebhookRepository>();
        return services;
    }

    public static async Task InitializeWebhooksDataAsync(this IServiceProvider sp)
    {
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WebhooksDbContext>();
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlRawAsync("CREATE SCHEMA IF NOT EXISTS webhooks;");
        }
        await db.Database.EnsureCreatedAsync();
    }
}

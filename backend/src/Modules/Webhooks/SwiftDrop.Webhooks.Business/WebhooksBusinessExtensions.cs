using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SwiftDrop.Parcels.Contracts.Events;
using SwiftDrop.SharedKernel.Messaging;
using SwiftDrop.Webhooks.Business.Handlers;
using SwiftDrop.Webhooks.Business.Services;
using SwiftDrop.Webhooks.Business.Workers;
using SwiftDrop.Webhooks.Data;

namespace SwiftDrop.Webhooks.Business;

public static class WebhooksBusinessExtensions
{
    public static IServiceCollection AddWebhooksBusiness(this IServiceCollection services, IConfiguration config)
    {
        services.AddWebhooksData(config);
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddHttpClient("Webhooks", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(10);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("SwiftDrop-Webhooks/1.0");
        });

        services.AddScoped<IWebhookService, WebhookService>();
        services.AddScoped<IIntegrationEventHandler<ParcelStatusChanged>, ParcelStatusWebhookHandler>();
        services.AddScoped<IIntegrationEventHandler<ParcelStatusChangedIntegrationEvent>, ParcelStatusChangedWebhookHandler>();

        services.AddEventConsumer<ParcelStatusChanged, ParcelStatusWebhookHandler>("q.webhooks");
        services.AddEventConsumer<ParcelStatusChangedIntegrationEvent, ParcelStatusChangedWebhookHandler>(
            "q.webhooks.parcel-status",
            ParcelEventRoutingKeys.StatusChanged);

        services.AddHostedService<WebhookRetryWorker>();
        return services;
    }
}

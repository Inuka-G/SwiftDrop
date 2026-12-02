using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SwiftDrop.Merchants.Contracts;
using SwiftDrop.Parcels.Contracts;
using SwiftDrop.Parcels.Contracts.Dtos;
using SwiftDrop.Parcels.Contracts.Events;
using SwiftDrop.SharedKernel.Exceptions;
using SwiftDrop.Webhooks.Business.Services;
using SwiftDrop.Webhooks.Contracts;
using SwiftDrop.Webhooks.Data.Entities;
using SwiftDrop.Webhooks.Data.Repositories;
using Xunit;

namespace SwiftDrop.Webhooks.UnitTests;

public sealed class WebhookServiceTests
{
    private readonly Mock<IWebhookRepository> _repository = new();
    private readonly Mock<IMerchantAccess> _merchantAccess = new();
    private readonly Mock<IMerchantOrderQueries> _merchantOrders = new();
    private readonly Mock<IHttpClientFactory> _httpClientFactory = new();
    private readonly DateTimeOffset _now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private WebhookService CreateService(HttpMessageHandler? handler = null)
    {
        var client = handler is null
            ? new HttpClient(new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK))))
            : new HttpClient(handler);

        _httpClientFactory.Setup(f => f.CreateClient("Webhooks")).Returns(client);

        return new WebhookService(
            _repository.Object,
            _merchantAccess.Object,
            _merchantOrders.Object,
            _httpClientFactory.Object,
            new FixedTimeProvider(_now),
            NullLogger<WebhookService>.Instance);
    }

    [Fact]
    public void WebhookSignature_ComputeSignature_ShouldBeDeterministicAndPrefixed()
    {
        var secret = WebhookSignature.GenerateSecret();
        secret.Should().StartWith("whsec_");

        var sig1 = WebhookSignature.ComputeSignature(secret, 1700000000, "{\"ok\":true}");
        var sig2 = WebhookSignature.ComputeSignature(secret, 1700000000, "{\"ok\":true}");
        var sigDifferent = WebhookSignature.ComputeSignature(secret, 1700000001, "{\"ok\":true}");

        sig1.Should().StartWith("sha256=");
        sig1.Should().Be(sig2);
        sig1.Should().NotBe(sigDifferent);
        WebhookSignature.MaskSecret(secret).Should().StartWith("whsec_");
    }

    [Fact]
    public async Task DispatchStatusChangedAsync_ShouldSignAndDeliverWebhook_WhenEndpointIsActive()
    {
        var merchantId = Guid.NewGuid();
        var parcelId = Guid.NewGuid();
        var endpoint = new WebhookEndpoint(merchantId, "https://merchant.example/hook", "whsec_testsecret1234", true, _now.UtcDateTime);

        _repository.Setup(r => r.ExistsDeliveryForEventAsync(It.IsAny<Guid>(), merchantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _repository.Setup(r => r.GetEndpointByMerchantIdAsync(merchantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(endpoint);

        WebhookDelivery? addedDelivery = null;
        _repository.Setup(r => r.AddDeliveryAsync(It.IsAny<WebhookDelivery>(), It.IsAny<CancellationToken>()))
            .Callback<WebhookDelivery, CancellationToken>((d, _) => addedDelivery = d)
            .Returns(Task.CompletedTask);

        string? capturedSignature = null;
        string? capturedEventHeader = null;
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(async (req, ct) =>
        {
            capturedSignature = req.Headers.GetValues("X-SwiftDrop-Signature").SingleOrDefault();
            capturedEventHeader = req.Headers.GetValues("X-SwiftDrop-Event").SingleOrDefault();
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"received\":true}", Encoding.UTF8, "application/json")
            };
        });

        var service = CreateService(handler);
        var evt = new ParcelStatusChangedIntegrationEvent(
            Guid.NewGuid(),
            parcelId,
            "SD-261201-ABC123",
            null,
            Guid.NewGuid(),
            "Created",
            "PickedUp",
            null,
            _now.UtcDateTime,
            merchantId);

        await service.DispatchStatusChangedAsync(evt);

        addedDelivery.Should().NotBeNull();
        addedDelivery!.Status.Should().Be(WebhookDeliveryStatuses.Delivered);
        addedDelivery.HttpStatusCode.Should().Be(200);
        addedDelivery.AttemptCount.Should().Be(1);
        addedDelivery.ParcelId.Should().Be(parcelId);
        addedDelivery.TrackingNumber.Should().Be("SD-261201-ABC123");
        addedDelivery.PreviousStatus.Should().Be("Created");
        addedDelivery.NewStatus.Should().Be("PickedUp");

        capturedEventHeader.Should().Be("parcel.status_changed");
        capturedSignature.Should().StartWith("sha256=");
        capturedBody.Should().Contain("SD-261201-ABC123");
        capturedSignature.Should().Be(WebhookSignature.ComputeSignature("whsec_testsecret1234", _now.ToUnixTimeSeconds(), capturedBody!));
    }

    [Fact]
    public async Task DispatchStatusChangedAsync_ShouldScheduleRetry_WhenEndpointReturns500()
    {
        var merchantId = Guid.NewGuid();
        var endpoint = new WebhookEndpoint(merchantId, "https://merchant.example/hook", "whsec_testsecret1234", true, _now.UtcDateTime);

        _repository.Setup(r => r.ExistsDeliveryForEventAsync(It.IsAny<Guid>(), merchantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _repository.Setup(r => r.GetEndpointByMerchantIdAsync(merchantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(endpoint);

        WebhookDelivery? addedDelivery = null;
        _repository.Setup(r => r.AddDeliveryAsync(It.IsAny<WebhookDelivery>(), It.IsAny<CancellationToken>()))
            .Callback<WebhookDelivery, CancellationToken>((d, _) => addedDelivery = d)
            .Returns(Task.CompletedTask);

        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("downstream error")
            }));

        var service = CreateService(handler);
        var evt = new ParcelStatusChangedIntegrationEvent(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SD-261201-ERR001",
            null,
            null,
            "PickedUp",
            "InTransit",
            null,
            _now.UtcDateTime,
            merchantId);

        await service.DispatchStatusChangedAsync(evt);

        addedDelivery.Should().NotBeNull();
        addedDelivery!.Status.Should().Be(WebhookDeliveryStatuses.Retrying);
        addedDelivery.AttemptCount.Should().Be(1);
        addedDelivery.HttpStatusCode.Should().Be(500);
        addedDelivery.NextRetryAtUtc.Should().Be(_now.UtcDateTime.AddSeconds(5));
        addedDelivery.ErrorMessage.Should().Contain("500");
    }

    [Fact]
    public async Task DispatchStatusChangedAsync_ShouldIgnoreNonMerchantOrDuplicateEvents()
    {
        var service = CreateService();

        var customerEvent = new ParcelStatusChangedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), "SD-1", Guid.NewGuid(), null, "Created", "PickedUp", null, _now.UtcDateTime, null);
        await service.DispatchStatusChangedAsync(customerEvent);

        var merchantId = Guid.NewGuid();
        var duplicateEvent = customerEvent with { MerchantId = merchantId };
        _repository.Setup(r => r.ExistsDeliveryForEventAsync(duplicateEvent.EventId, merchantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await service.DispatchStatusChangedAsync(duplicateEvent);

        _repository.Verify(r => r.AddDeliveryAsync(It.IsAny<WebhookDelivery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendTestWebhookAsync_ShouldScopeToOrderAndRecordDelivery_WhenParcelIdProvided()
    {
        var merchantId = Guid.NewGuid();
        var parcelId = Guid.NewGuid();
        var endpoint = new WebhookEndpoint(merchantId, "https://merchant.example/hook", "whsec_testsecret1234", true, _now.UtcDateTime);

        _repository.Setup(r => r.GetEndpointByMerchantIdAsync(merchantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(endpoint);
        _merchantOrders.Setup(o => o.GetMerchantOrderAsync(merchantId, parcelId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MerchantOrderDto(parcelId, "SD-261201-ORDER9", "Nimali", "+94711112222", "Kandy", "InTransit", 450m, _now.UtcDateTime));

        var service = CreateService();
        var result = await service.SendTestWebhookAsync(merchantId, parcelId);

        result.EventType.Should().Be("webhook.test");
        result.ParcelId.Should().Be(parcelId);
        result.TrackingNumber.Should().Be("SD-261201-ORDER9");
        result.NewStatus.Should().Be("InTransit");
        result.Status.Should().Be(WebhookDeliveryStatuses.Delivered);
    }

    [Fact]
    public async Task RetryDeliveryAsync_ShouldThrowNotFound_WhenDeliveryBelongsToAnotherMerchant()
    {
        var deliveryId = Guid.NewGuid();
        var otherMerchantId = Guid.NewGuid();
        var delivery = new WebhookDelivery(
            otherMerchantId, null, Guid.NewGuid(), Guid.NewGuid(), "SD-OTHER",
            "parcel.status_changed", "Created", "PickedUp", "https://other.example/hook", "{}", "sha256=abc", 4, _now.UtcDateTime);

        _repository.Setup(r => r.GetDeliveryByIdAsync(deliveryId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(delivery);

        var service = CreateService();
        var act = () => service.RetryDeliveryAsync(Guid.NewGuid(), deliveryId);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    private sealed class FixedTimeProvider(DateTimeOffset fixedUtcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => fixedUtcNow;
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            responder(request, cancellationToken);
    }
}

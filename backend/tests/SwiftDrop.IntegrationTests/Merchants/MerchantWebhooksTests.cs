using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SwiftDrop.IntegrationTests.Auth;
using SwiftDrop.Merchants.Business.Dtos;
using SwiftDrop.Merchants.Business.Services;
using SwiftDrop.Parcels.Contracts.Dtos;
using SwiftDrop.Parcels.Contracts.Events;
using SwiftDrop.Pricing.Data.Persistence;
using SwiftDrop.SharedKernel.Messaging;
using SwiftDrop.Webhooks.Business.Services;
using SwiftDrop.Webhooks.Contracts;

namespace SwiftDrop.IntegrationTests.Merchants;

[Collection(ApiCollection.Name)]
public sealed class MerchantWebhooksTests(SwiftDropApiFactory factory)
{
    private readonly HttpClient client = factory.CreateClient();

    [Fact]
    public async Task Merchant_order_history_and_signed_webhook_delivery_log_work_end_to_end()
    {
        // 1. Sign up an isolated merchant user, register & approve their merchant profile
        var (merchantToken, merchantId) = await CreateApprovedBrowserMerchantAsync("Webhook Store");

        // 2. Start a loopback HTTP receiver that initially returns 500, then 200
        await using var receiver = new LoopbackWebhookReceiver();
        receiver.NextStatusCode = 500;

        // 3. Configure webhook endpoint as the logged-in merchant
        using var upsertReq = new HttpRequestMessage(HttpMethod.Put, "/api/v1/webhooks/endpoint")
        {
            Content = JsonContent.Create(new UpsertWebhookEndpointRequest(receiver.Url, IsActive: true))
        };
        upsertReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", merchantToken);
        using var upsertRes = await client.SendAsync(upsertReq);
        upsertRes.EnsureSuccessStatusCode();
        var endpoint = (await upsertRes.Content.ReadFromJsonAsync<WebhookEndpointDto>())!;
        Assert.Equal(receiver.Url, endpoint.Url);
        Assert.True(endpoint.IsActive);
        Assert.StartsWith("whsec_", endpoint.SigningSecret);

        // 4. Create an order from the Merchant Portal endpoint
        Guid zoneId;
        using (var scope = factory.Services.CreateScope())
        {
            var pricing = scope.ServiceProvider.GetRequiredService<PricingDbContext>();
            zoneId = await pricing.Zones.Where(z => z.ZoneName == "Colombo").Select(z => z.Id).SingleAsync();
        }

        using var orderReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/merchant/orders/portal")
        {
            Content = JsonContent.Create(new CreateParcelRequest(
                zoneId,
                "10 Station Rd, Colombo",
                "Webhook Store",
                "+94771234567",
                "22 Lake Rd, Kandy",
                "Kasun Jayawardena",
                "+94719876543",
                1.5m,
                "Small",
                "COD"))
        };
        orderReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", merchantToken);
        using var orderRes = await client.SendAsync(orderReq);
        Assert.Equal(HttpStatusCode.Created, orderRes.StatusCode);
        var createdOrder = (await orderRes.Content.ReadFromJsonAsync<ParcelCreatedResponse>())!;

        // 5. Verify order detail & status transition history for this specific order
        using var detailRes = await client.GetWithTokenAsync($"/api/v1/merchant/orders/{createdOrder.ParcelId}", merchantToken);
        detailRes.EnsureSuccessStatusCode();
        var orderDetail = (await detailRes.Content.ReadFromJsonAsync<MerchantOrderDto>())!;
        Assert.Equal("Created", orderDetail.Status);

        using var historyRes = await client.GetWithTokenAsync($"/api/v1/merchant/orders/{createdOrder.ParcelId}/history", merchantToken);
        historyRes.EnsureSuccessStatusCode();
        var history = (await historyRes.Content.ReadFromJsonAsync<IReadOnlyList<StatusHistoryEntryDto>>())!;
        var firstHistory = Assert.Single(history);
        Assert.Equal("Created", firstHistory.ToStatus);

        // 6. Dispatch a status change webhook event through the registered integration event handler
        //    (verifies the exact handler pipeline invoked by RabbitMQ q.webhooks.parcel-status)
        using (var scope = factory.Services.CreateScope())
        {
            var webhookHandler = scope.ServiceProvider
                .GetServices<IIntegrationEventHandler<ParcelStatusChangedIntegrationEvent>>()
                .Single(h => h.GetType().Name == "ParcelStatusChangedWebhookHandler");
            await webhookHandler.HandleAsync(new ParcelStatusChangedIntegrationEvent(
                Guid.NewGuid(),
                createdOrder.ParcelId,
                createdOrder.TrackingNumber,
                null,
                Guid.NewGuid(),
                "Created",
                "PickedUp",
                null,
                DateTime.UtcNow,
                merchantId), CancellationToken.None);
        }

        // 7. Inspect the Delivery Log for that specific order -> verify Retrying / HTTP 500
        using var logRes1 = await client.GetWithTokenAsync(
            $"/api/v1/webhooks/orders/{createdOrder.ParcelId}/deliveries", merchantToken);
        logRes1.EnsureSuccessStatusCode();
        var page1 = (await logRes1.Content.ReadFromJsonAsync<WebhookDeliveriesPage>())!;
        var failedAttempt = Assert.Single(page1.Items);
        Assert.Equal(WebhookDeliveryStatuses.Retrying, failedAttempt.Status);
        Assert.Equal(500, failedAttempt.HttpStatusCode);
        Assert.Equal(1, failedAttempt.AttemptCount);
        Assert.Equal("Created", failedAttempt.PreviousStatus);
        Assert.Equal("PickedUp", failedAttempt.NewStatus);

        // 8. Switch receiver to 200 OK and manually retry -> verify Delivered + HMAC signature!
        receiver.NextStatusCode = 200;
        using var retryReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/webhooks/deliveries/{failedAttempt.Id}/retry");
        retryReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", merchantToken);
        using var retryRes = await client.SendAsync(retryReq);
        retryRes.EnsureSuccessStatusCode();
        var retried = (await retryRes.Content.ReadFromJsonAsync<WebhookDeliveryDto>())!;
        Assert.Equal(WebhookDeliveryStatuses.Delivered, retried.Status);
        Assert.Equal(200, retried.HttpStatusCode);
        Assert.Equal(2, retried.AttemptCount);

        Assert.True(receiver.Requests.Count >= 2);
        var lastCallback = receiver.Requests.Last();
        Assert.Equal("parcel.status_changed", lastCallback.Headers["x-swiftdrop-event"]);
        var expectedSignature = WebhookSignature.ComputeSignature(
            endpoint.SigningSecret!,
            long.Parse(lastCallback.Headers["x-swiftdrop-timestamp"]),
            lastCallback.Body);
        Assert.Equal(expectedSignature, lastCallback.Headers["x-swiftdrop-signature"]);

        // 9. Another merchant cannot view this order's history or retry this webhook delivery
        var (otherMerchantToken, _) = await CreateApprovedBrowserMerchantAsync("Other Store");
        using var foreignOrderHistory = await client.GetWithTokenAsync(
            $"/api/v1/merchant/orders/{createdOrder.ParcelId}/history", otherMerchantToken);
        Assert.Equal(HttpStatusCode.NotFound, foreignOrderHistory.StatusCode);

        using var foreignRetryReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/webhooks/deliveries/{failedAttempt.Id}/retry");
        foreignRetryReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", otherMerchantToken);
        using var foreignRetry = await client.SendAsync(foreignRetryReq);
        Assert.Equal(HttpStatusCode.NotFound, foreignRetry.StatusCode);
    }

    private async Task<(string Token, Guid MerchantId)> CreateApprovedBrowserMerchantAsync(string name)
    {
        var email = $"merchant-{Guid.NewGuid():N}@swiftdrop.test";
        using var signupRes = await client.PostAsJsonAsync("/api/v1/auth/signup", new
        {
            fullName = name,
            email,
            password = "Password123!",
            phoneNumber = "+94771234567"
        });
        signupRes.EnsureSuccessStatusCode();
        var signupJson = await signupRes.Content.ReadFromJsonAsync<JsonElement>();
        var token = signupJson.GetProperty("accessToken").GetString()!;

        using var registerReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/merchants/register")
        {
            Content = JsonContent.Create(new RegisterMerchantCommand(name, $"BR-{Guid.NewGuid():N}"[..12], null))
        };
        registerReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var registerRes = await client.SendAsync(registerReq);
        registerRes.EnsureSuccessStatusCode();
        var profile = (await registerRes.Content.ReadFromJsonAsync<MerchantDto>())!;

        using var scope = factory.Services.CreateScope();
        var merchants = scope.ServiceProvider.GetRequiredService<IMerchantService>();
        await merchants.ApproveAsync(profile.Id, Guid.NewGuid());
        return (token, profile.Id);
    }

    private sealed class LoopbackWebhookReceiver : IAsyncDisposable
    {
        private readonly TcpListener listener;
        private readonly CancellationTokenSource cts = new();
        private readonly Task acceptLoop;

        public LoopbackWebhookReceiver()
        {
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            Url = $"http://127.0.0.1:{port}/webhook";
            acceptLoop = Task.Run(() => AcceptAsync(cts.Token));
        }

        public string Url { get; }
        public int NextStatusCode { get; set; } = 200;
        public ConcurrentQueue<CapturedRequest> Requests { get; } = new();

        private async Task AcceptAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    using var tcp = await listener.AcceptTcpClientAsync(ct);
                    await using var stream = tcp.GetStream();
                    var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    var buffer = new byte[8192];
                    var sb = new StringBuilder();

                    while (true)
                    {
                        var read = await stream.ReadAsync(buffer, ct);
                        if (read == 0) break;
                        sb.Append(Encoding.UTF8.GetString(buffer, 0, read));
                        var raw = sb.ToString();
                        var headerEnd = raw.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                        if (headerEnd < 0) continue;

                        var headerText = raw[..headerEnd];
                        foreach (var line in headerText.Split("\r\n").Skip(1))
                        {
                            var sep = line.IndexOf(':');
                            if (sep > 0)
                                headers[line[..sep].Trim()] = line[(sep + 1)..].Trim();
                        }

                        var contentLength = headers.TryGetValue("Content-Length", out var lenVal) && int.TryParse(lenVal, out var len)
                            ? len
                            : 0;
                        var bodyStartBytes = Encoding.UTF8.GetByteCount(raw[..(headerEnd + 4)]);
                        var currentRawBytes = Encoding.UTF8.GetBytes(raw);
                        var bodyBytes = new MemoryStream();
                        if (currentRawBytes.Length > bodyStartBytes)
                            bodyBytes.Write(currentRawBytes, bodyStartBytes, currentRawBytes.Length - bodyStartBytes);

                        while (bodyBytes.Length < contentLength)
                        {
                            var more = await stream.ReadAsync(buffer, ct);
                            if (more == 0) break;
                            bodyBytes.Write(buffer, 0, more);
                        }

                        var body = Encoding.UTF8.GetString(bodyBytes.ToArray());
                        Requests.Enqueue(new CapturedRequest(headers, body));
                        break;
                    }

                    var statusLine = NextStatusCode == 200 ? "200 OK" : $"{NextStatusCode} Error";
                    var responseBytes = Encoding.UTF8.GetBytes(
                        $"HTTP/1.1 {statusLine}\r\nContent-Type: application/json\r\nContent-Length: 11\r\nConnection: close\r\n\r\n{{\"ok\":true}}");
                    await stream.WriteAsync(responseBytes, ct);
                    await stream.FlushAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    // Ignore transient test socket errors
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            cts.Cancel();
            listener.Stop();
            try { await acceptLoop; } catch { /* ignore */ }
            cts.Dispose();
        }
    }

    private sealed record CapturedRequest(Dictionary<string, string> Headers, string Body);
}

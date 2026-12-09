using System.Net;
using System.Text.Json;
using PayCore.Domain.Modules.Payments.Acceptance;

namespace PayCore.Api.Tests;

public sealed class PaymentsControllerTests
{
    [Fact]
    public async Task CreateReturnsAcceptedThenReplayAndConflict()
    {
        using PaymentApiFactory factory = new();
        using HttpClient client = factory.CreateClient();
        Guid merchantId = Guid.NewGuid();

        using HttpRequestMessage createRequest = CreateRequest(merchantId, "idem-payment-http-001", 1250);
        using HttpResponseMessage created = await client.SendAsync(createRequest);
        using JsonDocument createdBody = await JsonDocument.ParseAsync(await created.Content.ReadAsStreamAsync());
        Guid paymentId = createdBody.RootElement.GetProperty("id").GetGuid();

        using HttpRequestMessage replayRequest = CreateRequest(merchantId, "idem-payment-http-001", 1250);
        using HttpResponseMessage replay = await client.SendAsync(replayRequest);
        using HttpRequestMessage conflictRequest = CreateRequest(merchantId, "idem-payment-http-001", 1251);
        using HttpResponseMessage conflict = await client.SendAsync(conflictRequest);

        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal("true", replay.Headers.GetValues("Idempotency-Replayed").Single());
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal($"/v1/payments/{paymentId}", created.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task GetPaymentIsMerchantScopedAndRequiresAuthentication()
    {
        using PaymentApiFactory factory = new();
        using HttpClient client = factory.CreateClient();
        Guid ownerId = Guid.NewGuid();
        using HttpRequestMessage createRequest = CreateRequest(ownerId, "idem-payment-http-002", 2500);
        using HttpResponseMessage created = await client.SendAsync(createRequest);
        using JsonDocument body = await JsonDocument.ParseAsync(await created.Content.ReadAsStreamAsync());
        Guid paymentId = body.RootElement.GetProperty("id").GetGuid();

        using HttpRequestMessage ownerRead = new(HttpMethod.Get, $"/v1/payments/{paymentId}");
        ownerRead.Headers.Add("X-Test-Merchant-Id", ownerId.ToString());
        using HttpResponseMessage ownerResponse = await client.SendAsync(ownerRead);
        using HttpResponseMessage unauthenticated = await client.GetAsync($"/v1/payments/{paymentId}");
        using HttpRequestMessage otherMerchantRead = new(HttpMethod.Get, $"/v1/payments/{paymentId}");
        otherMerchantRead.Headers.Add("X-Test-Merchant-Id", Guid.NewGuid().ToString());
        using HttpResponseMessage otherMerchantResponse = await client.SendAsync(otherMerchantRead);

        Assert.Equal(HttpStatusCode.OK, ownerResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherMerchantResponse.StatusCode);
    }

    [Fact]
    public async Task CreateRejectsInvalidBody()
    {
        using PaymentApiFactory factory = new();
        using HttpClient client = factory.CreateClient();
        using HttpRequestMessage request = CreateRequest(Guid.NewGuid(), "idem-payment-http-003", 0);

        using HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateRejectsMissingIdempotencyKeyHeader()
    {
        using PaymentApiFactory factory = new();
        using HttpClient client = factory.CreateClient();
        using HttpRequestMessage request = CreateRequest(Guid.NewGuid(), "idem-payment-http-004", 1250);
        _ = request.Headers.Remove("Idempotency-Key");

        using HttpResponseMessage response = await client.SendAsync(request);
        using JsonDocument body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Idempotency-Key header is required.", body.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task ListTraversesPagesWithoutDuplicatesAndScopesToMerchant()
    {
        using PaymentApiFactory factory = new();
        using HttpClient client = factory.CreateClient();
        Guid merchantId = Guid.NewGuid();
        Guid otherMerchantId = Guid.NewGuid();
        DateTimeOffset now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        Payment[] ownPayments = [.. Enumerable.Range(0, 5)
            .Select(index => Payment.Create(
                merchantId,
                Money.Create(100 + index, "EGP"),
                SandboxPaymentTokens.Approved,
                now.AddMinutes(index)))];
        Payment[] otherPayments = [.. Enumerable.Range(0, 3)
            .Select(index => Payment.Create(
                otherMerchantId,
                Money.Create(200 + index, "EGP"),
                SandboxPaymentTokens.Approved,
                now.AddMinutes(index + 10)))];
        factory.PaymentRepository.AddPayments([.. ownPayments, .. otherPayments]);

        List<Guid> returnedPaymentIds = [];
        string? cursor = null;
        bool hasMore;
        do
        {
            string path = cursor is null
                ? "/v1/payments?limit=2"
                : $"/v1/payments?limit=2&cursor={cursor}";
            using HttpRequestMessage request = new(HttpMethod.Get, path);
            request.Headers.Add("X-Test-Merchant-Id", merchantId.ToString());
            using HttpResponseMessage response = await client.SendAsync(request);
            using JsonDocument body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            foreach (JsonElement item in body.RootElement.GetProperty("items").EnumerateArray())
            {
                returnedPaymentIds.Add(item.GetProperty("id").GetGuid());
                Assert.Equal(merchantId, item.GetProperty("merchantId").GetGuid());
            }

            hasMore = body.RootElement.GetProperty("hasMore").GetBoolean();
            cursor = body.RootElement.GetProperty("nextCursor").ValueKind == JsonValueKind.String
                ? body.RootElement.GetProperty("nextCursor").GetString()
                : null;
        }
        while (hasMore);

        Assert.Equal(5, returnedPaymentIds.Count);
        Assert.Equal(5, returnedPaymentIds.Distinct().Count());
        Assert.All(ownPayments, payment => Assert.Contains(payment.Id, returnedPaymentIds));
    }

    private static HttpRequestMessage CreateRequest(Guid merchantId, string idempotencyKey, long amountMinor)
    {
        HttpRequestMessage request = new(HttpMethod.Post, "/v1/payments")
        {
            Content = JsonContent.Create(new
            {
                amountMinor,
                currency = "EGP",
                paymentToken = "tok_sandbox_approved"
            })
        };
        request.Headers.Add("X-Test-Merchant-Id", merchantId.ToString());
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        return request;
    }
}

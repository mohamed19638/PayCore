using System.Net;
using System.Text;

namespace PayCore.Api.Tests;

public sealed class ApiKeysControllerTests
{
    [Fact]
    public async Task RevokeRejectsNullRequestBody()
    {
        using PaymentApiFactory factory = new();
        using HttpClient client = factory.CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Post, "/v1/api-keys/revoke")
        {
            Content = new StringContent("null", Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Test-Merchant-Id", Guid.NewGuid().ToString());

        using HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}

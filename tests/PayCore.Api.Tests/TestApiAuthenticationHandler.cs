using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace PayCore.Api.Tests;

public sealed class TestApiAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "PaymentApiTest";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? merchantId = Request.Headers["X-Test-Merchant-Id"].FirstOrDefault();
        if (!Guid.TryParse(merchantId, out Guid parsedMerchantId) || parsedMerchantId == Guid.Empty)
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        ClaimsIdentity identity = new(
            [new Claim(ClaimTypes.NameIdentifier, parsedMerchantId.ToString())],
            SchemeName);
        ClaimsPrincipal principal = new(identity);
        AuthenticationTicket ticket = new(principal, SchemeName);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}

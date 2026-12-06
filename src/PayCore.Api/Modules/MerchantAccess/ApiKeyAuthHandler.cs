using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using PayCore.Application.Modules.MerchantAccess;

namespace PayCore.Api.Modules.MerchantAccess;

public sealed class ApiKeyAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "ApiKey";
    public const string HeaderName = "X-Api-Key";

    private readonly AuthenticateApiKeyService _authenticateApiKeyService;

    public ApiKeyAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        AuthenticateApiKeyService authenticateApiKeyService)
        : base(options, logger, encoder)
    {
        ArgumentNullException.ThrowIfNull(authenticateApiKeyService);

        _authenticateApiKeyService = authenticateApiKeyService;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(HeaderName, out StringValues headerValues)
            || headerValues.Count != 1
            || string.IsNullOrWhiteSpace(headerValues[0]))
        {
            return AuthenticateResult.NoResult();
        }

        Guid? merchantId = await _authenticateApiKeyService.AuthenticateAsync(
            headerValues[0],
            Context.RequestAborted);

        if (merchantId is null)
        {
            return AuthenticateResult.NoResult();
        }

        Claim merchantIdClaim = new(ClaimTypes.NameIdentifier, merchantId.Value.ToString());
        ClaimsIdentity identity = new([merchantIdClaim], Scheme.Name);
        ClaimsPrincipal principal = new(identity);
        AuthenticationTicket ticket = new(principal, Scheme.Name);

        return AuthenticateResult.Success(ticket);
    }
}

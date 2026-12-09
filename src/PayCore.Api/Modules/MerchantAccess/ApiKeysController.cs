using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PayCore.Application.Modules.MerchantAccess;

namespace PayCore.Api.Modules.MerchantAccess;

[ApiController]
[Authorize]
[Route("v1/api-keys")]
public sealed class ApiKeysController : ControllerBase
{
    private readonly RevokeApiKeyService _revokeApiKeyService;

    public ApiKeysController(RevokeApiKeyService revokeApiKeyService)
    {
        ArgumentNullException.ThrowIfNull(revokeApiKeyService);
        _revokeApiKeyService = revokeApiKeyService;
    }

    [HttpPost("revoke")]
    public async Task<IActionResult> RevokeAsync(
        [FromBody] RevokeApiKeyRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "about:blank",
                Title = "Invalid API key request.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        string? merchantIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(merchantIdValue, out Guid merchantId))
        {
            return Unauthorized();
        }

        bool revoked = await _revokeApiKeyService.ExecuteAsync(merchantId, request.KeyId, cancellationToken);
        return revoked ? NoContent() : NotFound();
    }
}

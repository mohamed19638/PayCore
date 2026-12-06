using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PayCore.Application.Modules.MerchantAccess;

namespace PayCore.Api.Modules.MerchantAccess;

[ApiController]
[Authorize]
[Route("v1/api-keys")]
public sealed class ApiKeysController(RevokeApiKeyService revokeApiKeyService) : ControllerBase
{
    [HttpPost("revoke")]
    public async Task<IActionResult> RevokeAsync(
        [FromBody] RevokeApiKeyRequest request,
        CancellationToken cancellationToken)
    {
        string? merchantIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(merchantIdValue, out Guid merchantId))
        {
            return Unauthorized();
        }

        bool revoked = await revokeApiKeyService.ExecuteAsync(merchantId, request.KeyId, cancellationToken);
        return revoked ? NoContent() : NotFound();
    }
}

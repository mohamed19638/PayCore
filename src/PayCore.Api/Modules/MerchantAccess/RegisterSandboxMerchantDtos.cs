using System.ComponentModel.DataAnnotations;

namespace PayCore.Api.Modules.MerchantAccess;

public sealed record RegisterSandboxMerchantRequest
{
    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    public DateTimeOffset? ExpiresAtUtc { get; init; }
}

public sealed record RegisterSandboxMerchantResponse(Guid MerchantId, string RawApiKey);

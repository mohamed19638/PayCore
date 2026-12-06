using System.ComponentModel.DataAnnotations;

namespace PayCore.Api.Modules.MerchantAccess;

public sealed record RevokeApiKeyRequest
{
    [Required]
    [RegularExpression("^[0-9a-f]{16}$")]
    public string KeyId { get; init; } = string.Empty;
}

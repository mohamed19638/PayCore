using System.ComponentModel.DataAnnotations;

namespace PayCore.Infrastructure.Messaging;

public sealed class RabbitMqOptions : IValidatableObject
{
    public const string SectionName = "RabbitMq";

    [Required]
    public string Host { get; set; } = string.Empty;

    [Range(1, 65_535)]
    public int Port { get; set; }

    [Required]
    public string Username { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;

    [Required]
    public string Exchange { get; set; } = string.Empty;

    [Required]
    public string DeadLetterExchange { get; set; } = string.Empty;

    [Required]
    public string PaymentQueue { get; set; } = string.Empty;

    [Required]
    public string PaymentDeadLetterQueue { get; set; } = string.Empty;

    [Range(0, 100)]
    public int MaxRetries { get; set; }

    [Range(0, int.MaxValue)]
    public int RetryBackoffMilliseconds { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        Dictionary<string, string> requiredValues = new()
        {
            [nameof(Host)] = Host,
            [nameof(Username)] = Username,
            [nameof(Password)] = Password,
            [nameof(Exchange)] = Exchange,
            [nameof(DeadLetterExchange)] = DeadLetterExchange,
            [nameof(PaymentQueue)] = PaymentQueue,
            [nameof(PaymentDeadLetterQueue)] = PaymentDeadLetterQueue
        };

        foreach ((string name, string value) in requiredValues)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                yield return new ValidationResult(
                    $"{name} must not be blank.",
                    [name]);
            }
        }
    }
}

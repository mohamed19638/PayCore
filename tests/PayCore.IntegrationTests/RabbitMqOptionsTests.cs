using System.ComponentModel.DataAnnotations;
using PayCore.Infrastructure.Messaging;

namespace PayCore.IntegrationTests;

public sealed class RabbitMqOptionsTests
{
    [Fact]
    public void MissingSettingsAreRejected()
    {
        RabbitMqOptions options = new();
        List<ValidationResult> validationResults = [];

        bool isValid = Validator.TryValidateObject(
            options,
            new ValidationContext(options),
            validationResults,
            validateAllProperties: true);

        Assert.False(isValid);
        Assert.Contains(validationResults, result => result.MemberNames.Contains(nameof(RabbitMqOptions.Host)));
        Assert.Contains(validationResults, result => result.MemberNames.Contains(nameof(RabbitMqOptions.Port)));
    }

    [Fact]
    public void InvalidSettingsAreRejected()
    {
        RabbitMqOptions options = new()
        {
            Host = "localhost",
            Port = 70_000,
            Username = "user",
            Password = "password",
            Exchange = "paycore",
            DeadLetterExchange = "paycore.dlx",
            PaymentQueue = "paycore.payments",
            PaymentDeadLetterQueue = "paycore.payments.dlq",
            MaxRetries = -1,
            RetryBackoffMilliseconds = -1
        };
        List<ValidationResult> validationResults = [];

        bool isValid = Validator.TryValidateObject(
            options,
            new ValidationContext(options),
            validationResults,
            validateAllProperties: true);

        Assert.False(isValid);
        Assert.Contains(validationResults, result => result.MemberNames.Contains(nameof(RabbitMqOptions.Port)));
        Assert.Contains(validationResults, result => result.MemberNames.Contains(nameof(RabbitMqOptions.MaxRetries)));
        Assert.Contains(validationResults, result => result.MemberNames.Contains(nameof(RabbitMqOptions.RetryBackoffMilliseconds)));
    }
}

namespace PayCore.Domain.Modules.Payments.Acceptance;

public static class SandboxPaymentTokens
{
    public const string Approved = "tok_sandbox_approved";
    public const string Decline = "tok_sandbox_decline";
    public const string TransientBefore = "tok_sandbox_transient_before";
    public const string TimeoutBefore = "tok_sandbox_timeout_before";
    public const string TimeoutAfter = "tok_sandbox_timeout_after";
    public const string Invalid = "tok_sandbox_invalid";

    public static bool IsAllowedSandboxToken(string? paymentToken)
    {
        return paymentToken is Approved or Decline or TransientBefore or TimeoutBefore or TimeoutAfter;
    }
}

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PayCore.Application.Modules.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Acceptance;

namespace PayCore.Api.Modules.Payments.Acceptance;

[ApiController]
[Authorize]
[Route("v1/payments")]
public sealed class PaymentsController : ControllerBase
{
    private readonly CreatePaymentService _createPaymentService;
    private readonly GetPaymentsService _getPaymentsService;

    public PaymentsController(
        CreatePaymentService createPaymentService,
        GetPaymentsService getPaymentsService)
    {
        ArgumentNullException.ThrowIfNull(createPaymentService);
        ArgumentNullException.ThrowIfNull(getPaymentsService);

        _createPaymentService = createPaymentService;
        _getPaymentsService = getPaymentsService;
    }

    private bool TryGetMerchantId(out Guid merchantId)
    {
        return Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out merchantId)
            && merchantId != Guid.Empty;
    }

    private static PaymentHttpResponse ToResponse(Payment payment)
    {
        return new PaymentHttpResponse(
            payment.Id,
            payment.MerchantId,
            payment.Amount.AmountMinor,
            payment.Amount.Currency,
            payment.Status,
            payment.CreatedAtUtc,
            payment.UpdatedAtUtc);
    }

    [HttpPost]
    public async Task<ActionResult<PaymentHttpResponse>> CreateAsync(
        [FromBody] CreatePaymentHttpRequest? request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "about:blank",
                Title = "Invalid payment request.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        if (!TryGetMerchantId(out Guid merchantId))
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return BadRequest(new ProblemDetails
            {
                Type = "about:blank",
                Title = "Invalid payment request.",
                Detail = "Idempotency-Key header is required.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        try
        {
            Money amount = Money.Create(request.AmountMinor, request.Currency);
            CreatePaymentResult result = await _createPaymentService.CreateAsync(
                merchantId,
                amount,
                request.PaymentToken,
                idempotencyKey,
                cancellationToken);

            if (result.Outcome == CreatePaymentOutcome.Conflict)
            {
                return Conflict(new ProblemDetails
                {
                    Type = "about:blank",
                    Title = "Idempotency key was already used for a different request.",
                    Status = StatusCodes.Status409Conflict
                });
            }

            Payment payment = result.Payment
                ?? throw new InvalidOperationException("Create payment result did not contain a payment.");
            PaymentHttpResponse response = ToResponse(payment);
            if (result.Outcome == CreatePaymentOutcome.Replayed)
            {
                Response.Headers["Idempotency-Replayed"] = "true";
                return Ok(response);
            }

            return Accepted($"/v1/payments/{payment.Id}", response);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "about:blank",
                Title = "Invalid payment request.",
                Detail = exception.Message,
                Status = StatusCodes.Status400BadRequest
            });
        }
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PaymentHttpResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!TryGetMerchantId(out Guid merchantId))
        {
            return Unauthorized();
        }

        Payment? payment = await _getPaymentsService.GetByIdAsync(merchantId, id, cancellationToken);
        return payment is null ? NotFound() : Ok(ToResponse(payment));
    }

    [HttpGet]
    public async Task<ActionResult<PaymentListHttpResponse>> ListAsync(
        [FromQuery] string? cursor,
        [FromQuery] int limit = 20,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetMerchantId(out Guid merchantId))
        {
            return Unauthorized();
        }

        try
        {
            PaymentPage page = await _getPaymentsService.ListAsync(
                merchantId,
                cursor,
                limit,
                cancellationToken);
            PaymentHttpResponse[] items = [.. page.Items.Select(ToResponse)];
            PaymentListHttpResponse response = new(
                items,
                page.NextCursor,
                page.HasMore);
            return Ok(response);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Type = "about:blank",
                Title = "Invalid payment list request.",
                Detail = exception.Message,
                Status = StatusCodes.Status400BadRequest
            });
        }
    }

}

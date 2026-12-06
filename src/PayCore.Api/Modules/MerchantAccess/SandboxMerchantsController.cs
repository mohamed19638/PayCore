using Microsoft.AspNetCore.Mvc;
using PayCore.Application.Modules.MerchantAccess;

namespace PayCore.Api.Modules.MerchantAccess;

[Route("internal/sandbox/merchants")]
public sealed class SandboxMerchantsController : ControllerBase
{
    private readonly RegisterMerchantService _registerMerchantService;
    private readonly IWebHostEnvironment _environment;

    public SandboxMerchantsController(
        RegisterMerchantService registerMerchantService,
        IWebHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(registerMerchantService);
        ArgumentNullException.ThrowIfNull(environment);

        _registerMerchantService = registerMerchantService;
        _environment = environment;
    }

    [HttpPost]
    public async Task<ActionResult<RegisterSandboxMerchantResponse>> RegisterAsync(
        [FromBody] RegisterSandboxMerchantRequest? request,
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
        {
            return NotFound();
        }

        if (request is null || !TryValidateModel(request))
        {
            return ValidationProblem(ModelState);
        }

        try
        {
            RegisterMerchantResult result = await _registerMerchantService.ExecuteAsync(
                new RegisterMerchantCommand(request.Name, request.ExpiresAtUtc),
                cancellationToken);

            RegisterSandboxMerchantResponse response = new(result.MerchantId, result.RawApiKey);
            return Created($"/internal/sandbox/merchants/{result.MerchantId}", response);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError(exception.ParamName ?? nameof(request.Name), exception.Message);
            return ValidationProblem(ModelState);
        }
    }
}

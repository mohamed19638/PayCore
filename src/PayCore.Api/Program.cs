using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using PayCore.Api.Middleware;
using PayCore.Api.Modules.MerchantAccess;
using PayCore.Application.Interfaces.MerchantAccess;
using PayCore.Application.Interfaces.Payments.Acceptance;
using PayCore.Application.Modules.MerchantAccess;
using PayCore.Application.Modules.Payments.Acceptance;
using PayCore.Infrastructure.Data;
using PayCore.Infrastructure.Modules.MerchantAccess;
using PayCore.Infrastructure.Modules.Payments.Acceptance;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddScoped<IMerchantRepository, MerchantRepository>();
builder.Services.AddScoped<RegisterMerchantService>();
builder.Services.AddScoped<AuthenticateApiKeyService>();
builder.Services.AddScoped<RevokeApiKeyService>();
builder.Services.AddScoped<CreatePaymentService>();
builder.Services.AddScoped<GetPaymentsService>();
builder.Services.AddScoped<IPaymentAcceptanceRepository, SqlPaymentAcceptanceRepository>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services
    .AddAuthentication(ApiKeyAuthHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthHandler>(ApiKeyAuthHandler.SchemeName, _ => { });
builder.Services.AddAuthorization();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
string connectionString = builder.Configuration["PAYCORE_CONNECTION"] ?? "Host=localhost;Database=paycore";
builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 1_048_576);

WebApplication app = builder.Build();

if (app.Environment.IsDevelopment())
{
    await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
    AppDbContext dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await dbContext.Database.MigrateAsync();
}

app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }));
app.MapGet("/health/ready", async (AppDbContext dbContext, CancellationToken cancellationToken) =>
    await dbContext.Database.CanConnectAsync(cancellationToken)
        ? Results.Ok(new { status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));
app.UseExceptionHandler();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseStatusCodePages(async statusCodeContext =>
{
    HttpResponse response = statusCodeContext.HttpContext.Response;
    if (response.StatusCode != StatusCodes.Status401Unauthorized)
    {
        return;
    }

    ProblemDetails problemDetails = new()
    {
        Type = "about:blank",
        Title = "Unauthorized",
        Status = StatusCodes.Status401Unauthorized
    };
    response.ContentType = "application/problem+json";
    await JsonSerializer.SerializeAsync(
        response.Body,
        problemDetails,
        new JsonSerializerOptions(JsonSerializerDefaults.Web),
        statusCodeContext.HttpContext.RequestAborted);
});
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/v1/merchants/me", (ClaimsPrincipal principal) =>
        Results.Ok(new { merchantId = principal.FindFirstValue(ClaimTypes.NameIdentifier) }))
    .RequireAuthorization();
app.MapControllers();

app.Run();

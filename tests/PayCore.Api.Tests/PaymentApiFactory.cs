using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayCore.Application.Interfaces.Payments.Acceptance;

namespace PayCore.Api.Tests;

public sealed class PaymentApiFactory : WebApplicationFactory<Program>
{
    public ApiFakePaymentAcceptanceRepository PaymentRepository { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _ = builder.UseEnvironment("Testing");
        _ = builder.ConfigureTestServices(services =>
        {
            _ = services.RemoveAll<IPaymentAcceptanceRepository>();
            _ = services.AddSingleton<IPaymentAcceptanceRepository>(PaymentRepository);
            _ = services.AddAuthentication(options =>
                {
                    options.DefaultScheme = TestApiAuthenticationHandler.SchemeName;
                    options.DefaultAuthenticateScheme = TestApiAuthenticationHandler.SchemeName;
                    options.DefaultChallengeScheme = TestApiAuthenticationHandler.SchemeName;
                })
                .AddScheme<AuthenticationSchemeOptions, TestApiAuthenticationHandler>(
                    TestApiAuthenticationHandler.SchemeName,
                    _ => { });
        });
    }
}

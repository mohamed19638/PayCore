using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using PayCore.Api.Middleware;

namespace PayCore.Api.Tests;

public sealed class DiagnosticsMiddlewareTests
{
    [Fact]
    public async Task CorrelationMiddlewareEchoesValidCallerId()
    {
        using ILoggerFactory loggerFactory = LoggerFactory.Create(_ => { });
        DefaultHttpContext context = new();
        context.Request.Headers[CorrelationIdMiddleware.HeaderName] = "checkout.request-42_abc";
        CorrelationIdMiddleware middleware = new(_ => Task.CompletedTask, loggerFactory.CreateLogger<CorrelationIdMiddleware>());

        await middleware.InvokeAsync(context);

        Assert.Equal("checkout.request-42_abc", context.Response.Headers[CorrelationIdMiddleware.HeaderName]);
    }

    [Theory]
    [InlineData("bad id")]
    [InlineData("bad/value")]
    public async Task CorrelationMiddlewareReplacesInvalidCallerId(string invalidId)
    {
        using ILoggerFactory loggerFactory = LoggerFactory.Create(_ => { });
        DefaultHttpContext context = new();
        context.Request.Headers[CorrelationIdMiddleware.HeaderName] = invalidId;
        CorrelationIdMiddleware middleware = new(_ => Task.CompletedTask, loggerFactory.CreateLogger<CorrelationIdMiddleware>());

        await middleware.InvokeAsync(context);

        string generatedId = context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString();
        Assert.NotEqual(invalidId, generatedId);
        Assert.Equal(32, generatedId.Length);
    }

    [Fact]
    public async Task ExceptionHandlerReturnsSafeProblemDetailsWithCorrelationId()
    {
        using ILoggerFactory loggerFactory = LoggerFactory.Create(_ => { });
        DefaultHttpContext context = new();
        context.Response.Headers[CorrelationIdMiddleware.HeaderName] = "trace-123";
        await using MemoryStream responseBody = new();
        context.Response.Body = responseBody;
        GlobalExceptionHandler handler = new(loggerFactory.CreateLogger<GlobalExceptionHandler>());

        bool handled = await handler.TryHandleAsync(
            context,
            new InvalidOperationException("secret SQL and stack details"),
            CancellationToken.None);

        responseBody.Position = 0;
        using JsonDocument body = await JsonDocument.ParseAsync(responseBody);
        string serializedBody = body.RootElement.GetRawText();
        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        Assert.Equal("trace-123", body.RootElement.GetProperty("correlationId").GetString());
        Assert.DoesNotContain("secret SQL", serializedBody, StringComparison.Ordinal);
        Assert.DoesNotContain("stack details", serializedBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExceptionHandlerReturnsGeneratedCorrelationIdWhenRequestHeaderIsMissing()
    {
        using ILoggerFactory loggerFactory = LoggerFactory.Create(_ => { });
        DefaultHttpContext context = new();
        await using MemoryStream responseBody = new();
        context.Response.Body = responseBody;
        InvalidOperationException downstreamException = new("secret SQL details");
        CorrelationIdMiddleware middleware = new(
            _ => Task.FromException(downstreamException),
            loggerFactory.CreateLogger<CorrelationIdMiddleware>());
        GlobalExceptionHandler handler = new(loggerFactory.CreateLogger<GlobalExceptionHandler>());

        InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => middleware.InvokeAsync(context));
        string generatedCorrelationId = context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString();
        bool handled = await handler.TryHandleAsync(context, thrown, CancellationToken.None);

        responseBody.Position = 0;
        using JsonDocument body = await JsonDocument.ParseAsync(responseBody);
        Assert.True(handled);
        Assert.Equal(32, generatedCorrelationId.Length);
        Assert.Equal(generatedCorrelationId, body.RootElement.GetProperty("correlationId").GetString());
    }
}

using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;

namespace Hlibz.Results.AspNetCore.Tests;

public sealed class RequestErrorResponseTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UseRequestErrorResponses_WithMalformedJsonValue_SendsValidationFailedKeyedByPath()
    {
        using HttpClient client = await StartWithOrdersAsync();

        using HttpResponseMessage response = await PostJsonAsync(
            client,
            """{ "lines": [{ "unit_price": "free" }] }""");
        JsonElement body = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", body.GetProperty("code").GetString());
        JsonElement messages = body.GetProperty("validation_errors").GetProperty("lines[0].unit_price");
        string message = Assert.Single(messages.EnumerateArray()).GetString()!;
        Assert.DoesNotContain("Path:", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UseRequestErrorResponses_WithUnreadableBody_SendsValidationFailedKeyedByBody()
    {
        using HttpClient client = await StartWithOrdersAsync();

        using HttpResponseMessage response = await PostJsonAsync(client, "{ not json");
        JsonElement body = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(body.GetProperty("validation_errors").TryGetProperty("body", out _));
    }

    [Fact]
    public async Task UseRequestErrorResponses_WithMissingBody_SendsValidationFailedKeyedByBody()
    {
        using HttpClient client = await StartWithOrdersAsync();

        using HttpResponseMessage response = await PostJsonAsync(client, string.Empty);
        JsonElement body = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(body.GetProperty("validation_errors").TryGetProperty("body", out _));
    }

    [Fact]
    public async Task UseRequestErrorResponses_WithUnbindableQueryValue_SendsValidationFailedKeyedByRequest()
    {
        using HttpClient client = await StartWithOrdersAsync();

        using HttpResponseMessage response = await client.GetAsync("/orders?page=first", Ct);
        JsonElement body = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(body.GetProperty("validation_errors").TryGetProperty("request", out _));
    }

    [Fact]
    public async Task UseRequestErrorResponses_WithValidRequest_RunsEndpoint()
    {
        using HttpClient client = await StartWithOrdersAsync();

        using HttpResponseMessage response = await PostJsonAsync(client, """{ "lines": [{ "unit_price": 3 }] }""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task UseRequestErrorResponses_WithAbandonedRequest_Records499()
    {
        TaskCompletionSource<int> status = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using HttpClient client = await TestApp.StartAsync(
            app =>
            {
                app.Use(async (HttpContext context, RequestDelegate next) =>
                {
                    await next(context);
                    status.TrySetResult(context.Response.StatusCode);
                });
                app.UseRequestErrorResponses();
                app.MapGet("/slow", async (CancellationToken cancellationToken) =>
                {
                    started.TrySetResult();
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                });
            },
            services: services => services.AddRequestErrorResponses());
        using CancellationTokenSource abandon = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        Task<HttpResponseMessage> request = client.GetAsync("/slow", abandon.Token);
        await started.Task.WaitAsync(Ct);
        await abandon.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);

        Assert.Equal(StatusCodes.Status499ClientClosedRequest, await status.Task.WaitAsync(Ct));
    }

    [Fact]
    public async Task UseRequestErrorResponses_WithoutAddRequestErrorResponses_Throws()
    {
        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => TestApp.StartAsync(app => app.UseRequestErrorResponses()));

        Assert.Contains(nameof(RequestErrorResponseExtensions.AddRequestErrorResponses), exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UseErrorResponses_WithRejectedRequest_SendsRateLimitedWithRetryAfter()
    {
        List<string> rejected = [];
        using HttpClient client = await TestApp.StartAsync(
            app =>
            {
                app.UseRateLimiter();
                app.MapGet("/limited", () => "ok").RequireRateLimiting("one");
            },
            services: services => services.AddRateLimiter(limiter => limiter
                .UseErrorResponses(context => rejected.Add(context.HttpContext.Request.Path))
                .AddFixedWindowLimiter("one", window =>
                {
                    window.PermitLimit = 1;
                    window.Window = TimeSpan.FromMinutes(10);
                    window.QueueLimit = 0;
                })));

        using HttpResponseMessage first = await client.GetAsync("/limited", Ct);
        using HttpResponseMessage second = await client.GetAsync("/limited", Ct);
        JsonElement body = await second.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.Equal("rate_limited", body.GetProperty("code").GetString());
        TimeSpan retryAfter = Assert.NotNull(second.Headers.RetryAfter?.Delta);
        Assert.InRange(retryAfter, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(10));
        Assert.Equal(["/limited"], rejected);
    }

    [Fact]
    public async Task UseErrorResponses_WithEnvelope_SendsEnvelope()
    {
        using HttpClient client = await TestApp.StartAsync(
            app =>
            {
                app.UseRateLimiter();
                app.MapGet("/limited", () => "ok").RequireRateLimiting("none");
            },
            options => options.UseEnvelope = true,
            services: services => services.AddRateLimiter(limiter => limiter
                .UseErrorResponses()
                .AddFixedWindowLimiter("none", window =>
                {
                    window.PermitLimit = 1;
                    window.Window = TimeSpan.FromMinutes(10);
                })));

        using HttpResponseMessage first = await client.GetAsync("/limited", Ct);
        using HttpResponseMessage second = await client.GetAsync("/limited", Ct);
        JsonElement body = await second.ReadJsonAsync();

        Assert.False(body.GetProperty("is_success").GetBoolean());
        Assert.Equal(429, body.GetProperty("status").GetInt32());
        Assert.Equal("rate_limited", body.GetProperty("code").GetString());
    }

    private static Task<HttpClient> StartWithOrdersAsync() => TestApp.StartAsync(
        app =>
        {
            app.UseRequestErrorResponses();
            app.MapPost("/orders", (PlaceOrder order) => order.Lines.Count);
            app.MapGet("/orders", (int? page) => page ?? 1);
        },
        services: services => services.AddRequestErrorResponses());

    private static async Task<HttpResponseMessage> PostJsonAsync(HttpClient client, string json)
    {
        using StringContent content = new(json, Encoding.UTF8, "application/json");
        return await client.PostAsync("/orders", content, Ct);
    }
}

public sealed record PlaceOrder(IReadOnlyList<PlaceOrderLine> Lines);

public sealed record PlaceOrderLine(decimal UnitPrice);

using Microsoft.Extensions.DependencyInjection;

namespace Hlibz.Results.Mcp.Tests;

public sealed class ToolErrorContextTests
{
    private static readonly Guid CityId = Guid.Parse("6f1c2a5e-0b7d-4e7f-9a51-2f0b5c3d8e11");

    [Fact]
    public async Task GetToolError_InAFilterBeforeWithToolErrors_IsTheErrorTheToolFailedWith()
    {
        List<Error?> seen = [];
        await using McpTestServer server = await McpTestServer.StartAsync(mcp => mcp
            .WithRequestFilters(filters => filters.AddCallToolFilter(next => async (context, cancellationToken) =>
            {
                CallToolResult result = await next(context, cancellationToken);
                seen.Add(context.GetToolError());
                return result;
            }))
            .WithToolsFromAssembly(typeof(CityTools).Assembly)
            .WithToolErrors(McpTestServer.Guidance));

        await server.CallAsync("delete_city", new() { ["cityId"] = CityId, ["outcome"] = "used" });
        await server.CallAsync("ping");

        Assert.Equal(3, Assert.IsType<CityInUse>(seen[0]).UserCount);
        Assert.Null(seen[1]);
    }

    [Fact]
    public async Task CreateToolError_InAFilterBeforeWithToolErrors_IsTheToolErrorWithGuidance()
    {
        List<Error?> seen = [];
        await using McpTestServer server = await McpTestServer.StartAsync(mcp => mcp
            .WithRequestFilters(filters => filters.AddCallToolFilter(next => async (context, cancellationToken) =>
            {
                CallToolResult result = context.Params?.Name == "ping"
                    ? context.CreateToolError(new CityNotFound(CityId))
                    : await next(context, cancellationToken);
                seen.Add(context.GetToolError());
                return result;
            }))
            .WithToolsFromAssembly(typeof(CityTools).Assembly)
            .WithToolErrors(McpTestServer.Guidance));

        CallToolResult result = await server.CallAsync("ping");

        Assert.True(result.IsError);
        Assert.Equal(
            $"city_not_found: No city has id {CityId}. Call list_cities to find its id.",
            Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
        Assert.Equal(
            $$$"""{"code":"city_not_found","details":{"cityId":"{{{CityId}}}"}}""",
            JsonSerializer.Serialize(result.StructuredContent));
        Assert.IsType<CityNotFound>(Assert.Single(seen));
    }

    [Fact]
    public async Task OnError_WithErrorsFromToolsAndFiltersOnEitherSide_RunsForEach()
    {
        List<string> seen = [];
        await using McpTestServer server = await McpTestServer.StartAsync(mcp => mcp
            .WithRequestFilters(filters => filters.AddCallToolFilter(next => (context, cancellationToken) =>
                context.Params?.Name == "ping" && context.Params.Arguments?.ContainsKey("inner") != true
                    ? ValueTask.FromResult(context.CreateToolError(new CityClosed()))
                    : next(context, cancellationToken)))
            .WithToolsFromAssembly(typeof(CityTools).Assembly)
            .WithToolErrors(McpTestServer.Guidance)
            .WithToolErrors(errors => errors.OnError = (context, error, result) =>
                seen.Add($"{context.Params?.Name} {error.Code} {result.IsError}"))
            .WithRequestFilters(filters => filters.AddCallToolFilter(next => (context, cancellationToken) =>
                context.Params?.Name == "ping" && context.Params.Arguments?.ContainsKey("inner") == true
                    ? ValueTask.FromResult(context.CreateToolError(new CityNotFound(CityId)))
                    : next(context, cancellationToken))));

        await server.CallAsync("close_city");
        await server.CallAsync("ping");
        await server.CallAsync("ping", new() { ["inner"] = true });

        Assert.Equal(["close_city city_closed True", "ping city_closed True", "ping city_not_found True"], seen);
    }
}

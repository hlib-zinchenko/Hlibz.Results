using System.Collections.Immutable;
using System.Globalization;

using Microsoft.CodeAnalysis;

namespace Hlibz.Results.Generators.Tests;

/// <summary>HRES008: results that endpoints, controller actions and MCP tools return as they are.</summary>
public sealed class UnconvertedResultTests
{
    private const string Types = """
        using System.Threading.Tasks;
        using Hlibz.Results.AspNetCore;
        using Hlibz.Results.Mcp;
        using Microsoft.AspNetCore.Builder;
        using Microsoft.AspNetCore.Http;
        using Microsoft.AspNetCore.Mvc;
        using Microsoft.AspNetCore.Routing;
        using ModelContextProtocol.Server;

        namespace App;

        public sealed record City(string Name);

        [Error("city_1", ResultStatus.NotFound, "There's no such city.")]
        public sealed record CityNotFound : Error;

        public union GetCityError(CityNotFound);

        public static class Cities
        {
            public static Result<City, GetCityError> Get() => new CityNotFound();

            public static Task<Result<City>> GetAsync() => Task.FromResult<Result<City>>(new CityNotFound());

            public static Result Delete() => Result.Failure(new CityNotFound());
        }

        public static class Extensions
        {
            public static TBuilder WithAppDefaults<TBuilder>(this TBuilder builder)
                where TBuilder : IEndpointConventionBuilder => builder.WithResultResponses();

            public static void MapCities(this IEndpointRouteBuilder routes) => routes.MapGet("cities", Cities.Get);
        }

        """;

    public static TheoryData<string, string> UnconvertedEndpoints => new()
    {
        { "app.MapGet(\"a\", Cities.Get);", "MapGet" },
        { "app.MapGet(\"a\", () => Cities.Get());", "MapGet" },
        { "app.MapPost(\"a\", async () => await Cities.GetAsync());", "MapPost" },
        { "app.MapDelete(\"a\", Cities.Delete).WithName(\"a\").RequireAuthorization();", "MapDelete" },
        { "app.MapPut(\"a\", Cities.GetAsync).WithSuccessStatusCode(202);", "MapPut" },
        { "app.MapMethods(\"a\", [\"GET\"], Cities.Get);", "MapMethods" },
        { "_ = app.MapPatch(\"a\", () => new ValueTask<Result>(Cities.Delete()));", "MapPatch" },
        { "Func<Result> handler = Cities.Delete; app.MapDelete(\"a\", handler);", "MapDelete" },
        { "app.MapGroup(\"a\").WithTags(\"a\").MapGet(\"b\", Cities.Get);", "MapGet" },
        { "RouteGroupBuilder a = app.MapGroup(\"a\"); a.WithTags(\"a\"); a.MapGet(\"b\", Cities.Get);", "MapGet" },
        { "RouteGroupBuilder a = app.MapGroup(\"a\"); RouteGroupBuilder b = a.MapGroup(\"b\"); b.MapGet(\"c\", Cities.Get);", "MapGet" },
        { "RouteHandlerBuilder a = app.MapGet(\"a\", Cities.Get); a.WithName(\"a\");", "MapGet" },
        { "IEndpointRouteBuilder routes = app.MapGroup(\"a\"); routes.MapGet(\"b\", Cities.Get);", "MapGet" },
    };

    public static TheoryData<string> ConvertedOrUnknownEndpoints => new()
    {
        "app.MapGet(\"a\", Cities.Get).WithResultResponses();",
        "app.MapGet(\"a\", Cities.Get).WithName(\"a\").WithResultEnvelopes();",
        "app.MapGet(\"a\", () => Cities.Get().ToHttpResult());",
        "app.MapGet(\"a\", () => new City(\"Kyiv\"));",
        "app.MapGroup(\"a\").WithResultResponses().MapGet(\"b\", Cities.Get);",
        "RouteGroupBuilder a = app.MapGroup(\"a\").WithResultResponses(); a.MapGet(\"b\", Cities.Get);",
        "RouteGroupBuilder a = app.MapGroup(\"a\"); a.WithResultResponses(); a.MapGet(\"b\", Cities.Get);",
        "RouteGroupBuilder a = app.MapGroup(\"a\"); a.MapGet(\"b\", Cities.Get); a.WithTags(\"a\").WithResultResponses();",
        "RouteGroupBuilder a = app.MapGroup(\"a\").WithResultResponses(); RouteGroupBuilder b = a.MapGroup(\"b\"); b.MapGet(\"c\", Cities.Get);",
        "RouteHandlerBuilder a = app.MapGet(\"a\", Cities.Get); a.WithResultResponses();",

        // May convert: the build can't tell.
        "app.MapGet(\"a\", Cities.Get).WithAppDefaults();",
        "app.MapGet(\"a\", Cities.Get).AddEndpointFilter(async (context, next) => await next(context));",
        "app.MapGet(\"a\", Cities.Get).Finally(_ => { });",
        "app.MapGroup(\"a\").WithAppDefaults().MapGet(\"b\", Cities.Get);",
        "RouteGroupBuilder a = app.MapGroup(\"a\"); Configure(a); a.MapGet(\"b\", Cities.Get);",
        "RouteGroupBuilder a = app.MapGroup(\"a\"); a = a.WithAppDefaults(); a.MapGet(\"b\", Cities.Get);",
        "RouteGroupBuilder a; a = app.MapGroup(\"a\"); a.MapGet(\"b\", Cities.Get);",
        "RouteHandlerBuilder[] all = [app.MapGet(\"a\", Cities.Get)];",
        "group.MapGet(\"a\", Cities.Get);",
        "app.MapGroup(\"a\").MapCities();",
    };

    [Theory]
    [MemberData(nameof(UnconvertedEndpoints))]
    public async Task Analyze_WithEndpointReturningAResultAsIs_ReportsHres008OnTheMapCall(string statements, string mapCall)
    {
        Diagnostic diagnostic = Assert.Single(await AnalyzeEndpointsAsync(statements));

        Assert.Equal("HRES008", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(mapCall, SourceOf(diagnostic));
    }

    [Theory]
    [MemberData(nameof(ConvertedOrUnknownEndpoints))]
    public async Task Analyze_WithEndpointThatConvertsOrMayConvert_ReportsNothing(string statements)
    {
        Assert.Empty(await AnalyzeEndpointsAsync(statements));
    }

    [Fact]
    public async Task Analyze_WithEndpointReturningAResultAsIs_NamesTheFix()
    {
        Diagnostic diagnostic = Assert.Single(await AnalyzeEndpointsAsync("app.MapGet(\"a\", Cities.Get);"));

        Assert.Equal(
            "This endpoint sends Result<City, GetCityError> as is, so its failures go out as successes: "
            + "add WithResultResponses() to it or to its route group, or return ToHttpResult()",
            Message(diagnostic));
    }

    [Fact]
    public async Task Analyze_WithActionsReturningResultsAsTheyAre_ReportsHres008ForEach()
    {
        ImmutableArray<Diagnostic> diagnostics = await Compiler.AnalyzeAsync(Types + """
            public sealed class CitiesController : ControllerBase
            {
                [HttpGet("a")]
                public Result<City, GetCityError> Get() => Cities.Get();

                [HttpGet("b")]
                public async Task<ActionResult<Result<City>>> GetWrappedAsync() => await Cities.GetAsync();

                [HttpGet("c")]
                public ActionResult<City> GetConverted() => Cities.Get().ToActionResult();

                [NonAction]
                public Result NotAnAction() => Cities.Delete();

                private Result Helper() => Cities.Delete();
            }

            [ApiController]
            public sealed class PlainController
            {
                [HttpDelete("d")]
                public Task<Result<City>> DeleteAsync() => Cities.GetAsync();
            }

            [NonController]
            public class NotAController : ControllerBase
            {
                public Result Delete() => Cities.Delete();
            }
            """);

        Assert.Equal(["DeleteAsync", "Get", "GetWrappedAsync"], diagnostics.Select(SourceOf).Order(StringComparer.Ordinal));
        Assert.All(diagnostics, diagnostic => Assert.Equal("HRES008", diagnostic.Id));
        Assert.Equal(
            "This controller action sends Result<City, GetCityError> as is, so its failures go out as successes: "
            + "return ToActionResult()",
            Message(Assert.Single(diagnostics, diagnostic => SourceOf(diagnostic) == "Get")));
    }

    [Fact]
    public async Task Analyze_WithToolsReturningResultsAsTheyAre_ReportsHres008ForEach()
    {
        ImmutableArray<Diagnostic> diagnostics = await Compiler.AnalyzeAsync(Types + """
            public static class CityTools
            {
                [McpServerTool]
                public static Result Delete() => Cities.Delete();

                [McpServerTool]
                public static Task<Result<City>> GetAsync() => Cities.GetAsync();

                [McpServerTool]
                public static City Get() => Cities.Get().ValueOrThrow();

                public static Result NotATool() => Cities.Delete();
            }
            """);

        Assert.Equal(["Delete", "GetAsync"], diagnostics.Select(SourceOf).Order(StringComparer.Ordinal));
        Assert.All(diagnostics, diagnostic => Assert.Equal("HRES008", diagnostic.Id));
        Assert.Equal(
            "This MCP tool sends Result as is, so its failures go out as successes: "
            + "return ValueOrThrow(), or call ThrowIfFailed()",
            Message(Assert.Single(diagnostics, diagnostic => SourceOf(diagnostic) == "Delete")));
    }

    [Theory]
    [InlineData("group.MapGet(\"a\", () => Microsoft.AspNetCore.Http.Results.Ok(Cities.Get())).WithResultResponses();", "Cities.Get()")]
    [InlineData("app.MapGet(\"a\", async () => TypedResults.Ok(await Cities.GetAsync()));", "await Cities.GetAsync()")]
    [InlineData("app.MapPost(\"a\", () => TypedResults.Created(\"a/1\", Cities.Get()));", "Cities.Get()")]
    [InlineData("app.MapGet(\"a\", () => { var city = Cities.Get(); return TypedResults.Ok(city); });", "city")]
    [InlineData("app.MapGet(\"a\", () => TypedResults.Ok(Cities.Get().Map(city => city.Name)));", "Cities.Get().Map(city => city.Name)")]
    public async Task Analyze_WithASuccessOfAnUncheckedResult_ReportsHres008OnTheResult(string statements, string result)
    {
        Diagnostic diagnostic = Assert.Single(await AnalyzeEndpointsAsync(statements));

        Assert.Equal("HRES008", diagnostic.Id);
        Assert.Equal(result, SourceOf(diagnostic));
        Assert.EndsWith("so its failures go out as successes: return ToHttpResult() instead", Message(diagnostic), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("var city = Cities.Get(); if (city.IsFailure) { return Microsoft.AspNetCore.Http.Results.NotFound(); } return Microsoft.AspNetCore.Http.Results.Ok(city);")]
    [InlineData("var city = Cities.Get(); return city is { IsSuccess: true } ? Microsoft.AspNetCore.Http.Results.Ok(city) : Microsoft.AspNetCore.Http.Results.NotFound();")]
    [InlineData("return Microsoft.AspNetCore.Http.Results.Ok(new City(\"Kyiv\"));")]
    [InlineData("return Microsoft.AspNetCore.Http.Results.BadRequest(Cities.Get());")]
    [InlineData("var city = Cities.Get(); if (city.IsFailure) { return Microsoft.AspNetCore.Http.Results.NotFound(); } return Microsoft.AspNetCore.Http.Results.Ok(city.Map(value => value.Name));")]
    [InlineData("var city = Cities.Get(); if (city.IsFailure) { return Microsoft.AspNetCore.Http.Results.NotFound(); } var name = city.Map(value => value.Name); return Microsoft.AspNetCore.Http.Results.Ok(name);")]
    [InlineData("return Cities.Get() is { IsSuccess: true } city ? Microsoft.AspNetCore.Http.Results.Ok(city) : Microsoft.AspNetCore.Http.Results.NotFound();")]
    [InlineData("return Microsoft.AspNetCore.Http.Results.Ok(Result.Success());")]
    [InlineData("return Send(Cities.Get()); static IResult Send(Result city) => Microsoft.AspNetCore.Http.Results.Ok(city);")]
    public async Task Analyze_WithASuccessOfACheckedResult_ReportsNothing(string body)
    {
        Assert.Empty(await AnalyzeEndpointsAsync($"app.MapGet(\"a\", IResult () => {{ {body} }});"));
    }

    [Fact]
    public async Task Analyze_WithActionSendingOkOfAResult_ReportsHres008OnTheResult()
    {
        Diagnostic diagnostic = Assert.Single(await Compiler.AnalyzeAsync(Types + """
            public sealed class CitiesController : ControllerBase
            {
                [HttpGet("a")]
                public IActionResult Get() => Ok(Cities.Get());

                [HttpGet("b")]
                public IActionResult GetChecked()
                {
                    Result<City, GetCityError> city = Cities.Get();
                    return city.IsSuccess ? Ok(city) : NotFound();
                }
            }
            """));

        Assert.Equal("Cities.Get()", SourceOf(diagnostic));
        Assert.Equal(
            "This Ok(…) sends Result<City, GetCityError> as is, so its failures go out as successes: "
            + "return ToActionResult() instead",
            Message(diagnostic));
    }

    [Fact]
    public async Task Analyze_WithToolCreatedFromAMethodReturningAResult_ReportsHres008OnTheCreateCall()
    {
        Diagnostic diagnostic = Assert.Single(await Compiler.AnalyzeAsync(Types + """
            public static class CityTools
            {
                public static McpServerTool Raw() => McpServerTool.Create(() => Cities.Get());

                public static McpServerTool Unwrapped() => McpServerTool.Create(() => Cities.Get().ValueOrThrow());
            }
            """));

        Assert.Equal("HRES008", diagnostic.Id);
        Assert.Equal("Create", SourceOf(diagnostic));
    }

    [Fact]
    public async Task Analyze_WithoutThePackageThatConverts_ReportsNothing()
    {
        ImmutableArray<Diagnostic> diagnostics = await Compiler.AnalyzeAsync(
            """
            using Microsoft.AspNetCore.Builder;
            using Microsoft.AspNetCore.Mvc;
            using ModelContextProtocol.Server;

            public sealed class CitiesController : ControllerBase
            {
                [HttpGet("a")]
                public Result Get() => Result.Success();
            }

            public static class Endpoints
            {
                public static void Map(WebApplication app) => app.MapGet("a", () => Result.Success());

                [McpServerTool]
                public static Result Tool() => Result.Success();
            }
            """,
            "Hlibz.Results.AspNetCore.dll",
            "Hlibz.Results.Mcp.dll");

        Assert.Empty(diagnostics);
    }

    private static Task<ImmutableArray<Diagnostic>> AnalyzeEndpointsAsync(string statements) =>
        Compiler.AnalyzeAsync(Types + $$"""
            public static class Endpoints
            {
                public static void Map(WebApplication app, RouteGroupBuilder group)
                {
                    {{statements}}
                }

                private static void Configure(RouteGroupBuilder group) => group.WithResultResponses();
            }
            """);

    private static string Message(Diagnostic diagnostic) => diagnostic.GetMessage(CultureInfo.InvariantCulture);

    private static string SourceOf(Diagnostic diagnostic) =>
        diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken)
            .ToString(diagnostic.Location.SourceSpan);
}

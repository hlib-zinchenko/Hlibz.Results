using System.Collections.Immutable;
using System.Globalization;

using Microsoft.CodeAnalysis;

namespace Hlibz.Results.Generators.Tests;

/// <summary>HRES007: <c>ToolErrorOptions.Guide</c> templates checked against their error's details.</summary>
public sealed class GuidancePlaceholderTests
{
    private const string Errors = """
        using System.Text.Json.Serialization;
        using Hlibz.Results.Mcp;

        namespace App;

        [Error("city_1", ResultStatus.NotFound, "There's no city with this id.")]
        public sealed record CityNotFound(Guid CityId) : Error;

        [Error("city_2", ResultStatus.Conflict, "The city has users.")]
        public sealed record CityInUse(Guid CityId, [property: JsonPropertyName("users")] int UserCount) : Error
        {
            [JsonIgnore]
            public string Internal { get; init; } = "";

            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public string? Note { get; init; }
        }

        [Error("city_3", ResultStatus.Forbidden, "Closed.")]
        public sealed record CityClosed : Error;

        public abstract record OwnedError(Guid OwnerId) : Error;

        [Error("city_4", ResultStatus.Forbidden, "Not yours.")]
        public sealed record NotOwner(Guid OwnerId, Guid CityId) : OwnedError(OwnerId);

        """;

    [Fact]
    public async Task Analyze_WithGuidanceNamingItsDetails_ReportsNothing()
    {
        ImmutableArray<Diagnostic> diagnostics = await Compiler.AnalyzeAsync(Errors + """
            public static class Guidance
            {
                private const string Prefix = "No city has id {cityId}. ";

                public static void Configure(ToolErrorOptions errors) => errors
                    .Guide<CityNotFound>(Prefix + "Call list_cities. {message}")
                    .Guide<CityInUse>("{users} users live in {city_id}; {note}.")
                    .Guide<CityClosed>("{message} Retrying won't help.")
                    .Guide<NotOwner>("{ownerId} owns {CityId}.")
                    .Guide<ValidationFailed>("Fix these arguments: {errors}");
            }
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Analyze_WithGuidanceNamingAMisspelledDetail_ReportsHres007OnThePlaceholder()
    {
        Diagnostic diagnostic = await SingleAsync("""
            public static class Guidance
            {
                public static void Configure(ToolErrorOptions errors) => errors
                    .Guide<CityInUse>("{users} users live in " + "city {cityIdd}.");
            }
            """);

        Assert.Equal("HRES007", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(
            "CityInUse's guidance names {cityIdd}, which isn't one of its details ({cityId}, {users}, {note}; {message} is its message)",
            Message(diagnostic));
        Assert.Equal("{cityIdd}", SourceOf(diagnostic));
    }

    [Fact]
    public async Task Analyze_WithGuidanceNamingAnIgnoredOrUnknownDetail_ReportsHres007ForEachOnce()
    {
        ImmutableArray<Diagnostic> diagnostics = await Compiler.AnalyzeAsync(Errors + """
            public static class Guidance
            {
                public static void Configure(ToolErrorOptions errors) => errors
                    .Guide<CityInUse>("{internal} {userCount} {internal}")
                    .Guide<CityClosed>("City {cityId} is closed.")
                    .Guide<ValidationFailed>("Fix {arguments}.");
            }
            """);

        Assert.Equal(
            [
                "CityClosed's guidance names {cityId}, which isn't one of its details (it has none; {message} is its message)",
                "CityInUse's guidance names {internal}, which isn't one of its details ({cityId}, {users}, {note}; {message} is its message)",
                "CityInUse's guidance names {userCount}, which isn't one of its details ({cityId}, {users}, {note}; {message} is its message)",
                "ValidationFailed's guidance names {arguments}, which isn't one of its details ({errors}; {message} is its message)",
            ],
            diagnostics.Select(Message).Order(StringComparer.Ordinal));
        Assert.All(diagnostics, diagnostic => Assert.Equal("HRES007", diagnostic.Id));
    }

    [Fact]
    public async Task Analyze_WithPlaceholderSplitAcrossLiterals_ReportsHres007OnTheArgument()
    {
        Diagnostic diagnostic = await SingleAsync("""
            public static class Guidance
            {
                public static void Configure(ToolErrorOptions errors) => errors
                    .Guide<CityNotFound>("No city has id {city" + "Idd}.");
            }
            """);

        Assert.Equal("\"No city has id {city\" + \"Idd}.\"", SourceOf(diagnostic));
    }

    [Fact]
    public async Task Analyze_WithGuidanceBuiltAtRuntime_ReportsNothing()
    {
        ImmutableArray<Diagnostic> diagnostics = await Compiler.AnalyzeAsync(Errors + """
            public static class Guidance
            {
                public static void Configure(ToolErrorOptions errors, string tool) => errors
                    .Guide<CityNotFound>("No city has id {cityIdd}. Call " + tool + ".");
            }
            """);

        Assert.Empty(diagnostics);
    }

    private static async Task<Diagnostic> SingleAsync(string source) =>
        Assert.Single(await Compiler.AnalyzeAsync(Errors + source));

    private static string Message(Diagnostic diagnostic) => diagnostic.GetMessage(CultureInfo.InvariantCulture);

    private static string SourceOf(Diagnostic diagnostic) =>
        diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken)
            .ToString(diagnostic.Location.SourceSpan);
}

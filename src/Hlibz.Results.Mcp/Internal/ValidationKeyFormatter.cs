using System.Text.RegularExpressions;

namespace Hlibz.Results.Mcp.Internal;

/// <summary>
/// Converts a property path such as <c>Items[0].UnitPrice</c> name by name, keeping the dots and
/// indexers: <c>items[0].unitPrice</c> under camelCase. The same as Hlibz.Results.AspNetCore's,
/// which this package doesn't reference.
/// </summary>
internal static partial class ValidationKeyFormatter
{
    public static string Format(string key, JsonNamingPolicy? policy) =>
        policy is null
            ? key
            : Step().Replace(key, match => match.Groups["name"] is { Success: true } name
                ? policy.ConvertName(name.Value)
                : match.Value);

    // An indexer, whose dots don't separate names: ['St. Louis'] with ' and \ escaped, as a
    // JsonException.Path quotes a dictionary's key, or anything else up to its bracket. Or a name,
    // at the start or after a dot.
    [GeneratedRegex(
        @"\['([^'\\]|\\['\\])*'\]|\[[^\[\]]*\]|(?<=^|\.)(?<name>[^.\[]+)",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture)]
    private static partial Regex Step();
}

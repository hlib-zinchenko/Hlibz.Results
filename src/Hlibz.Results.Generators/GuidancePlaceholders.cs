using System.Text.RegularExpressions;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace Hlibz.Results.Generators;

/// <summary>
/// <c>HRES007</c>: a <c>ToolErrorOptions.Guide&lt;TError&gt;(guidance)</c> whose guidance is a
/// constant naming a <c>{placeholder}</c> that isn't one of <c>TError</c>'s details, as
/// Hlibz.Results.Mcp checks when the server starts. Names are matched ignoring case, <c>_</c> and
/// <c>-</c>, since the JSON naming policy is only known at runtime; the startup check stays the
/// exact one.
/// </summary>
internal static class GuidancePlaceholders
{
    private const string MessagePlaceholder = "message";

    private const string ValidationErrors = "errors";

    // As Hlibz.Results.Mcp's ToolErrorGuidance reads them; no backtracking to time out on.
    private static readonly Regex Placeholder = new(
        @"\{(\w+)\}",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>
    /// Gets whether <paramref name="method"/> is <c>ToolErrorOptions.Guide&lt;TError&gt;</c>.
    /// </summary>
    /// <param name="method">The invoked method.</param>
    /// <param name="symbols">The compilation's Hlibz.Results types.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsGuide(IMethodSymbol method, ErrorSymbols symbols) =>
        symbols.ToolErrorOptions is not null
        && method is { Name: "Guide", TypeArguments.Length: 1 }
        && SymbolEqualityComparer.Default.Equals(method.ContainingType, symbols.ToolErrorOptions);

    /// <summary>
    /// Reports <c>HRES007</c> for each placeholder of a constant guidance that names no detail of
    /// the error. A guidance built at runtime, or an error type that isn't known here (a type
    /// parameter, an abstract error), is left to the startup check.
    /// </summary>
    /// <param name="context">The operation's context.</param>
    /// <param name="symbols">The compilation's Hlibz.Results types.</param>
    /// <param name="invocation">The <c>Guide</c> call.</param>
    public static void Analyze(OperationAnalysisContext context, ErrorSymbols symbols, IInvocationOperation invocation)
    {
        if (invocation.TargetMethod.TypeArguments[0] is not INamedTypeSymbol error
            || !symbols.IsConcreteError(error)
            || invocation.Arguments.FirstOrDefault(argument => argument.Parameter?.Type.SpecialType == SpecialType.System_String)
                is not { Value.ConstantValue: { HasValue: true, Value: string guidance } } argument)
        {
            return;
        }

        IReadOnlyList<string> details = DetailNamesOf(error, symbols);
        HashSet<string> known = new(details.Select(Normalize), StringComparer.Ordinal) { MessagePlaceholder };
        string listed = details.Count == 0
            ? "it has none; {message} is its message"
            : $"{string.Join(", ", details.Select(detail => $"{{{detail}}}"))}; {{message}} is its message";
        HashSet<string> reported = new(StringComparer.Ordinal);
        foreach (string placeholder in Placeholder.Matches(guidance).Cast<Match>()
                     .Where(match => !known.Contains(Normalize(match.Groups[1].Value)))
                     .Select(match => match.Value)
                     .Where(reported.Add))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                ErrorAnalyzer.UnknownPlaceholder,
                LocationOf(argument, placeholder),
                error.Name,
                placeholder,
                listed));
        }
    }

    /// <summary>
    /// The names <paramref name="error"/>'s details go out with, as the MCP SDK's camelCase JSON
    /// writes them: its public readable properties (and fields) declared below <c>Error</c>, or
    /// any with <c>[JsonInclude]</c>, minus <c>[JsonIgnore]</c>d ones, <c>[JsonPropertyName]</c>
    /// winning. A <c>ValidationFailed</c>'s one detail is <c>errors</c>.
    /// </summary>
    private static IReadOnlyList<string> DetailNamesOf(INamedTypeSymbol error, ErrorSymbols symbols)
    {
        if (SymbolEqualityComparer.Default.Equals(error, symbols.ValidationFailed))
        {
            return [ValidationErrors];
        }

        List<string> names = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        for (INamedTypeSymbol? current = error;
             current is not null && !SymbolEqualityComparer.Default.Equals(current, symbols.Error);
             current = current.BaseType)
        {
            names.AddRange(current.GetMembers()
                .Where(member => IsDetail(member, symbols) && seen.Add(member.Name))
                .Select(member => JsonNameOf(member, symbols)));
        }

        return names;
    }

    private static bool IsDetail(ISymbol member, ErrorSymbols symbols)
    {
        if (member.IsStatic || IsIgnored(member, symbols))
        {
            return false;
        }

        bool included = HasAttribute(member, symbols.JsonInclude);
        return member switch
        {
            IPropertySymbol { IsIndexer: false, GetMethod: { } getter } property =>
                included
                || (property.DeclaredAccessibility == Accessibility.Public && getter.DeclaredAccessibility == Accessibility.Public),
            IFieldSymbol { IsConst: false, AssociatedSymbol: null } field =>
                included || field.DeclaredAccessibility == Accessibility.Public,
            _ => false,
        };
    }

    // [JsonIgnore], or [JsonIgnore(Condition = JsonIgnoreCondition.Always)]; the other conditions
    // still write the property.
    private static bool IsIgnored(ISymbol member, ErrorSymbols symbols) =>
        member.GetAttributes().Any(attribute =>
            SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, symbols.JsonIgnore)
            && attribute.NamedArguments.All(named => named.Key != "Condition" || named.Value.Value is 1));

    private static string JsonNameOf(ISymbol member, ErrorSymbols symbols) =>
        member.GetAttributes()
            .FirstOrDefault(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, symbols.JsonPropertyName))
            ?.ConstructorArguments.FirstOrDefault().Value as string
        ?? char.ToLowerInvariant(member.Name[0]) + member.Name.Substring(1);

    private static bool HasAttribute(ISymbol member, INamedTypeSymbol? attribute) =>
        attribute is not null
        && member.GetAttributes().Any(candidate => SymbolEqualityComparer.Default.Equals(candidate.AttributeClass, attribute));

    // todoListId, TodoListId, todo_list_id and todo-list-id are the same detail under some naming policy.
    private static string Normalize(string name) =>
        new([.. name.Where(character => character is not ('_' or '-')).Select(char.ToLowerInvariant)]);

    // The placeholder inside the string literal that has it whole; else the whole argument (a
    // constant, or a placeholder split across concatenated literals).
    private static Location LocationOf(IArgumentOperation argument, string placeholder)
    {
        foreach (SyntaxToken token in argument.Value.Syntax.DescendantTokens(descendIntoTrivia: false).Where(IsStringText))
        {
            int index = token.Text.IndexOf(placeholder, StringComparison.Ordinal);
            if (index >= 0)
            {
                return Location.Create(token.SyntaxTree!, new TextSpan(token.SpanStart + index, placeholder.Length));
            }
        }

        return argument.Value.Syntax.GetLocation();
    }

    private static bool IsStringText(SyntaxToken token) =>
        token.IsKind(SyntaxKind.StringLiteralToken)
        || token.IsKind(SyntaxKind.SingleLineRawStringLiteralToken)
        || token.IsKind(SyntaxKind.MultiLineRawStringLiteralToken)
        || token.IsKind(SyntaxKind.InterpolatedStringTextToken);
}

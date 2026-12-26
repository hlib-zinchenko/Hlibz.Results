using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Hlibz.Results.Generators;

/// <summary>
/// <c>HRES008</c>: a minimal API endpoint, a controller action or an MCP tool that returns a
/// <c>Result</c> nothing converts, which goes out as a success (a <c>200</c>) even when it failed.
/// An endpoint is reported only when its route builder can be followed to the
/// <c>WebApplication</c> with nothing on the way that may convert: a route group that is a
/// parameter, an endpoint filter or an extension method that isn't known is left alone.
/// </summary>
internal sealed class UnconvertedResults
{
    private const string EndpointFix =
        "add WithResultResponses() to it or to its route group, or return ToHttpResult()";

    private const string ActionFix = "return ToActionResult()";

    private const string ToolFix = "return ValueOrThrow(), or call ThrowIfFailed()";

    private readonly INamedTypeSymbol _result;
    private readonly HashSet<INamedTypeSymbol> _wrappers;
    private readonly INamedTypeSymbol? _conventions;
    private readonly INamedTypeSymbol? _webApplication;
    private readonly INamedTypeSymbol? _routeBuilderExtensions;
    private readonly INamedTypeSymbol? _controllerBase;
    private readonly INamedTypeSymbol? _controller;
    private readonly INamedTypeSymbol? _nonController;
    private readonly INamedTypeSymbol? _nonAction;
    private readonly INamedTypeSymbol? _tool;

    private UnconvertedResults(INamedTypeSymbol result, Compilation compilation, bool http, bool mcp)
    {
        _result = result;
        _wrappers = new HashSet<INamedTypeSymbol>(
            new[]
            {
                "System.Threading.Tasks.Task`1",
                "System.Threading.Tasks.ValueTask`1",
                "Microsoft.AspNetCore.Mvc.ActionResult`1",
            }.Select(compilation.GetTypeByMetadataName).OfType<INamedTypeSymbol>(),
            SymbolEqualityComparer.Default);
        if (http)
        {
            _conventions = compilation.GetTypeByMetadataName(ConventionsName);
            _webApplication = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Builder.WebApplication");
            _routeBuilderExtensions = compilation.GetTypeByMetadataName(
                "Microsoft.AspNetCore.Builder.EndpointRouteBuilderExtensions");
            _controllerBase = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Mvc.ControllerBase");
            _controller = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Mvc.ControllerAttribute");
            _nonController = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Mvc.NonControllerAttribute");
            _nonAction = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Mvc.NonActionAttribute");
        }

        if (mcp)
        {
            _tool = compilation.GetTypeByMetadataName("ModelContextProtocol.Server.McpServerToolAttribute");
        }
    }

    private static string ConventionsName => "Hlibz.Results.AspNetCore.ResultEndpointConventionBuilderExtensions";

    /// <summary>
    /// Finds what the rule needs in <paramref name="compilation"/>.
    /// </summary>
    /// <param name="compilation">The compilation.</param>
    /// <param name="symbols">Its Hlibz.Results types.</param>
    /// <returns>
    /// The rule, or <see langword="null"/> when the compilation references neither
    /// Hlibz.Results.AspNetCore nor Hlibz.Results.Mcp: then something else converts its results.
    /// </returns>
    public static UnconvertedResults? For(Compilation compilation, ErrorSymbols symbols)
    {
        bool http = compilation.GetTypeByMetadataName(ConventionsName) is not null;
        bool mcp = symbols.ToolErrorOptions is not null;
        return symbols.Result is { } result && (http || mcp)
            ? new UnconvertedResults(result, compilation, http, mcp)
            : null;
    }

    /// <summary>
    /// Reports a controller action or an MCP tool whose return type is a result.
    /// </summary>
    /// <param name="context">The method's context.</param>
    public void AnalyzeMethod(SymbolAnalysisContext context)
    {
        IMethodSymbol method = (IMethodSymbol)context.Symbol;
        if (method.MethodKind != MethodKind.Ordinary || !IsResult(method.ReturnType))
        {
            return;
        }

        if (HasAttribute(method, _tool))
        {
            Report(context.ReportDiagnostic, method.Locations[0], "MCP tool", method.ReturnType, ToolFix);
        }
        else if (IsAction(method))
        {
            Report(context.ReportDiagnostic, method.Locations[0], "controller action", method.ReturnType, ActionFix);
        }
    }

    /// <summary>
    /// Reports a <c>MapGet</c> (or any <c>Map…</c>) call whose handler returns a result that
    /// surely isn't converted.
    /// </summary>
    /// <param name="context">The call's context.</param>
    public void AnalyzeInvocation(OperationAnalysisContext context)
    {
        IInvocationOperation invocation = (IInvocationOperation)context.Operation;
        if (_webApplication is null
            || !IsRouteBuilderExtension(invocation.TargetMethod)
            || invocation.Arguments.FirstOrDefault(argument => argument.Parameter?.Name == "handler") is not { } handler
            || ReturnTypeOf(handler.Value) is not { } returned
            || !IsResult(returned)
            || FirstArgumentOf(invocation) is not { } routeBuilder)
        {
            return;
        }

        IOperation root = invocation;
        while (root.Parent is { } parent)
        {
            root = parent;
        }

        HashSet<ILocalSymbol> seen = new(SymbolEqualityComparer.Default);
        if (IsLeftAsIs(invocation, root, seen) && ComesFromTheAppAsIs(routeBuilder, root, seen))
        {
            Report(context.ReportDiagnostic, NameLocationOf(invocation), "endpoint", returned, EndpointFix);
        }
    }

    private static void Report(
        Action<Diagnostic> report,
        Location location,
        string what,
        ITypeSymbol returned,
        string fix) =>
        report(Diagnostic.Create(
            ErrorAnalyzer.UnconvertedResult,
            location,
            what,
            returned.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
            fix));

    private static ITypeSymbol? ReturnTypeOf(IOperation handler)
    {
        IOperation value = WithoutConversions(handler);
        if (value is IDelegateCreationOperation creation)
        {
            value = WithoutConversions(creation.Target);
        }

        return value switch
        {
            IAnonymousFunctionOperation lambda => lambda.Symbol.ReturnType,
            IMethodReferenceOperation method => method.Method.ReturnType,
            _ => (value.Type as INamedTypeSymbol)?.DelegateInvokeMethod?.ReturnType,
        };
    }

    private static IOperation WithoutConversions(IOperation operation)
    {
        while (operation is IConversionOperation { OperatorMethod: null } conversion)
        {
            operation = conversion.Operand;
        }

        return operation;
    }

    private static IOperation? FirstArgumentOf(IInvocationOperation invocation) =>
        invocation.TargetMethod.IsExtensionMethod
            ? invocation.Arguments.FirstOrDefault(argument => argument.Parameter?.Ordinal == 0)?.Value
            : null;

    private static Location NameLocationOf(IInvocationOperation invocation) =>
        invocation.Syntax is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax member }
            ? member.Name.GetLocation()
            : invocation.Syntax.GetLocation();

    private static bool HasAttribute(ISymbol symbol, INamedTypeSymbol? attribute) =>
        attribute is not null
        && symbol.GetAttributes().Any(candidate => IsOrDerivesFrom(candidate.AttributeClass, attribute));

    private static bool IsOrDerivesFrom(ITypeSymbol? type, INamedTypeSymbol? baseType) =>
        baseType is not null
        && BasesOf(type).Any(current => SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, baseType));

    private static IEnumerable<ITypeSymbol> BasesOf(ITypeSymbol? type)
    {
        for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            yield return current;
        }
    }

    private bool IsResult(ITypeSymbol type)
    {
        while (type is INamedTypeSymbol { TypeArguments.Length: 1 } named && _wrappers.Contains(named.OriginalDefinition))
        {
            type = named.TypeArguments[0];
        }

        return IsOrDerivesFrom(type, _result);
    }

    // As ASP.NET Core finds them, an abstract base controller's actions included.
    private bool IsAction(IMethodSymbol method)
    {
        if (_controllerBase is null
            || method is not { DeclaredAccessibility: Accessibility.Public, IsStatic: false, IsGenericMethod: false }
            || method.ContainingType is not { DeclaredAccessibility: Accessibility.Public, ContainingType: null } type
            || !(IsOrDerivesFrom(type, _controllerBase) || BasesOf(type).Any(current => HasAttribute(current, _controller)))
            || BasesOf(type).Any(current => HasAttribute(current, _nonController)))
        {
            return false;
        }

        for (IMethodSymbol? current = method; current is not null; current = current.OverriddenMethod)
        {
            if (HasAttribute(current, _nonAction))
            {
                return false;
            }
        }

        return true;
    }

    private bool IsRouteBuilderExtension(IMethodSymbol method) =>
        SymbolEqualityComparer.Default.Equals(method.ContainingType, _routeBuilderExtensions);

    /// <summary>
    /// Gets whether <paramref name="method"/> surely doesn't convert the endpoint's results: it is
    /// ASP.NET Core's or Hlibz.Results.AspNetCore's own, and neither an endpoint filter nor
    /// <c>WithResultResponses</c>/<c>WithResultEnvelopes</c>.
    /// </summary>
    private bool IsHarmless(IMethodSymbol method) =>
        SymbolEqualityComparer.Default.Equals(method.ContainingType, _conventions)
            ? method.Name is not ("WithResultResponses" or "WithResultEnvelopes")
            : method.ContainingAssembly.Name.StartsWith("Microsoft.AspNetCore.", StringComparison.Ordinal)
              && !method.Name.StartsWith("AddEndpointFilter", StringComparison.Ordinal);

    /// <summary>
    /// Follows an endpoint or route group <paramref name="builder"/> through the calls chained on
    /// it, and through the local it is kept in: <see langword="true"/> when all of them are
    /// harmless and it goes nowhere else.
    /// </summary>
    private bool IsLeftAsIs(IOperation builder, IOperation root, HashSet<ILocalSymbol> seen)
    {
        IOperation current = builder;
        while (true)
        {
            switch (current.Parent)
            {
                case IExpressionStatementOperation:
                    return true;
                case IConversionOperation { OperatorMethod: null }:
                case ISimpleAssignmentOperation { Target: IDiscardOperation }:
                    current = current.Parent;
                    break;
                case IArgumentOperation { Parameter.Ordinal: 0, Parent: IInvocationOperation call }
                    when call.TargetMethod.IsExtensionMethod:
                    if (IsRouteBuilderExtension(call.TargetMethod))
                    {
                        // Another endpoint or group on this group.
                        return true;
                    }

                    if (!IsHarmless(call.TargetMethod))
                    {
                        return false;
                    }

                    current = call;
                    break;
                case IVariableInitializerOperation { Parent: IVariableDeclaratorOperation declarator }:
                    return seen.Add(declarator.Symbol) && IsLocalLeftAsIs(declarator.Symbol, root, seen);
                default:
                    return false;
            }
        }
    }

    private bool IsLocalLeftAsIs(ILocalSymbol local, IOperation root, HashSet<ILocalSymbol> seen) =>
        root.Descendants()
            .OfType<ILocalReferenceOperation>()
            .Where(reference => SymbolEqualityComparer.Default.Equals(reference.Local, local))
            .All(reference => IsLeftAsIs(reference, root, seen));

    /// <summary>
    /// Follows a <paramref name="routeBuilder"/> back to the <c>WebApplication</c>, which has no
    /// conventions of its own: <see langword="true"/> when it gets there through route groups that
    /// convert nothing.
    /// </summary>
    private bool ComesFromTheAppAsIs(IOperation routeBuilder, IOperation root, HashSet<ILocalSymbol> seen)
    {
        IOperation? current = routeBuilder;
        while (current is not null)
        {
            current = WithoutConversions(current);
            if (IsOrDerivesFrom(current.Type, _webApplication))
            {
                return true;
            }

            switch (current)
            {
                case IInvocationOperation call when IsRouteBuilderExtension(call.TargetMethod) || IsHarmless(call.TargetMethod):
                    current = FirstArgumentOf(call);
                    break;
                case ILocalReferenceOperation { Local: { } local } when seen.Add(local) && IsLocalLeftAsIs(local, root, seen):
                    current = root.Descendants()
                        .OfType<IVariableDeclaratorOperation>()
                        .FirstOrDefault(declarator => SymbolEqualityComparer.Default.Equals(declarator.Symbol, local))
                        ?.Initializer?.Value;
                    break;
                default:
                    return false;
            }
        }

        return false;
    }
}

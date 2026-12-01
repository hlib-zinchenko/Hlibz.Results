using Hlibz.Results.Mcp.Internal;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Hlibz.Results.Mcp;

/// <summary>
/// Tool errors in a call-tool filter: fail a call without throwing, and read which error a call
/// failed with.
/// </summary>
/// <example>
/// <code>
/// builder.Services.AddMcpServer()
///     .WithRequestFilters(filters => filters.AddCallToolFilter(next => async (context, cancellationToken) =>
///     {
///         if (!Allowed(context))
///         {
///             return context.CreateToolError(new Forbidden());
///         }
///
///         CallToolResult result = await next(context, cancellationToken);
///         logger.LogInformation("{Tool}: {Code}", context.Params?.Name, context.GetToolError()?.Code ?? "ok");
///         return result;
///     }))
///     .WithToolsFromAssembly()
///     .WithToolErrors(errors => errors.Guide&lt;Forbidden&gt;("..."));
/// </code>
/// </example>
public static class ToolErrorContextExtensions
{
    private const string ItemKey = "Hlibz.Results.Mcp.ToolError";

    /// <summary>
    /// Gets the error the call failed with: one a tool threw as a <see cref="ToolErrorException"/>
    /// that <see cref="McpServerBuilderToolErrorExtensions.WithToolErrors"/> turned into a tool
    /// error, or one a filter passed to <see cref="CreateToolError"/>. A filter registered before
    /// <c>WithToolErrors</c> reads it after its <c>next</c> returns; one registered after it sees
    /// a tool's <see cref="ToolErrorException"/> instead.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <returns>The error, or <see langword="null"/> while the call hasn't failed with one.</returns>
    public static Error? GetToolError(this RequestContext<CallToolRequestParams> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Items.TryGetValue(ItemKey, out object? error) ? error as Error : null;
    }

    /// <summary>
    /// Fails the call with <paramref name="error"/> as a tool error, the result
    /// <see cref="McpServerBuilderToolErrorExtensions.WithToolErrors"/> sends for it (code,
    /// guidance, details), wherever the filter is registered: return it instead of calling
    /// <c>next</c>. Without <c>WithToolErrors</c> the text is the error's code and message.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="error">The failure.</param>
    /// <returns>The tool error.</returns>
    public static CallToolResult CreateToolError(this RequestContext<CallToolRequestParams> context, Error error)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(error);
        ToolErrorOptions options = context.Services?.GetService<IOptions<ToolErrorOptions>>()?.Value ?? new();
        CallToolResult result = ToolErrorResults.Create(error, options);
        context.Items[ItemKey] = error;
        options.OnError?.Invoke(context, error, result);
        return result;
    }
}

namespace Hlibz.Results.Mcp.Internal;

/// <summary>Turns a tool's <see cref="ToolErrorException"/> into a failed tool result with guidance.</summary>
internal static class ToolErrorFilter
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Create(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (context, cancellationToken) =>
        {
            try
            {
                return await next(context, cancellationToken).ConfigureAwait(false);
            }
            catch (ToolErrorException failure)
            {
                return context.CreateToolError(failure.Error);
            }
        };
}

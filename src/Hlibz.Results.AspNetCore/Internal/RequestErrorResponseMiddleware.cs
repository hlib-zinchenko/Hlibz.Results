namespace Hlibz.Results.AspNetCore.Internal;

/// <summary>
/// Answers a <see cref="BadHttpRequestException"/> with <see cref="ValidationFailed"/>, and an
/// abandoned request with <c>499</c>.
/// </summary>
/// <param name="next">The rest of the pipeline.</param>
internal sealed class RequestErrorResponseMiddleware(RequestDelegate next)
{
    /// <summary>The key of a body that is missing or can't be read as a whole.</summary>
    internal const string BodyKey = "body";

    /// <summary>The key of anything else that couldn't be bound (a route or query value).</summary>
    internal const string RequestKey = "request";

    private const string JsonPathSuffix = " Path:";

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // Nobody is left to read a body (and writing one would throw on the cancelled token):
            // record 499, as ExceptionHandlerMiddleware does.
            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            }
        }
        catch (BadHttpRequestException exception) when (!context.Response.HasStarted)
        {
            (string key, string message) = Describe(exception);
            await context.Response.WriteErrorAsync(
                    Result.Failure(new ValidationFailed(
                        new Dictionary<string, string[]>(StringComparer.Ordinal) { [key] = [message] })),
                    context.RequestAborted)
                .ConfigureAwait(false);
        }
    }

    /// <summary>The validation key and message for a request that couldn't be bound.</summary>
    /// <param name="exception">What binding threw.</param>
    /// <returns>The key and its message.</returns>
    internal static (string Key, string Message) Describe(BadHttpRequestException exception)
    {
        if (exception.InnerException is JsonException json)
        {
            // "... Path: $.costs[0].value | LineNumber: 0 | BytePositionInLine: 42.": the path is
            // the key already, so the message keeps only what went wrong.
            int suffix = json.Message.IndexOf(JsonPathSuffix, StringComparison.Ordinal);
            string message = suffix < 0 ? json.Message : json.Message[..suffix].Trim();
            string? path = json.Path?.TrimStart('$', '.');
            return (string.IsNullOrEmpty(path) ? BodyKey : path, message);
        }

        bool isBody = exception.Message.Contains("body", StringComparison.OrdinalIgnoreCase);
        return (isBody ? BodyKey : RequestKey, exception.Message);
    }
}

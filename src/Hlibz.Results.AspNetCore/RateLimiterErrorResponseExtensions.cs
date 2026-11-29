using System.Globalization;
using System.Threading.RateLimiting;

using Microsoft.AspNetCore.RateLimiting;

namespace Hlibz.Results.AspNetCore;

/// <summary>
/// Makes ASP.NET Core's rate limiter answer a rejected request like every other failure.
/// </summary>
public static class RateLimiterErrorResponseExtensions
{
    /// <summary>
    /// Answers every request the rate limiter rejects with the ambient <see cref="RateLimited"/>
    /// (<c>429 rate_limited</c> unless <see cref="ResultHttpOptions.StatusCodes"/> maps it
    /// elsewhere) in the API's error body (<see cref="ErrorResponse"/>, or the envelope), with a
    /// <c>Retry-After</c> header in whole seconds when the limiter knows when to retry. Replaces
    /// any <see cref="RateLimiterOptions.OnRejected"/> already set.
    /// </summary>
    /// <param name="options">The rate limiter's options.</param>
    /// <param name="onRejected">
    /// Runs first for each rejection, such as logging it; it may not write the response.
    /// </param>
    /// <returns>The same <paramref name="options"/>, for chaining.</returns>
    /// <example>
    /// <code>
    /// builder.Services.AddRateLimiter(limiter =&gt; limiter
    ///     .UseErrorResponses()
    ///     .AddFixedWindowLimiter("login", window =&gt; ...));
    /// </code>
    /// </example>
    public static RateLimiterOptions UseErrorResponses(
        this RateLimiterOptions options,
        Action<OnRejectedContext>? onRejected = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = (context, cancellationToken) =>
        {
            onRejected?.Invoke(context);
            HttpResponse response = context.HttpContext.Response;
            if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
            {
                response.Headers.RetryAfter =
                    ((long)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            }

            return new ValueTask(
                response.WriteErrorAsync(Result.Failure(new RateLimited()), cancellationToken));
        };
        return options;
    }
}

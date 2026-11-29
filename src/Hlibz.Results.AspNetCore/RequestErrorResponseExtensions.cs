using Hlibz.Results.AspNetCore.Internal;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Hlibz.Results.AspNetCore;

/// <summary>
/// Answers a request a minimal API can't bind (a malformed JSON body, a value of the wrong type)
/// with the ambient <see cref="ValidationFailed"/> in the API's error body, instead of ASP.NET
/// Core's bodiless <c>400</c>.
/// </summary>
public static class RequestErrorResponseExtensions
{
    /// <summary>
    /// Makes minimal APIs throw on a request they can't bind in every environment
    /// (<see cref="RouteHandlerOptions.ThrowOnBadRequest"/>; ASP.NET Core does only in
    /// Development and otherwise writes an empty <c>400</c>), for
    /// <see cref="UseRequestErrorResponses"/> to answer. Call both.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same <paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddRequestErrorResponses(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
        services.AddSingleton<RequestErrorResponsesMarker>();
        return services;
    }

    /// <summary>
    /// Adds the middleware that answers a request that couldn't be bound with
    /// <see cref="ValidationFailed"/> (<c>400 validation_failed</c>): keyed by the JSON path that
    /// failed (<c>costs[0].value</c>), as the API names it, or <c>body</c> when the body as a whole
    /// is missing or unreadable, or <c>request</c> for anything else. A request the client
    /// abandoned is recorded as <c>499</c>, with no body. Every other exception passes through.
    /// </summary>
    /// <remarks>
    /// Add it early, inside any request logging that should record the final status, and before
    /// the endpoints. Needs <see cref="AddRequestErrorResponses"/>, without which minimal APIs
    /// throw on a bad request only in Development.
    /// </remarks>
    /// <param name="app">The application builder.</param>
    /// <returns>The same <paramref name="app"/>, for chaining.</returns>
    /// <exception cref="InvalidOperationException">
    /// <see cref="AddRequestErrorResponses"/> wasn't called.
    /// </exception>
    public static IApplicationBuilder UseRequestErrorResponses(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (app.ApplicationServices.GetService<RequestErrorResponsesMarker>() is null)
        {
            throw new InvalidOperationException(
                $"Call services.{nameof(AddRequestErrorResponses)}() too: without it minimal APIs "
                + "throw on a request they can't bind only in Development, and write an empty 400 "
                + "everywhere else.");
        }

        return app.UseMiddleware<RequestErrorResponseMiddleware>();
    }
}

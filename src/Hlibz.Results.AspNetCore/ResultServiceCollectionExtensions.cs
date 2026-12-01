using System.Reflection;

using Hlibz.Results.AspNetCore.Internal;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Hlibz.Results.AspNetCore;

/// <summary>
/// Registers the result-to-HTTP conventions.
/// </summary>
public static class ResultServiceCollectionExtensions
{
    /// <summary>
    /// Configures how results are written (<see cref="ResultHttpOptions"/>) and makes the
    /// authorization gate's <c>401</c>/<c>403</c> carry the same error body as every other
    /// failure. Replaces any other <see cref="IAuthorizationMiddlewareResultHandler"/>. Also adds
    /// the System.Text.Json metadata of <see cref="ErrorResponse"/> and
    /// <see cref="ResultEnvelope"/>, generated at compile time, to the app's JSON options (after
    /// its own resolvers), so they serialize under Native AOT.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Changes to the default options, if any.</param>
    /// <returns>The same <paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddResultErrorResponses(
        this IServiceCollection services,
        Action<ResultHttpOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        OptionsBuilder<ResultHttpOptions> builder = services.AddOptions<ResultHttpOptions>();
        if (configure is not null)
        {
            builder.Configure(configure);
        }

        services.AddSingleton<
            IAuthorizationMiddlewareResultHandler,
            ErrorResponseAuthorizationResultHandler>();

        // The error body and built-in envelope's metadata, generated at compile time, after the
        // app's own resolvers: what lets them serialize under Native AOT.
        services.ConfigureHttpJsonOptions(json =>
            json.SerializerOptions.TypeInfoResolverChain.Add(ResultsJsonContext.Default));
        services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(json =>
            json.JsonSerializerOptions.TypeInfoResolverChain.Add(ResultsJsonContext.Default));
        return services;
    }

    /// <summary>
    /// Registers the default <see cref="IErrorCodeCatalog"/>: every <see cref="Error"/> type
    /// declared in <paramref name="assemblies"/>, scanned now so duplicate codes fail at startup.
    /// Resolve it as a plain <see cref="IErrorCodeCatalog"/>, or publish it with
    /// <see cref="ErrorCodeEndpointRouteBuilderExtensions.MapErrorCodes"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="assemblies">The assemblies declaring the error codes; every one the app is built
    /// with: <see cref="ErrorCodeCatalog.ReferencedBy"/>.</param>
    /// <returns>The same <paramref name="services"/>, for chaining.</returns>
    /// <exception cref="InvalidOperationException">Two error codes share a code.</exception>
    /// <exception cref="ArgumentException">No assemblies are given.</exception>
    public static IServiceCollection AddErrorCodeCatalog(
        this IServiceCollection services,
        params IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IErrorCodeCatalog>(CreateValidated(assemblies));
    }

    /// <summary>
    /// Registers a named <see cref="IErrorCodeCatalog"/> of the error codes declared in
    /// <paramref name="assemblies"/>, so each app or audience can publish only its own codes, e.g.
    /// a public catalog of the user-facing modules and an <c>"admin"</c> one that adds the admin
    /// modules. The same assembly may be in several catalogs. Resolve it as a keyed service
    /// (<c>[FromKeyedServices("admin")] IErrorCodeCatalog</c>) or publish it with
    /// <c>MapErrorCodes(pattern, "admin")</c>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="name">The catalog's name, its service key.</param>
    /// <param name="assemblies">The assemblies declaring the error codes; every one the app is built
    /// with: <see cref="ErrorCodeCatalog.ReferencedBy"/>.</param>
    /// <returns>The same <paramref name="services"/>, for chaining.</returns>
    /// <exception cref="InvalidOperationException">Two error codes in the catalog share a code.</exception>
    /// <exception cref="ArgumentException">No assemblies are given.</exception>
    public static IServiceCollection AddErrorCodeCatalog(
        this IServiceCollection services,
        string name,
        params IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // Keyed services can't be listed, so the name is kept for whatever must find every
        // catalog: the build-time error code files.
        return services
            .AddKeyedSingleton<IErrorCodeCatalog>(name, CreateValidated(assemblies))
            .AddSingleton(new ErrorCodeCatalogName(name));
    }

    private static ErrorCodeCatalog CreateValidated(IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        Assembly[] declaring = [.. assemblies];
        if (declaring.Length == 0)
        {
            throw new ArgumentException(
                "Pass the assemblies declaring the error codes, or ErrorCodeCatalog.ReferencedBy(typeof(Program).Assembly) "
                + "for every one the app is built with; without any, the catalog lists only the ambient errors.",
                nameof(assemblies));
        }

        ErrorCodeCatalog catalog = new(declaring);
        catalog.Validate();
        return catalog;
    }
}

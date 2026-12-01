using System.Runtime.CompilerServices;

namespace Hlibz.Results;

/// <summary>
/// Chains results: run the next step only when the previous one succeeded, passing any failure
/// on unchanged.
/// </summary>
public static class ResultExtensions
{
    /// <summary>
    /// Transforms the value of a successful result; a failure is passed on unchanged.
    /// </summary>
    /// <typeparam name="TSource">The type of the value.</typeparam>
    /// <typeparam name="TDestination">The type of the transformed value.</typeparam>
    /// <param name="result">The result to transform.</param>
    /// <param name="map">The transformation, called only on success.</param>
    /// <returns>The transformed value, or the same failure.</returns>
    public static Result<TDestination> Map<TSource, TDestination>(
        this Result<TSource> result,
        Func<TSource, TDestination> map)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(map);
        return result.IsSuccess
            ? Result<TDestination>.Success(map(result.Value))
            : Result<TDestination>.Failure(result.Error);
    }

    /// <summary>
    /// Transforms the value of a successful result, keeping its error set; a failure is passed
    /// on unchanged.
    /// </summary>
    /// <typeparam name="TSource">The type of the value.</typeparam>
    /// <typeparam name="TDestination">The type of the transformed value.</typeparam>
    /// <typeparam name="TError">The error set.</typeparam>
    /// <param name="result">The result to transform.</param>
    /// <param name="map">The transformation, called only on success.</param>
    /// <returns>The transformed value, or the same failure.</returns>
    public static Result<TDestination, TError> Map<TSource, TDestination, TError>(
        this Result<TSource, TError> result,
        Func<TSource, TDestination> map)
        where TError : struct, IUnion
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(map);
        return result.IsSuccess
            ? Result<TDestination, TError>.Success(map(result.Value))
            : Result<TDestination, TError>.Failure(result.Error);
    }

    /// <summary>
    /// Transforms the value of a successful result once the task completes; a failure is passed
    /// on unchanged.
    /// </summary>
    /// <typeparam name="TSource">The type of the value.</typeparam>
    /// <typeparam name="TDestination">The type of the transformed value.</typeparam>
    /// <param name="resultTask">The pending result to transform.</param>
    /// <param name="map">The transformation, called only on success.</param>
    /// <returns>The transformed value, or the same failure.</returns>
    public static async Task<Result<TDestination>> MapAsync<TSource, TDestination>(
        this Task<Result<TSource>> resultTask,
        Func<TSource, TDestination> map)
    {
        ArgumentNullException.ThrowIfNull(resultTask);
        Result<TSource> result = await resultTask.ConfigureAwait(false);
        return result.Map(map);
    }

    /// <summary>
    /// Transforms the value of a successful result once the task completes, keeping its error
    /// set; a failure is passed on unchanged.
    /// </summary>
    /// <typeparam name="TSource">The type of the value.</typeparam>
    /// <typeparam name="TDestination">The type of the transformed value.</typeparam>
    /// <typeparam name="TError">The error set.</typeparam>
    /// <param name="resultTask">The pending result to transform.</param>
    /// <param name="map">The transformation, called only on success.</param>
    /// <returns>The transformed value, or the same failure.</returns>
    public static async Task<Result<TDestination, TError>> MapAsync<TSource, TDestination, TError>(
        this Task<Result<TSource, TError>> resultTask,
        Func<TSource, TDestination> map)
        where TError : struct, IUnion
    {
        ArgumentNullException.ThrowIfNull(resultTask);
        Result<TSource, TError> result = await resultTask.ConfigureAwait(false);
        return result.Map(map);
    }

    /// <summary>
    /// Runs the next step on the value of a successful result; a failure is passed on unchanged.
    /// </summary>
    /// <typeparam name="TSource">The type of the value.</typeparam>
    /// <typeparam name="TDestination">The type of the next step's value.</typeparam>
    /// <param name="result">The result to continue from.</param>
    /// <param name="next">The next step, called only on success.</param>
    /// <returns>The next step's result, or the same failure.</returns>
    public static Result<TDestination> Bind<TSource, TDestination>(
        this Result<TSource> result,
        Func<TSource, Result<TDestination>> next)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(next);
        return result.IsSuccess ? next(result.Value) : Result<TDestination>.Failure(result.Error);
    }

    /// <summary>
    /// Runs the next step on the value of a successful result; a failure is passed on unchanged.
    /// The next step's error set may be larger: the build checks it lists every error of this
    /// one (HRES005).
    /// </summary>
    /// <typeparam name="TSource">The type of the value.</typeparam>
    /// <typeparam name="TDestination">The type of the next step's value.</typeparam>
    /// <typeparam name="TError">This result's error set.</typeparam>
    /// <typeparam name="TDestinationError">The next step's error set: this one, or one that lists all its errors.</typeparam>
    /// <param name="result">The result to continue from.</param>
    /// <param name="next">The next step, called only on success.</param>
    /// <returns>The next step's result, or the same failure.</returns>
    public static Result<TDestination, TDestinationError> Bind<TSource, TDestination, TError, TDestinationError>(
        this Result<TSource, TError> result,
        Func<TSource, Result<TDestination, TDestinationError>> next)
        where TError : struct, IUnion
        where TDestinationError : struct, IUnion
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(next);
        return result.IsSuccess
            ? next(result.Value)
            : Result<TDestination, TDestinationError>.Failure(result.Error);
    }

    /// <summary>
    /// Runs the next step after a successful result; a failure is passed on unchanged.
    /// </summary>
    /// <typeparam name="TDestination">The type of the next step's value.</typeparam>
    /// <param name="result">The result to continue from.</param>
    /// <param name="next">The next step, called only on success.</param>
    /// <returns>The next step's result, or the same failure.</returns>
    public static Result<TDestination> Bind<TDestination>(
        this Result result,
        Func<Result<TDestination>> next)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(next);
        return result.IsSuccess ? next() : Result<TDestination>.Failure(result.Error);
    }

    /// <summary>
    /// Runs an asynchronous next step on the value of a successful result; a failure is passed
    /// on unchanged.
    /// </summary>
    /// <typeparam name="TSource">The type of the value.</typeparam>
    /// <typeparam name="TDestination">The type of the next step's value.</typeparam>
    /// <param name="result">The result to continue from.</param>
    /// <param name="next">The next step, called only on success.</param>
    /// <returns>The next step's result, or the same failure.</returns>
    public static Task<Result<TDestination>> BindAsync<TSource, TDestination>(
        this Result<TSource> result,
        Func<TSource, Task<Result<TDestination>>> next)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(next);
        return result.IsSuccess ? next(result.Value) : Task.FromResult(Result<TDestination>.Failure(result.Error));
    }

    /// <summary>
    /// Runs the next step on the value of a successful result once the task completes; a failure
    /// is passed on unchanged.
    /// </summary>
    /// <typeparam name="TSource">The type of the value.</typeparam>
    /// <typeparam name="TDestination">The type of the next step's value.</typeparam>
    /// <param name="resultTask">The pending result to continue from.</param>
    /// <param name="next">The next step, called only on success.</param>
    /// <returns>The next step's result, or the same failure.</returns>
    public static async Task<Result<TDestination>> BindAsync<TSource, TDestination>(
        this Task<Result<TSource>> resultTask,
        Func<TSource, Result<TDestination>> next)
    {
        ArgumentNullException.ThrowIfNull(resultTask);
        Result<TSource> result = await resultTask.ConfigureAwait(false);
        return result.Bind(next);
    }

    /// <summary>
    /// Runs an asynchronous next step on the value of a successful result once the task
    /// completes; a failure is passed on unchanged.
    /// </summary>
    /// <typeparam name="TSource">The type of the value.</typeparam>
    /// <typeparam name="TDestination">The type of the next step's value.</typeparam>
    /// <param name="resultTask">The pending result to continue from.</param>
    /// <param name="next">The next step, called only on success.</param>
    /// <returns>The next step's result, or the same failure.</returns>
    public static async Task<Result<TDestination>> BindAsync<TSource, TDestination>(
        this Task<Result<TSource>> resultTask,
        Func<TSource, Task<Result<TDestination>>> next)
    {
        ArgumentNullException.ThrowIfNull(resultTask);
        Result<TSource> result = await resultTask.ConfigureAwait(false);
        return await result.BindAsync(next).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs an asynchronous next step on the value of a successful result; a failure is passed
    /// on unchanged. The next step's error set may be larger: the build checks it lists every
    /// error of this one (HRES005).
    /// </summary>
    /// <typeparam name="TSource">The type of the value.</typeparam>
    /// <typeparam name="TDestination">The type of the next step's value.</typeparam>
    /// <typeparam name="TError">This result's error set.</typeparam>
    /// <typeparam name="TDestinationError">The next step's error set: this one, or one that lists all its errors.</typeparam>
    /// <param name="result">The result to continue from.</param>
    /// <param name="next">The next step, called only on success.</param>
    /// <returns>The next step's result, or the same failure.</returns>
    public static Task<Result<TDestination, TDestinationError>> BindAsync<TSource, TDestination, TError, TDestinationError>(
        this Result<TSource, TError> result,
        Func<TSource, Task<Result<TDestination, TDestinationError>>> next)
        where TError : struct, IUnion
        where TDestinationError : struct, IUnion
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(next);
        return result.IsSuccess
            ? next(result.Value)
            : Task.FromResult(Result<TDestination, TDestinationError>.Failure(result.Error));
    }

    /// <summary>
    /// Runs the next step on the value of a successful result once the task completes; a
    /// failure is passed on unchanged. The next step's error set may be larger: the build checks
    /// it lists every error of this one (HRES005).
    /// </summary>
    /// <typeparam name="TSource">The type of the value.</typeparam>
    /// <typeparam name="TDestination">The type of the next step's value.</typeparam>
    /// <typeparam name="TError">This result's error set.</typeparam>
    /// <typeparam name="TDestinationError">The next step's error set: this one, or one that lists all its errors.</typeparam>
    /// <param name="resultTask">The pending result to continue from.</param>
    /// <param name="next">The next step, called only on success.</param>
    /// <returns>The next step's result, or the same failure.</returns>
    public static async Task<Result<TDestination, TDestinationError>> BindAsync<TSource, TDestination, TError, TDestinationError>(
        this Task<Result<TSource, TError>> resultTask,
        Func<TSource, Result<TDestination, TDestinationError>> next)
        where TError : struct, IUnion
        where TDestinationError : struct, IUnion
    {
        ArgumentNullException.ThrowIfNull(resultTask);
        Result<TSource, TError> result = await resultTask.ConfigureAwait(false);
        return result.Bind(next);
    }

    /// <summary>
    /// Runs an asynchronous next step on the value of a successful result once the task
    /// completes; a failure is passed on unchanged. The next step's error set may be larger: the
    /// build checks it lists every error of this one (HRES005).
    /// </summary>
    /// <typeparam name="TSource">The type of the value.</typeparam>
    /// <typeparam name="TDestination">The type of the next step's value.</typeparam>
    /// <typeparam name="TError">This result's error set.</typeparam>
    /// <typeparam name="TDestinationError">The next step's error set: this one, or one that lists all its errors.</typeparam>
    /// <param name="resultTask">The pending result to continue from.</param>
    /// <param name="next">The next step, called only on success.</param>
    /// <returns>The next step's result, or the same failure.</returns>
    public static async Task<Result<TDestination, TDestinationError>> BindAsync<TSource, TDestination, TError, TDestinationError>(
        this Task<Result<TSource, TError>> resultTask,
        Func<TSource, Task<Result<TDestination, TDestinationError>>> next)
        where TError : struct, IUnion
        where TDestinationError : struct, IUnion
    {
        ArgumentNullException.ThrowIfNull(resultTask);
        Result<TSource, TError> result = await resultTask.ConfigureAwait(false);
        return await result.BindAsync(next).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs an asynchronous next step after a successful result; a failure is passed on unchanged.
    /// </summary>
    /// <typeparam name="TDestination">The type of the next step's value.</typeparam>
    /// <param name="result">The result to continue from.</param>
    /// <param name="next">The next step, called only on success.</param>
    /// <returns>The next step's result, or the same failure.</returns>
    public static Task<Result<TDestination>> BindAsync<TDestination>(
        this Result result,
        Func<Task<Result<TDestination>>> next)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(next);
        return result.IsSuccess ? next() : Task.FromResult(Result<TDestination>.Failure(result.Error));
    }
}

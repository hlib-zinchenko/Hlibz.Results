namespace Hlibz.Results.Tests;

public sealed class ResultExtensionsTests
{
    [Fact]
    public void Map_WithSuccess_TransformsValue()
    {
        Result<string> result = Result<int>.Success(2).Map(value => $"#{value}");

        Assert.Equal("#2", result.Value);
    }

    [Fact]
    public void Map_WithFailure_PassesFailureOnWithoutCallingMap()
    {
        Result<string> result = Result<int>.Failure(new OrderNotFound()).Map<int, string>(
            _ => throw new InvalidOperationException("Must not run."));

        Assert.IsType<OrderNotFound>(result.Error);
    }

    [Fact]
    public void Map_WithErrorSet_KeepsTheSetAndTheDeclaredError()
    {
        Result<int, PayOrderError> paid = new OrderClosed(Guid.Empty);

        Result<string, PayOrderError> result = paid.Map(value => $"#{value}");

        Assert.IsType<OrderClosed>(result.DeclaredError?.Value);
    }

    [Fact]
    public async Task MapAsync_WithSuccess_TransformsValue()
    {
        Result<int> result = await Task.FromResult(Result<int>.Success(2)).MapAsync(v => v * 10);

        Assert.Equal(20, result.Value);
    }

    [Fact]
    public async Task MapAsync_WithErrorSet_KeepsTheSet()
    {
        Result<string, PayOrderError> result = await Task.FromResult(Result<int, PayOrderError>.Success(2))
            .MapAsync(value => $"#{value}");

        Assert.Equal("#2", result.Value);
    }

    [Fact]
    public void Bind_WithSuccess_RunsNextStep()
    {
        Result<int> result = Result<int>.Success(4)
            .Bind(value => value > 3 ? new OrderTooLarge(value, 3) : Result<int>.Success(value));

        Assert.IsType<OrderTooLarge>(result.Error);
    }

    [Fact]
    public void Bind_WithErrorSet_RunsNextStepWithTheSameSet()
    {
        Result<int, PayOrderError> result = Result<int, PayOrderError>.Success(4)
            .Bind(value => value > 3 ? new OrderNotFound() : Result<int, PayOrderError>.Success(value));

        Assert.IsType<OrderNotFound>(result.DeclaredError?.Value);
    }

    [Fact]
    public void Bind_WithLargerErrorSet_PassesTheFailureOnInIt()
    {
        Result<int, FindOrderError> found = new OrderNotFound();

        Result<string, PayOrderError> result = found.Bind(value => Result<string, PayOrderError>.Success($"#{value}"));

        Assert.IsType<OrderNotFound>(result.DeclaredError?.Value);
    }

    [Fact]
    public async Task BindAsync_WithLargerErrorSet_RunsNextStepWithIt()
    {
        Result<string, PayOrderError> result = await Task.FromResult<Result<int, FindOrderError>>(4)
            .BindAsync(value => Task.FromResult<Result<string, PayOrderError>>(new OrderClosed(Guid.Empty)));

        Assert.IsType<OrderClosed>(result.DeclaredError?.Value);
    }

    [Fact]
    public void Bind_WithNonGenericFailure_PassesFailureOn()
    {
        Result<int> result = Result.Failure(new Forbidden()).Bind(() => Result<int>.Success(1));

        Assert.IsType<Forbidden>(result.Error);
    }

    [Fact]
    public async Task BindAsync_WithSuccess_RunsAsynchronousNextStep()
    {
        Result<string> result = await Result<int>.Success(2)
            .BindAsync(value => Task.FromResult(Result<string>.Success($"#{value}")));

        Assert.Equal("#2", result.Value);
    }

    [Fact]
    public async Task BindAsync_WithFailure_PassesFailureOnWithoutCallingNext()
    {
        Result<string> result = await Result<int>.Failure(new OrderNotFound())
            .BindAsync<int, string>(_ => throw new InvalidOperationException("Must not run."));

        Assert.IsType<OrderNotFound>(result.Error);
    }

    [Fact]
    public async Task BindAsync_OnPendingResult_RunsSynchronousNextStep()
    {
        Result<int> result = await Task.FromResult(Result<int>.Success(4))
            .BindAsync(value => value > 3 ? new OrderTooLarge(value, 3) : Result<int>.Success(value));

        Assert.IsType<OrderTooLarge>(result.Error);
    }

    [Fact]
    public async Task BindAsync_OnPendingResult_RunsAsynchronousNextStep()
    {
        Result<string> result = await Task.FromResult(Result<int>.Success(2))
            .BindAsync(async value =>
            {
                await Task.Yield();
                return Result<string>.Success($"#{value}");
            });

        Assert.Equal("#2", result.Value);
    }

    [Fact]
    public async Task BindAsync_WithErrorSet_RunsNextStepWithTheSameSet()
    {
        Result<int, PayOrderError> result = await Result<int, PayOrderError>.Success(4)
            .BindAsync(value => Task.FromResult<Result<int, PayOrderError>>(
                value > 3 ? new OrderNotFound() : Result<int, PayOrderError>.Success(value)));

        Assert.IsType<OrderNotFound>(result.DeclaredError?.Value);
    }

    [Fact]
    public async Task BindAsync_OnPendingResultWithErrorSet_KeepsTheDeclaredError()
    {
        Task<Result<int, PayOrderError>> paid = Task.FromResult<Result<int, PayOrderError>>(new OrderClosed(Guid.Empty));

        Result<string, PayOrderError> synchronous = await paid
            .BindAsync(value => Result<string, PayOrderError>.Success($"#{value}"));
        Result<string, PayOrderError> asynchronous = await paid
            .BindAsync(value => Task.FromResult(Result<string, PayOrderError>.Success($"#{value}")));

        Assert.IsType<OrderClosed>(synchronous.DeclaredError?.Value);
        Assert.IsType<OrderClosed>(asynchronous.DeclaredError?.Value);
    }

    [Fact]
    public async Task BindAsync_WithNonGenericFailure_PassesFailureOn()
    {
        Result<int> result = await Result.Failure(new Forbidden())
            .BindAsync(() => Task.FromResult(Result<int>.Success(1)));

        Assert.IsType<Forbidden>(result.Error);
    }
}

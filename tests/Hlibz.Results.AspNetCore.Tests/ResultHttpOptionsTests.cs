using Microsoft.AspNetCore.Http;

namespace Hlibz.Results.AspNetCore.Tests;

public sealed class ResultHttpOptionsTests
{
    public static TheoryData<ResultStatus, int> DefaultStatusCodes => new()
    {
        { ResultStatus.Success, StatusCodes.Status200OK },
        { ResultStatus.Error, StatusCodes.Status400BadRequest },
        { ResultStatus.Invalid, StatusCodes.Status400BadRequest },
        { ResultStatus.NotFound, StatusCodes.Status404NotFound },
        { ResultStatus.Unauthorized, StatusCodes.Status401Unauthorized },
        { ResultStatus.Forbidden, StatusCodes.Status403Forbidden },
        { ResultStatus.Conflict, StatusCodes.Status409Conflict },
        { ResultStatus.Unavailable, StatusCodes.Status503ServiceUnavailable },
        { ResultStatus.TooManyRequests, StatusCodes.Status429TooManyRequests },
        { ResultStatus.PaymentRequired, StatusCodes.Status402PaymentRequired },
        { ResultStatus.Gone, StatusCodes.Status410Gone },
        { ResultStatus.PreconditionFailed, StatusCodes.Status412PreconditionFailed },
        { ResultStatus.Locked, StatusCodes.Status423Locked },
        { ResultStatus.BadGateway, StatusCodes.Status502BadGateway },
        { ResultStatus.GatewayTimeout, StatusCodes.Status504GatewayTimeout },
    };

    [Theory]
    [MemberData(nameof(DefaultStatusCodes))]
    public void StatusCodes_ByDefault_MapsTheStatusToItsCode(ResultStatus status, int expected)
    {
        Assert.Equal(expected, new ResultHttpOptions().StatusCodes[status]);
    }

    [Fact]
    public void StatusCodes_ByDefault_HaveAnEntryForEveryStatus()
    {
        Assert.Equal(
            Enum.GetValues<ResultStatus>().Order(),
            new ResultHttpOptions().StatusCodes.Keys.Order());
    }
}

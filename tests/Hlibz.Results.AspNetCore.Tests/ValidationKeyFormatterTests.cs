using System.Text.Json;

using Hlibz.Results.AspNetCore.Internal;

namespace Hlibz.Results.AspNetCore.Tests;

public sealed class ValidationKeyFormatterTests
{
    [Theory]
    [InlineData("UnitPrice", "unit_price")]
    [InlineData("Lines[0].UnitPrice", "lines[0].unit_price")]
    [InlineData("Customers[1].ShippingAddresses[2].PostalCode", "customers[1].shipping_addresses[2].postal_code")]
    [InlineData("[0].Name", "[0].name")]
    [InlineData("", "")]
    public void Format_WithSnakeCasePolicy_ConvertsEverySegment(string key, string expected)
    {
        Assert.Equal(expected, ValidationKeyFormatter.Format(key, JsonNamingPolicy.SnakeCaseLower));
    }
}

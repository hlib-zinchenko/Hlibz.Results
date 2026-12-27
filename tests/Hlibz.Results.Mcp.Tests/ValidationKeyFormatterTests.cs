using Hlibz.Results.Mcp.Internal;

namespace Hlibz.Results.Mcp.Tests;

public sealed class ValidationKeyFormatterTests
{
    [Theory]
    [InlineData("UnitPrice", "unit_price")]
    [InlineData("Lines[0].UnitPrice", "lines[0].unit_price")]
    [InlineData("Customers[1].ShippingAddresses[2].PostalCode", "customers[1].shipping_addresses[2].postal_code")]
    [InlineData("[0].Name", "[0].name")]
    [InlineData("RatesByCity['St. Louis'].UnitPrice", "rates_by_city['St. Louis'].unit_price")]
    [InlineData("RatesByCity[St. Louis].UnitPrice", "rates_by_city[St. Louis].unit_price")]
    [InlineData(@"RatesByCity['It\'s A.B'].UnitPrice", @"rates_by_city['It\'s A.B'].unit_price")]
    [InlineData(@"RatesByCity['X\'].Y'].UnitPrice", @"rates_by_city['X\'].Y'].unit_price")]
    [InlineData(@"RatesByCity['A.B\\'].UnitPrice", @"rates_by_city['A.B\\'].unit_price")]
    [InlineData("RatesByCity['It's A.B'].UnitPrice", "rates_by_city['It's A.B'].unit_price")]
    [InlineData("Rates['A.B']['C.D'][0].UnitPrice", "rates['A.B']['C.D'][0].unit_price")]
    [InlineData("['Policy No.']", "['Policy No.']")]
    [InlineData("Rates[Open.UnitPrice", "rates[Open.unit_price")]
    [InlineData("Lines..UnitPrice.", "lines..unit_price.")]
    [InlineData("", "")]
    public void Format_WithSnakeCasePolicy_ConvertsEverySegment(string key, string expected)
    {
        Assert.Equal(expected, ValidationKeyFormatter.Format(key, JsonNamingPolicy.SnakeCaseLower));
    }

    [Fact]
    public void Format_WithoutPolicy_KeepsTheKey()
    {
        Assert.Equal("Lines[0].UnitPrice", ValidationKeyFormatter.Format("Lines[0].UnitPrice", null));
    }
}

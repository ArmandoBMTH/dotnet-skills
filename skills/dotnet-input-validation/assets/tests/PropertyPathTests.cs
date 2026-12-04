using System.Text.Json;

namespace MyApp.Validation.Tests;

public sealed class PropertyPathTests
{
    [Theory]
    [InlineData("Lines[0].UnitPrice", "lines[0].unitPrice")]
    [InlineData("Address.Street", "address.street")]
    [InlineData("Matrix[1][2].Value", "matrix[1][2].value")]
    [InlineData("IOStream", "ioStream")]
    [InlineData("ID", "id")]
    [InlineData("Lines[0].SKU", "lines[0].sku")]
    [InlineData("", "")]
    public void ToJsonPath_ClrPath_ReturnsCamelCasePath(string clrPath, string expected)
    {
        Assert.Equal(expected, PropertyPath.ToJsonPath(clrPath));
    }

    [Fact]
    public void ToJsonPath_SnakeCasePolicy_ConvertsEverySegment()
    {
        Assert.Equal("order_lines[2].unit_price", PropertyPath.ToJsonPath("OrderLines[2].UnitPrice", JsonNamingPolicy.SnakeCaseLower));
    }

    [Fact]
    public void ToJsonPath_NullPolicy_KeepsClrNames()
    {
        Assert.Equal("Lines[0].UnitPrice", PropertyPath.ToJsonPath("Lines[0].UnitPrice", namingPolicy: null));
    }

    [Theory]
    [InlineData("Lines[0].UnitPrice", "Lines.UnitPrice")]
    [InlineData("lines[12].quantity", "lines.quantity")]
    [InlineData("Name", "Name")]
    public void WithoutIndexes_Path_RemovesCollectionIndexes(string path, string expected)
    {
        Assert.Equal(expected, PropertyPath.WithoutIndexes(path));
    }
}

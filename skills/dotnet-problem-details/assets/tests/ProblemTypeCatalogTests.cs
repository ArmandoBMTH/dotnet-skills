using Microsoft.Extensions.DependencyInjection;

namespace MyApp.Problems.Tests;

public sealed class ProblemTypeCatalogTests
{
    private static readonly Uri s_documentationBase = new("https://api.example.com/problems/");

    [Fact]
    public void Add_ValidCode_ReturnsTypeUnderTheDocumentationBase()
    {
        ProblemTypeCatalog catalog = new ProblemTypeCatalog(s_documentationBase)
            .Add("Order.DuplicateNumber", "Duplicate order number", 409);

        Assert.True(catalog.TryGet("Order.DuplicateNumber", out ProblemType? problemType));
        Assert.Equal("https://api.example.com/problems/Order.DuplicateNumber", problemType.Type.AbsoluteUri);
        Assert.Equal(409, problemType.Status);
    }

    [Fact]
    public void Constructor_BaseWithoutTrailingSlash_Throws()
    {
        Assert.Throws<ArgumentException>(() => new ProblemTypeCatalog(new Uri("https://api.example.com/problems")));
    }

    [Theory]
    [InlineData("Order/Duplicate")]
    [InlineData("Order Duplicate")]
    [InlineData("Order?x=1")]
    [InlineData("..")]
    [InlineData(".")]
    public void Add_CodeWithUnsafeCharacters_Throws(string code)
    {
        ProblemTypeCatalog catalog = new(s_documentationBase);

        Assert.Throws<ArgumentException>(() => catalog.Add(code, "Title", 400));
    }

    [Fact]
    public void Entries_BeforeRegistration_CannotBeModified()
    {
        ProblemTypeCatalog catalog = new ProblemTypeCatalog(s_documentationBase).Add("Order.NotFound", "Order not found", 404);

        IDictionary<string, ProblemType> entries = Assert.IsAssignableFrom<IDictionary<string, ProblemType>>(catalog.Entries);

        Assert.Throws<NotSupportedException>(() => entries.Add("Order.Other", entries["Order.NotFound"]));
    }

    [Fact]
    public void Add_DuplicateCode_Throws()
    {
        ProblemTypeCatalog catalog = new ProblemTypeCatalog(s_documentationBase).Add("Order.NotFound", "Order not found", 404);

        Assert.Throws<ArgumentException>(() => catalog.Add("Order.NotFound", "Order not found", 404));
    }

    [Fact]
    public void Add_AfterRegistration_Throws()
    {
        ProblemTypeCatalog catalog = new(s_documentationBase);
        new ServiceCollection().AddStandardProblemDetails(catalog);

        Assert.Throws<InvalidOperationException>(() => catalog.Add("Order.NotFound", "Order not found", 404));
    }

    [Theory]
    [InlineData(200)]
    [InlineData(302)]
    [InlineData(600)]
    public void ProblemType_NonErrorStatus_Throws(int status)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ProblemType(new Uri("https://api.example.com/problems/x"), "Title", status));
    }

    [Fact]
    public void ProblemType_RelativeUri_Throws()
    {
        Assert.Throws<ArgumentException>(() => new ProblemType(new Uri("/problems/x", UriKind.Relative), "Title", 400));
    }
}

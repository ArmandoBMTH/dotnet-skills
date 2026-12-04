using FluentValidation;
using MyApp.Results;

namespace MyApp.Validation.Tests;

public sealed class FluentValidationResultExtensionsTests
{
    private readonly CreateOrderRequestValidator _validator = new();

    [Fact]
    public async Task ValidateToResultAsync_ValidRequest_ReturnsSameInstance()
    {
        CreateOrderRequest request = new("REF-1", "EUR", [new OrderLineRequest("SKU-1", 2, 10.50m)]);

        Result<CreateOrderRequest> result = await _validator.ValidateToResultAsync(request, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Same(request, result.Value);
    }

    [Fact]
    public async Task ValidateToResultAsync_InvalidLine_ReturnsJsonPathAndCodeWithoutIndex()
    {
        CreateOrderRequest request = new("REF-1", "EUR", [new OrderLineRequest("SKU-1", 2, 1m), new OrderLineRequest("SKU-2", 0, 1m)]);

        Result<CreateOrderRequest> result = await _validator.ValidateToResultAsync(request, cancellationToken: TestContext.Current.CancellationToken);

        Error error = Assert.Single(result.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal("CreateOrderRequest.Lines.Quantity.InclusiveBetween", error.Code);
        Assert.Equal("lines[1].quantity", error.Property);
    }

    [Fact]
    public async Task ValidateToResultAsync_SeveralInvalidFields_AccumulatesEveryError()
    {
        CreateOrderRequest request = new("REF\u202E-1", "euro", []);

        Result<CreateOrderRequest> result = await _validator.ValidateToResultAsync(request, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(
            ["Text.InvalidCharacters", "Format.CurrencyCode", "Order.LinesRequired"],
            result.Errors.Select(error => error.Code));
        Assert.Equal(["customerReference", "currency", "lines"], result.Errors.Select(error => error.Property));
    }

    [Fact]
    public async Task ValidateToResultAsync_InvalidValue_DoesNotCopyTheValueIntoTheError()
    {
        CreateOrderRequest request = new("REF-1", "<script>", [new OrderLineRequest("SKU-1", 1, 1m)]);

        Result<CreateOrderRequest> result = await _validator.ValidateToResultAsync(request, cancellationToken: TestContext.Current.CancellationToken);

        Error error = Assert.Single(result.Errors);
        Assert.DoesNotContain("<script>", error.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValidateToResultAsync_OverriddenPropertyName_ReturnsTheJsonName()
    {
        InlineValidator<CreateOrderRequest> validator = [];
        validator.RuleFor(request => request.CustomerReference).NotEmpty().OverridePropertyName("customer_ref");

        Result<CreateOrderRequest> result = await validator.ValidateToResultAsync(new CreateOrderRequest("", "EUR", []), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("customer_ref", Assert.Single(result.Errors).Property);
    }

    [Fact]
    public void CodePrefixOf_GenericType_RemovesTheArity()
    {
        Assert.Equal("List", FluentValidationResultExtensions.CodePrefixOf(typeof(List<int>)));
    }

    private sealed record CreateOrderRequest(string CustomerReference, string Currency, IReadOnlyList<OrderLineRequest> Lines);

    private sealed record OrderLineRequest(string ProductCode, int Quantity, decimal UnitPrice);

    private sealed class CreateOrderRequestValidator : AbstractValidator<CreateOrderRequest>
    {
        public CreateOrderRequestValidator()
        {
            RuleFor(request => request.CustomerReference).SingleLineText(maxLength: 64);
            RuleFor(request => request.Currency).IsoCurrencyCode();
            RuleFor(request => request.Lines).NotEmpty().WithErrorCode("Order.LinesRequired");
            RuleForEach(request => request.Lines).ChildRules(line =>
            {
                line.RuleFor(item => item.ProductCode).SingleLineText(maxLength: 32);
                line.RuleFor(item => item.Quantity).InclusiveBetween(1, 10_000);
                line.RuleFor(item => item.UnitPrice).InclusiveBetween(0m, 1_000_000m).PrecisionScale(19, 4, ignoreTrailingZeros: true);
            });
        }
    }
}

using EnterprisePlatform.Modules.Orders.Domain.Orders;

namespace EnterprisePlatform.Modules.Orders.Application.Features.Orders.Commands.CreateOrder;

/// <summary>
/// The shape of the request before any call to the catalog (bounded, so one batch call suffices): the order aggregate
/// checks the business rules.
/// </summary>
internal sealed class CreateOrderValidator : IValidator<CreateOrderCommand>
{
    /// <inheritdoc />
    public Result Validate(CreateOrderCommand instance) => ResultExtensions.Combine(
        Result.SuccessIf(instance.Lines is { Count: > 0 }, Error.Validation("Order.LinesRequired", "The order must have at least one line.", "lines")),
        Result.SuccessIf(
            instance.Lines is null || instance.Lines.Count <= Order.MaxLines,
            Error.Validation("Order.LinesTooMany", $"The order may have up to {Order.MaxLines} lines.", "lines")),
        Result.SuccessIf(instance.Lines is null || instance.Lines.All(line => line.ProductId != Guid.Empty), Error.Validation("Order.ProductRequired", "Each line needs a product.", "lines")));
}

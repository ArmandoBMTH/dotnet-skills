using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Identity;
using EnterprisePlatform.Modules.Catalog.Contracts.PublicApi;
using EnterprisePlatform.Modules.Catalog.Contracts.PublicApi.Models;
using EnterprisePlatform.Modules.Orders.Application.Abstractions.Persistence;
using EnterprisePlatform.Modules.Orders.Application.Features.Orders.Commands.CreateOrder;
using EnterprisePlatform.Modules.Orders.Domain.Orders;
using EnterprisePlatform.Modules.Orders.Domain.Orders.Repositories;
using EnterprisePlatform.SharedKernel.Results;
using Microsoft.Extensions.Time.Testing;

namespace EnterprisePlatform.Modules.Orders.Application.UnitTests;

// What the handler adds to the domain: prices come from the catalog's public API, nothing is saved when a product is
// unknown. Another module is a boundary: its public API is replaced by a fake.
public sealed class CreateOrderHandlerTests
{
    private static readonly Guid s_lamp = Guid.NewGuid();
    private readonly FakeCatalog _catalog = new();
    private readonly FakeOrders _orders = new();
    private readonly FakeUnitOfWork _unitOfWork = new();

    [Fact]
    public async Task Handle_KnownProducts_PricesFromTheCatalogAndSavesOnce()
    {
        _catalog.Products[s_lamp] = new ProductSummary(s_lamp, "LAMP-1", "Lamp", 25m);

        Result<CreateOrderResult> result = await Handler().HandleAsync(Command(new CreateOrderLine(s_lamp, 2)), TestContext.Current.CancellationToken);

        Assert.Equal(50m, result.Value.Total);
        Order saved = Assert.Single(_orders.Added);
        Assert.Equal(("customer-1", "Lamp"), (saved.CustomerId, saved.Items[0].ProductName));
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task Handle_UnknownProduct_ReturnsUnknownProductAndSavesNothing()
    {
        Result<CreateOrderResult> result = await Handler().HandleAsync(Command(new CreateOrderLine(Guid.NewGuid(), 1)), TestContext.Current.CancellationToken);

        Assert.Equal("Order.UnknownProduct", result.Error.Code);
        Assert.Empty(_orders.Added);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    private static CreateOrderCommand Command(params CreateOrderLine[] lines) => new("Main St 1", "Springfield", "12345", "US", lines);

    private CreateOrderHandler Handler() =>
        new(_catalog, _orders, _unitOfWork, new FakeUser(), new FakeTimeProvider(new DateTimeOffset(2030, 1, 7, 9, 0, 0, TimeSpan.Zero)));

    private sealed class FakeCatalog : ICatalogApi
    {
        public Dictionary<Guid, ProductSummary> Products { get; } = [];

        public Task<Result<ProductSummary>> GetProductSummaryAsync(Guid productId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Products.TryGetValue(productId, out ProductSummary? product)
                ? product
                : Result<ProductSummary>.Failure(Error.NotFound("Product.NotFound", "The product does not exist.")));

        public Task<IReadOnlyList<ProductSummary>> GetProductSummariesAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ProductSummary>>([.. productIds.Where(Products.ContainsKey).Select(id => Products[id])]);
    }

    private sealed class FakeOrders : IOrderRepository
    {
        public List<Order> Added { get; } = [];

        public Task<Order?> FindAsync(OrderId id, string customerId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Added.FirstOrDefault(order => order.Id == id && order.CustomerId == customerId));

        public void Add(Order order) => Added.Add(order);
    }

    private sealed class FakeUnitOfWork : IOrdersUnitOfWork
    {
        public int Saves { get; private set; }

        public void AddIntegrationEvent(IIntegrationEvent integrationEvent)
        {
        }

        public Task<Result> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            Saves++;
            return Task.FromResult(Result.Success());
        }

        public Task<Result<TResponse>> ExecuteInTransactionAsync<TResponse>(Func<CancellationToken, Task<Result<TResponse>>> operation, CancellationToken cancellationToken = default) =>
            operation(cancellationToken);
    }

    private sealed class FakeUser : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public string? Id => "customer-1";
    }
}

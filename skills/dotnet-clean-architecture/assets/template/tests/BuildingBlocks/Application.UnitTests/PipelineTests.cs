using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Events;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Idempotency;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Identity;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Persistence;
using EnterprisePlatform.BuildingBlocks.Application.Validation;
using EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.InMemory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EnterprisePlatform.BuildingBlocks.Application.UnitTests;

// The pipeline every command and query goes through: order of the behaviors, fail-closed authorization, accumulated
// validation, idempotency and transactions. Built with the real registrations and hand-written fakes.
public sealed class PipelineTests
{
    private readonly FakePermissions _permissions = new();
    private readonly FakeIdempotencyStore _store = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly List<string> _calls = [];
    private readonly FakeUser _user = new();

    public PipelineTests() => _permissions.Granted.Add("write:orders");

    [Fact]
    public async Task Send_AllowedValidCommand_RunsTheHandlerOnce()
    {
        Result<string> result = await Dispatcher().SendAsync(new Rename("write:orders", "Ana"), TestContext.Current.CancellationToken);

        Assert.Equal("renamed to Ana", result.Value);
        Assert.Equal(["handler"], _calls);
    }

    [Fact]
    public async Task Send_RequestWithoutDeclaredPermission_Throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Dispatcher().SendAsync(new Undeclared(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Send_CallerWithoutPermission_ReturnsForbiddenBeforeValidation()
    {
        _permissions.Granted.Clear();

        Result<string> result = await Dispatcher().SendAsync(new Rename("write:orders", Name: ""), TestContext.Current.CancellationToken);

        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Send_PublicRequest_SkipsThePermissionCheck()
    {
        _permissions.Granted.Clear();

        Result<string> result = await Dispatcher().SendAsync(new Rename(ISecuredRequest.Public, "Ana"), TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Send_SystemExecutionWithoutUser_SkipsThePermissionCheck()
    {
        _permissions.Granted.Clear();
        Result<string> result;

        using (SystemExecution.Begin())
        {
            result = await Dispatcher().SendAsync(new Rename("write:orders", "Ana"), TestContext.Current.CancellationToken);
        }

        Assert.True(result.IsSuccess);
        Assert.False(SystemExecution.IsActive);
    }

    [Fact]
    public async Task Send_TwoBrokenRules_ReturnsBothErrorsWithoutCallingTheHandler()
    {
        Result<string> result = await Dispatcher().SendAsync(new Rename("write:orders", Name: ""), TestContext.Current.CancellationToken);

        Assert.Equal(["Name.Required", "Name.NotAna"], result.Errors.Select(error => error.Code));
        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Send_SameIdempotencyKeyTwice_RunsTheHandlerOnceAndReturnsTheStoredResponse()
    {
        IDispatcher dispatcher = Dispatcher();

        Result<string> first = await dispatcher.SendAsync(new Pay("key-0123456789abcdef", 10), TestContext.Current.CancellationToken);
        Result<string> second = await dispatcher.SendAsync(new Pay("key-0123456789abcdef", 10), TestContext.Current.CancellationToken);

        Assert.Equal(first.Value, second.Value);
        Assert.Equal(["handler"], _calls);
    }

    [Fact]
    public async Task Send_SameIdempotencyKeyWithOtherContent_ReturnsKeyReused()
    {
        IDispatcher dispatcher = Dispatcher();
        Result<string> first = await dispatcher.SendAsync(new Pay("key-0123456789abcdef", 10), TestContext.Current.CancellationToken);

        Result<string> reused = await dispatcher.SendAsync(new Pay("key-0123456789abcdef", 99), TestContext.Current.CancellationToken);

        Assert.True(first.IsSuccess);
        Assert.Equal("Idempotency.KeyReused", reused.Error.Code);
    }

    [Fact]
    public async Task Send_SameIdempotencyKeyFromAnotherCaller_RunsTheHandlerAgain()
    {
        Result<string> ana = await Dispatcher().SendAsync(new Pay("key-0123456789abcdef", 10), TestContext.Current.CancellationToken);
        _user.Id = "bob";
        Result<string> bob = await Dispatcher().SendAsync(new Pay("key-0123456789abcdef", 10), TestContext.Current.CancellationToken);

        Assert.NotEqual(ana.Value, bob.Value);
        Assert.Equal(["handler", "handler"], _calls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("has spaces in the key!!")]
    public async Task Send_InvalidIdempotencyKey_ReturnsKeyRequiredWithoutCallingTheHandler(string key)
    {
        Result<string> result = await Dispatcher().SendAsync(new Pay(key, 10), TestContext.Current.CancellationToken);

        Assert.Equal("Idempotency.KeyRequired", result.Error.Code);
        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Send_IdempotentCommandThatFails_ReleasesTheKey()
    {
        Result<string> failed = await Dispatcher().SendAsync(new Pay("key-0123456789abcdef", -1), TestContext.Current.CancellationToken);

        Assert.True(failed.IsFailure);
        Assert.Equal(1, _store.Abandoned);
    }

    [Fact]
    public async Task Send_TransactionalCommand_RunsInsideTheModuleTransaction()
    {
        Result<string> transfer = await Dispatcher().SendAsync(new Transfer(), TestContext.Current.CancellationToken);
        Result<string> rename = await Dispatcher().SendAsync(new Rename("write:orders", "Ana"), TestContext.Current.CancellationToken);

        Assert.True(transfer.IsSuccess && rename.IsSuccess);
        Assert.Equal(1, _unitOfWork.Transactions);
    }

    private IDispatcher Dispatcher()
    {
        ServiceCollection services = new();
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton(TimeProvider.System);
        services.AddApplicationBuildingBlocks();
        services.AddScoped<IDispatcher, Dispatcher>();
        services.AddSingleton<IPermissionChecker>(_permissions);
        services.AddSingleton<ICurrentUser>(_user);
        services.AddSingleton<IIdempotencyStore>(_store);
        services.AddSingleton<IFakeUnitOfWork>(_unitOfWork);
        services.AddSingleton(_calls);
        services.AddScoped<ICommandHandler<Rename, string>, RenameHandler>();
        services.AddScoped<ICommandHandler<Undeclared, string>, UndeclaredHandler>();
        services.AddScoped<ICommandHandler<Pay, string>, PayHandler>();
        services.AddScoped<ICommandHandler<Transfer, string>, TransferHandler>();
        services.AddScoped<IValidator<Rename>, RenameValidator>();
        return services.BuildServiceProvider(validateScopes: true).CreateScope().ServiceProvider.GetRequiredService<IDispatcher>();
    }

    private sealed record Rename(string RequiredPermission, string Name) : ICommand<string>, ISecuredRequest;

    private sealed record Undeclared : ICommand<string>;

    private sealed record Pay(string IdempotencyKey, int Amount) : ICommand<string>, ISecuredRequest, IIdempotentCommand
    {
        public string RequiredPermission => ISecuredRequest.Public;
    }

    private sealed record Transfer : ICommand<string>, ISecuredRequest, ITransactionalCommand<IFakeUnitOfWork>
    {
        public string RequiredPermission => ISecuredRequest.Public;
    }

    private interface IFakeUnitOfWork : IUnitOfWork;

    private sealed class RenameHandler(List<string> calls) : ICommandHandler<Rename, string>
    {
        public Task<Result<string>> HandleAsync(Rename command, CancellationToken cancellationToken = default)
        {
            calls.Add("handler");
            return Task.FromResult<Result<string>>($"renamed to {command.Name}");
        }
    }

    private sealed class UndeclaredHandler : ICommandHandler<Undeclared, string>
    {
        public Task<Result<string>> HandleAsync(Undeclared command, CancellationToken cancellationToken = default) =>
            Task.FromResult<Result<string>>("never");
    }

    private sealed class PayHandler(List<string> calls) : ICommandHandler<Pay, string>
    {
        public Task<Result<string>> HandleAsync(Pay command, CancellationToken cancellationToken = default)
        {
            calls.Add("handler");
            return Task.FromResult<Result<string>>(command.Amount > 0
                ? $"payment {Guid.NewGuid():N}"
                : Error.Validation("Payment.Amount", "The amount must be positive.", "amount"));
        }
    }

    private sealed class TransferHandler : ICommandHandler<Transfer, string>
    {
        public Task<Result<string>> HandleAsync(Transfer command, CancellationToken cancellationToken = default) =>
            Task.FromResult<Result<string>>("transferred");
    }

    private sealed class RenameValidator : IValidator<Rename>
    {
        public Result Validate(Rename instance) => ResultExtensions.Combine(
            Result.SuccessIf(instance.Name.Length > 0, Error.Validation("Name.Required", "The name is required.", "name")),
            Result.SuccessIf(instance.Name == "Ana", Error.Validation("Name.NotAna", "Only Ana in this test.", "name")));
    }

    private sealed class FakePermissions : IPermissionChecker
    {
        public HashSet<string> Granted { get; } = [];

        public Task<bool> HasPermissionAsync(string permission, CancellationToken cancellationToken = default) =>
            Task.FromResult(Granted.Contains(permission));
    }

    private sealed class FakeUser : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public string? Id { get; set; } = "ana";
    }

    private sealed class FakeIdempotencyStore : IIdempotencyStore
    {
        private readonly Dictionary<string, (string Fingerprint, string? Response)> _records = [];

        public int Abandoned { get; private set; }

        public Task<IdempotencyCheck> BeginAsync(string scope, string idempotencyKey, string fingerprint, TimeSpan processingTimeout, CancellationToken cancellationToken = default)
        {
            string key = $"{scope}:{idempotencyKey}";
            if (!_records.TryGetValue(key, out (string Fingerprint, string? Response) record))
            {
                _records[key] = (fingerprint, null);
                return Task.FromResult(new IdempotencyCheck(IdempotencyStatus.Started, "attempt", null));
            }

            IdempotencyCheck check = record.Fingerprint != fingerprint
                ? new(IdempotencyStatus.KeyReused, null, null)
                : record.Response is null ? new(IdempotencyStatus.InProgress, null, null) : new(IdempotencyStatus.Completed, null, record.Response);
            return Task.FromResult(check);
        }

        public Task<bool> CompleteAsync(string scope, string idempotencyKey, string fingerprint, string attemptToken, string response, TimeSpan retention)
        {
            _records[$"{scope}:{idempotencyKey}"] = (fingerprint, response);
            return Task.FromResult(true);
        }

        public Task<bool> AbandonAsync(string scope, string idempotencyKey, string fingerprint, string attemptToken)
        {
            Abandoned++;
            return Task.FromResult(_records.Remove($"{scope}:{idempotencyKey}"));
        }
    }

    private sealed class FakeUnitOfWork : IFakeUnitOfWork
    {
        public int Transactions { get; private set; }

        public void AddIntegrationEvent(IIntegrationEvent integrationEvent) => throw new NotSupportedException();

        public Task<Result> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(Result.Success());

        public async Task<Result<TResponse>> ExecuteInTransactionAsync<TResponse>(Func<CancellationToken, Task<Result<TResponse>>> operation, CancellationToken cancellationToken = default)
        {
            Transactions++;
            return await operation(cancellationToken);
        }
    }
}

using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace EnterprisePlatform.BuildingBlocks.Application.Behaviors;

/// <summary>
/// Wraps the handler of an <see cref="ITransactionalCommand{TUnitOfWork}"/> in one transaction of that module's unit of
/// work, retried as a whole on transient database failures. Other requests pass through: a handler that saves once is
/// already atomic.
/// </summary>
/// <typeparam name="TRequest">The command or query.</typeparam>
/// <typeparam name="TResponse">The value returned on success.</typeparam>
/// <param name="services">The request's services, to resolve the module's unit of work.</param>
public sealed class TransactionBehavior<TRequest, TResponse>(IServiceProvider services) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    // The unit of work type is fixed per request type: find it once.
    private static readonly Type? s_unitOfWorkType = typeof(TRequest).GetInterfaces()
        .FirstOrDefault(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ITransactionalCommand<>))
        ?.GetGenericArguments()[0];

    /// <inheritdoc />
    public Task<Result<TResponse>> HandleAsync(TRequest request, RequestPipelineStep<TResponse> nextStep, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(nextStep);
        if (s_unitOfWorkType is null)
        {
            return nextStep(cancellationToken);
        }

        IUnitOfWork unitOfWork = (IUnitOfWork)services.GetRequiredService(s_unitOfWorkType);
        return unitOfWork.ExecuteInTransactionAsync(token => nextStep(token), cancellationToken);
    }
}

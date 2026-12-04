using System.Collections.Concurrent;
using EnterprisePlatform.BuildingBlocks.Application.Abstractions.Messaging;
using EnterprisePlatform.SharedKernel.Results;

namespace EnterprisePlatform.BuildingBlocks.Infrastructure.Messaging.InMemory;

/// <summary>
/// Sends each command and query to its handler through the registered <see cref="IPipelineBehavior{TRequest, TResponse}"/>s,
/// in process. The only way to call a handler: handlers are internal to their module.
/// </summary>
/// <param name="services">The request's services.</param>
public sealed class Dispatcher(IServiceProvider services) : IDispatcher
{
    // One closed wrapper per request type, created once with reflection and reused.
    private static readonly ConcurrentDictionary<Type, object> s_wrappers = new();

    /// <inheritdoc />
    public Task<Result<TResponse>> SendAsync<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var wrapper = (RequestWrapper<TResponse>)s_wrappers.GetOrAdd(
            command.GetType(),
            static type => Activator.CreateInstance(typeof(CommandWrapper<,>).MakeGenericType(type, typeof(TResponse)))!);
        return wrapper.HandleAsync(command, services, cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result<TResponse>> QueryAsync<TResponse>(IQuery<TResponse> query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var wrapper = (RequestWrapper<TResponse>)s_wrappers.GetOrAdd(
            query.GetType(),
            static type => Activator.CreateInstance(typeof(QueryWrapper<,>).MakeGenericType(type, typeof(TResponse)))!);
        return wrapper.HandleAsync(query, services, cancellationToken);
    }

    private static Task<Result<TResponse>> RunPipelineAsync<TRequest, TResponse>(
        TRequest request,
        IServiceProvider services,
        RequestPipelineStep<TResponse> handler,
        CancellationToken cancellationToken)
        where TRequest : notnull
    {
        // The first registered behavior is the outermost: wrap from the last to the first.
        IPipelineBehavior<TRequest, TResponse>[] behaviors = [.. services.GetServices<IPipelineBehavior<TRequest, TResponse>>()];
        RequestPipelineStep<TResponse> pipeline = handler;
        for (int index = behaviors.Length - 1; index >= 0; index--)
        {
            IPipelineBehavior<TRequest, TResponse> behavior = behaviors[index];
            RequestPipelineStep<TResponse> nextStep = pipeline;
            pipeline = token => behavior.HandleAsync(request, nextStep, token);
        }

        return pipeline(cancellationToken);
    }

    private abstract class RequestWrapper<TResponse>
    {
        public abstract Task<Result<TResponse>> HandleAsync(object request, IServiceProvider services, CancellationToken cancellationToken);
    }

    private sealed class CommandWrapper<TCommand, TResponse> : RequestWrapper<TResponse>
        where TCommand : ICommand<TResponse>
    {
        public override Task<Result<TResponse>> HandleAsync(object request, IServiceProvider services, CancellationToken cancellationToken)
        {
            TCommand command = (TCommand)request;
            ICommandHandler<TCommand, TResponse> handler = services.GetRequiredService<ICommandHandler<TCommand, TResponse>>();
            return RunPipelineAsync(command, services, token => handler.HandleAsync(command, token), cancellationToken);
        }
    }

    private sealed class QueryWrapper<TQuery, TResponse> : RequestWrapper<TResponse>
        where TQuery : IQuery<TResponse>
    {
        public override Task<Result<TResponse>> HandleAsync(object request, IServiceProvider services, CancellationToken cancellationToken)
        {
            TQuery query = (TQuery)request;
            IQueryHandler<TQuery, TResponse> handler = services.GetRequiredService<IQueryHandler<TQuery, TResponse>>();
            return RunPipelineAsync(query, services, token => handler.HandleAsync(query, token), cancellationToken);
        }
    }
}

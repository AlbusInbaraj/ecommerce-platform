using BuildingBlocks.Core.Results;

namespace BuildingBlocks.Core.Application;

/// <summary>Marker for a request that changes state.</summary>
public interface ICommand<TResponse>;

/// <summary>Marker for a request that only reads state.</summary>
public interface IQuery<TResponse>;

/// <summary>Handles one command. Invoked directly by endpoints (no mediator library, see TD-03).</summary>
public interface ICommandHandler<in TCommand, TResponse>
    where TCommand : ICommand<TResponse>
{
    Task<Result<TResponse>> HandleAsync(TCommand command, CancellationToken cancellationToken);
}

/// <summary>Handles one query.</summary>
public interface IQueryHandler<in TQuery, TResponse>
    where TQuery : IQuery<TResponse>
{
    Task<Result<TResponse>> HandleAsync(TQuery query, CancellationToken cancellationToken);
}

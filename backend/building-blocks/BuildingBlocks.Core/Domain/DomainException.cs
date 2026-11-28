namespace BuildingBlocks.Core.Domain;

/// <summary>Thrown when code tries to break an invariant in a way that indicates a programming error.
/// Expected business failures use <see cref="Results.Result"/> instead.</summary>
public sealed class DomainException(string message) : Exception(message);

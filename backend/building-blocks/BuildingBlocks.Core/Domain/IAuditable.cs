namespace BuildingBlocks.Core.Domain;

/// <summary>Entities whose created/updated timestamps are maintained by the persistence layer.</summary>
public interface IAuditable
{
    DateTimeOffset CreatedAt { get; }

    DateTimeOffset UpdatedAt { get; }
}

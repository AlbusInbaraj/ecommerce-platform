namespace BuildingBlocks.Core.Results;

/// <summary>Kind of failure; mapped to an HTTP status code in one place (BuildingBlocks.Web).</summary>
public enum ErrorType
{
    Validation,
    NotFound,
    Conflict,
    BusinessRule,
    Forbidden,
}

/// <summary>An expected failure with a stable machine-readable code, e.g. "catalog.category_not_found".</summary>
public sealed record Error(string Code, string Message, ErrorType Type)
{
    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);

    public static Error Validation(string code, string message) => new(code, message, ErrorType.Validation);

    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);

    public static Error BusinessRule(string code, string message) => new(code, message, ErrorType.BusinessRule);

    public static Error Forbidden(string code, string message) => new(code, message, ErrorType.Forbidden);
}

using BuildingBlocks.Core.Results;
using Microsoft.AspNetCore.Http;

namespace BuildingBlocks.Web.Errors;

/// <summary>The single place where <see cref="ErrorType"/> is mapped to HTTP status codes (API_DESIGN.md §7).</summary>
public static class ResultHttpExtensions
{
    public static IResult ToHttpResult<T>(this Result<T> result, Func<T, IResult> onSuccess) =>
        result.IsSuccess ? onSuccess(result.Value) : result.Error.ToProblem();

    public static IResult ToHttpResult(this Result result, Func<IResult> onSuccess) =>
        result.IsSuccess ? onSuccess() : result.Error.ToProblem();

    public static IResult ToProblem(this Error error)
    {
        var status = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.BusinessRule => StatusCodes.Status422UnprocessableEntity,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status500InternalServerError,
        };

        return Results.Problem(
            statusCode: status,
            title: error.Message,
            type: $"https://docs.example.com/errors/{error.Code.Replace('.', '/').Replace('_', '-')}",
            extensions: new Dictionary<string, object?> { ["code"] = error.Code });
    }
}

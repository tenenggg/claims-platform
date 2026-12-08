namespace ClaimsPlatform.Api.Infrastructure;

// Problem-details responses that carry the machine-readable codes from the API contract.
public static class ApiResults
{
    public const string IdempotencyKeyReused = "idempotency_key_reused";
    public const string InvalidTransition = "invalid_transition";
    public const string ConcurrencyConflict = "concurrency_conflict";

    public static IResult InvalidTransitionResult(string detail) => Conflict(InvalidTransition, detail);

    public static IResult ConcurrencyConflictResult() =>
        Conflict(ConcurrencyConflict, "The claim was changed by someone else. Reload it and try again.");

    public static IResult Conflict(string code, string detail) =>
        Results.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Conflict",
            detail: detail,
            extensions: new Dictionary<string, object?> { ["code"] = code });

    public static IResult Forbidden(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Forbidden", detail: detail);

    public static IResult NotFound(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Not Found", detail: detail);

    public static IResult Validation(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}

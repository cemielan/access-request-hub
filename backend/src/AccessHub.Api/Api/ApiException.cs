namespace AccessHub.Api.Api;

/// <summary>
/// Carries the HTTP status a failed business rule should produce. The endpoints stay free of
/// error-shaping code: one exception handler turns these into RFC 7807 ProblemDetails.
/// </summary>
public sealed class ApiException(int statusCode, string title, string detail) : Exception(detail)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;

    public static ApiException Validation(string detail) =>
        new(StatusCodes.Status400BadRequest, "Validation failed", detail);

    public static ApiException Forbidden(string detail) =>
        new(StatusCodes.Status403Forbidden, "Forbidden", detail);

    public static ApiException NotFound(string detail) =>
        new(StatusCodes.Status404NotFound, "Not found", detail);

    public static ApiException Conflict(string detail) =>
        new(StatusCodes.Status409Conflict, "Conflict", detail);
}

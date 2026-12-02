namespace Admin.API.Application.Common;

public static class AdminErrors {
    public static AdminError ValidationError(string detail, string[]? errors = null) =>
        new(StatusCodes.Status400BadRequest, "Bad Request", "VALIDATION_ERROR", detail, errors);

    public static AdminError Unauthenticated(string detail = "Authentication is required or the access token is invalid.") =>
        new(StatusCodes.Status401Unauthorized, "Unauthorized", "UNAUTHENTICATED", detail);

    public static AdminError Forbidden(string detail = "You do not have permission to access this resource.") =>
        new(StatusCodes.Status403Forbidden, "Forbidden", "FORBIDDEN", detail);

    public static AdminError GameNotFound(string detail = "The specified game was not found.") =>
        new(StatusCodes.Status404NotFound, "Not Found", "GAME_NOT_FOUND", detail);

    public static AdminError TradeNotFound() =>
        new(StatusCodes.Status404NotFound, "Not Found", "TRADE_NOT_FOUND", "The specified trade was not found.");

    public static AdminError UserNotFound() =>
        new(StatusCodes.Status404NotFound, "Not Found", "USER_NOT_FOUND", "The specified user was not found.");

    public static AdminError VersionConflict(long currentVersion) =>
        new(StatusCodes.Status409Conflict, "Conflict", "VERSION_CONFLICT", $"Expected version does not match current fee config version ({currentVersion}).");

    public static AdminError GameCodeExists(string detail = "A game with the specified gameCode already exists.") =>
        new(StatusCodes.Status409Conflict, "Conflict", "GAME_CODE_EXISTS", detail);

    public static AdminError IdempotencyConflict() =>
        new(StatusCodes.Status409Conflict, "Conflict", "IDEMPOTENCY_CONFLICT", "Idempotency-Key was already used with a different request payload.");

    public static AdminError InvalidAccountTarget() =>
        new(StatusCodes.Status409Conflict, "Conflict", "INVALID_ACCOUNT_TARGET", "Only Player accounts can be moderated.");

    public static AdminError Conflict(string code, string detail) =>
        new(StatusCodes.Status409Conflict, "Conflict", code, detail);

    public static AdminError UnprocessableEntity(string code, string detail, string[]? errors = null) =>
        new(StatusCodes.Status422UnprocessableEntity, "Unprocessable Entity", code, detail, errors);

    public static AdminError DependencyUnavailable(string detail) =>
        new(StatusCodes.Status503ServiceUnavailable, "Service Unavailable", "DEPENDENCY_UNAVAILABLE", detail);

    public static AdminError InternalError(string detail = "An unexpected error occurred.") =>
        new(StatusCodes.Status500InternalServerError, "Internal Server Error", "INTERNAL_ERROR", detail);
}
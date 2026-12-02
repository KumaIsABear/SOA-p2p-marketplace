using Admin.API.Application.Common;
using Admin.API.Application.DTOs;
using Admin.API.Application.Interfaces;

namespace Admin.API.Application.Services;

public sealed class GameAdminService : IGameAdminService {
    private readonly IInventoryInternalClient _inventoryClient;

    public GameAdminService(IInventoryInternalClient inventoryClient) {
        _inventoryClient = inventoryClient;
    }

    public async Task<AdminResult<IReadOnlyList<GameDto>>> GetGamesAsync(
        bool activeOnly,
        string correlationId,
        CancellationToken cancellationToken
    ) {
        var result = await _inventoryClient.GetGamesAsync(activeOnly, correlationId, cancellationToken);
        if (result.Outcome == InternalCallOutcome.Success && result.Value is not null) {
            return AdminResult<IReadOnlyList<GameDto>>.Success(result.Value);
        }

        return AdminResult<IReadOnlyList<GameDto>>.Failure(
            AdminErrors.DependencyUnavailable("Inventory game registry is temporarily unavailable.")
        );
    }

    public async Task<AdminResult<GameDto>> CreateGameAsync(
        CreateGameRequest request,
        string correlationId,
        CancellationToken cancellationToken
    ) {
        var errors = new List<string>();
        var code = (request.GameCode ?? string.Empty).Trim();
        var name = (request.Name ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(code) || code.Length > 64) {
            errors.Add("gameCode is required and must be at most 64 characters.");
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > 200) {
            errors.Add("name is required and must be at most 200 characters.");
        }

        if (errors.Count > 0) {
            return AdminResult<GameDto>.Failure(
                AdminErrors.ValidationError("One or more validation errors occurred.", errors.ToArray())
            );
        }

        var result = await _inventoryClient.CreateGameAsync(
            new CreateGameRequest(code, name, request.IsActive),
            correlationId,
            cancellationToken
        );

        return MapGameResult(result, "Inventory service could not create the game.");
    }

    public async Task<AdminResult<GameDto>> UpdateGameAsync(
        Guid gameId,
        UpdateGameRequest request,
        string correlationId,
        CancellationToken cancellationToken
    ) {
        if (gameId == Guid.Empty) {
            return AdminResult<GameDto>.Failure(AdminErrors.GameNotFound());
        }

        if (request.Name is null && request.IsActive is null) {
            return AdminResult<GameDto>.Failure(
                AdminErrors.ValidationError("At least one of name or isActive must be provided.", ["At least one of name or isActive must be provided."])
            );
        }

        if (request.Name is not null) {
            var trimmed = request.Name.Trim();
            if (string.IsNullOrWhiteSpace(trimmed) || trimmed.Length > 200) {
                return AdminResult<GameDto>.Failure(
                    AdminErrors.ValidationError("name must be between 1 and 200 characters.", ["name must be between 1 and 200 characters."])
                );
            }
        }

        var result = await _inventoryClient.UpdateGameAsync(gameId, request, correlationId, cancellationToken);
        return MapGameResult(result, "Inventory service could not update the game.");
    }

    private static AdminResult<GameDto> MapGameResult(InternalCallResult<GameDto> result, string unavailableDetail) {
        if (result.Outcome == InternalCallOutcome.Success && result.Value is not null) {
            return AdminResult<GameDto>.Success(result.Value);
        }

        return result.Outcome switch {
            InternalCallOutcome.NotFound => AdminResult<GameDto>.Failure(
                AdminErrors.GameNotFound(result.ErrorDetail ?? "The specified game was not found.")
            ),
            InternalCallOutcome.Conflict when string.Equals(result.ErrorCode, "GAME_CODE_EXISTS", StringComparison.Ordinal) =>
                AdminResult<GameDto>.Failure(AdminErrors.GameCodeExists(result.ErrorDetail ?? "Game code already exists.")),
            InternalCallOutcome.Conflict => AdminResult<GameDto>.Failure(
                AdminErrors.Conflict(result.ErrorCode ?? "CONFLICT", result.ErrorDetail ?? "Game state conflict.")
            ),
            InternalCallOutcome.BadRequest => AdminResult<GameDto>.Failure(
                AdminErrors.ValidationError(result.ErrorDetail ?? "Invalid game payload.")
            ),
            _ => AdminResult<GameDto>.Failure(AdminErrors.DependencyUnavailable(unavailableDetail))
        };
    }
}
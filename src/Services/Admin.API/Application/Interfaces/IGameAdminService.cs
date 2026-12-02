using Admin.API.Application.Common;
using Admin.API.Application.DTOs;

namespace Admin.API.Application.Interfaces;

public interface IGameAdminService {
    Task<AdminResult<IReadOnlyList<GameDto>>> GetGamesAsync(bool activeOnly, string correlationId, CancellationToken cancellationToken);
    Task<AdminResult<GameDto>> CreateGameAsync(CreateGameRequest request, string correlationId, CancellationToken cancellationToken);
    Task<AdminResult<GameDto>> UpdateGameAsync(Guid gameId, UpdateGameRequest request, string correlationId, CancellationToken cancellationToken);
}
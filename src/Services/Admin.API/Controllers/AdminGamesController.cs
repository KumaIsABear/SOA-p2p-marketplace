using Admin.API.Application.Common;
using Admin.API.Application.DTOs;
using Admin.API.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Admin.API.Controllers;

[ApiController]
[Route("api/v1/admin/games")]
[Authorize(Roles = "PlatformAdmin")]
public sealed class AdminGamesController : ControllerBase {
    private readonly IGameAdminService _gameAdminService;

    public AdminGamesController(IGameAdminService gameAdminService) {
        _gameAdminService = gameAdminService;
    }

    [HttpGet]
    public async Task<IActionResult> ListGames(
        [FromQuery] bool activeOnly = false,
        CancellationToken cancellationToken = default
    ) {
        var result = await _gameAdminService.GetGamesAsync(activeOnly, HttpContext.TraceIdentifier, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ToProblemResult(result.Error!);
    }

    [HttpPost]
    public async Task<IActionResult> CreateGame(
        [FromBody] CreateGameRequest request,
        CancellationToken cancellationToken = default
    ) {
        var result = await _gameAdminService.CreateGameAsync(request, HttpContext.TraceIdentifier, cancellationToken);
        if (!result.IsSuccess) {
            return ToProblemResult(result.Error!);
        }

        Response.Headers.Location = $"/api/v1/admin/games/{result.Value!.GameId:D}";
        return StatusCode(StatusCodes.Status201Created, result.Value);
    }

    [HttpPut("{gameId:guid}")]
    [HttpPatch("{gameId:guid}")]
    public async Task<IActionResult> UpdateGame(
        [FromRoute] Guid gameId,
        [FromBody] UpdateGameRequest request,
        CancellationToken cancellationToken = default
    ) {
        var result = await _gameAdminService.UpdateGameAsync(gameId, request, HttpContext.TraceIdentifier, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ToProblemResult(result.Error!);
    }

    private ObjectResult ToProblemResult(AdminError error) {
        var problem = new ApiProblemDetails(
            "about:blank",
            error.Title,
            error.StatusCode,
            error.Detail,
            HttpContext.Request.Path.Value ?? "/",
            error.Code,
            HttpContext.TraceIdentifier,
            error.Errors
        );

        return new ObjectResult(problem) {
            StatusCode = error.StatusCode,
            ContentTypes = { "application/problem+json" }
        };
    }
}
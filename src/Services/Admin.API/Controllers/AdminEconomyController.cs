using System.Security.Claims;
using Admin.API.Application.Common;
using Admin.API.Application.DTOs;
using Admin.API.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Admin.API.Controllers;

[ApiController]
[Route("api/v1/admin/economy")]
[Authorize(Roles = "PlatformAdmin")]
public sealed class AdminEconomyController : ControllerBase {
    private readonly IPlatformFeeService _feeService;

    public AdminEconomyController(IPlatformFeeService feeService) {
        _feeService = feeService;
    }

    [HttpGet("fee")]
    public async Task<IActionResult> GetFee(CancellationToken cancellationToken = default) {
        var result = await _feeService.GetConfigAsync(cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ToProblemResult(result.Error!);
    }

    [HttpPut("fee")]
    public async Task<IActionResult> UpdateFee(
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        [FromBody] UpdatePlatformFeeRequest request,
        CancellationToken cancellationToken = default
    ) {
        var sub = User.FindFirstValue("sub");
        if (!Guid.TryParse(sub, out var actorId) || actorId == Guid.Empty) {
            return ToProblemResult(AdminErrors.Unauthenticated("Authenticated token is missing a valid user subject."));
        }

        var result = await _feeService.UpdateConfigAsync(actorId, idempotencyKey, request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ToProblemResult(result.Error!);
    }

    [HttpGet("fee/audits")]
    public async Task<IActionResult> GetFeeAudits(
        [FromQuery] int limit = 20,
        CancellationToken cancellationToken = default
    ) {
        var result = await _feeService.GetAuditsAsync(limit, cancellationToken);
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
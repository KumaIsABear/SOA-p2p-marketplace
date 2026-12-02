using System.Security.Claims;
using Marketplace.API.Application.Common;
using Marketplace.API.Application.DTOs;
using Marketplace.API.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Marketplace.API.Controllers;

[ApiController]
[Route("api/v1/marketplace")]
public sealed class TradesController : ControllerBase
{
    private readonly ITradeQueryService _tradeQueryService;
    private readonly ITradeEscrowService _tradeEscrowService;

    public TradesController(
        ITradeQueryService tradeQueryService,
        ITradeEscrowService tradeEscrowService)
    {
        _tradeQueryService = tradeQueryService;
        _tradeEscrowService = tradeEscrowService;
    }

    [HttpGet("history")]
    [Authorize(Roles = "Player")]
    public async Task<ActionResult<TradePageDto>> GetHistory(
        [FromQuery] string? side = null,
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] DateTimeOffset? from = null,
        [FromQuery] DateTimeOffset? to = null,
        CancellationToken ct = default)
    {
        var userId = GetAuthenticatedUserId();
        var result = await _tradeQueryService.GetHistoryAsync(userId, side, status, page, pageSize, from, to, ct);
        return Ok(result);
    }

    [HttpGet("trades/{tradeId:guid}")]
    [Authorize(Roles = "Player")]
    public async Task<ActionResult<TradeDto>> GetTrade(
        [FromRoute] Guid tradeId,
        CancellationToken ct)
    {
        var userId = GetAuthenticatedUserId();
        var result = await _tradeQueryService.GetTradeAsync(userId, tradeId, ct);
        return Ok(result);
    }

    [HttpPost("trades/{tradeId:guid}/confirm")]
    [Authorize(Roles = "Player")]
    public async Task<ActionResult<TradeDto>> ConfirmTrade(
        [FromRoute] Guid tradeId,
        CancellationToken ct)
    {
        var buyerId = GetAuthenticatedUserId();
        var result = await _tradeEscrowService.ConfirmTradeAsync(buyerId, tradeId, ct);
        return Ok(result);
    }

    [HttpPost("trades/{tradeId:guid}/dispute")]
    [Authorize(Roles = "Player")]
    public async Task<ActionResult<TradeDto>> DisputeTrade(
        [FromRoute] Guid tradeId,
        [FromBody] DisputeTradeRequest request,
        CancellationToken ct)
    {
        var buyerId = GetAuthenticatedUserId();
        var result = await _tradeEscrowService.DisputeTradeAsync(buyerId, tradeId, request, ct);
        return Ok(result);
    }

    [HttpGet("trades/{tradeId:guid}/receipt")]
    [Authorize(Roles = "Player,PlatformAdmin,CS")]
    public async Task<ActionResult<TradeReceiptDto>> GetReceipt(
        [FromRoute] Guid tradeId,
        CancellationToken ct)
    {
        var userId = GetAuthenticatedUserId();
        var isStaff = User.IsInRole("PlatformAdmin") || User.IsInRole("CS");
        var result = await _tradeEscrowService.GetReceiptAsync(userId, isStaff, tradeId, ct);
        return Ok(result);
    }

    [HttpPost("trades/{tradeId:guid}/receipt/verify")]
    [Authorize(Roles = "Player,PlatformAdmin,CS")]
    public async Task<ActionResult<ReceiptVerificationDto>> VerifyReceipt(
        [FromRoute] Guid tradeId,
        CancellationToken ct)
    {
        var userId = GetAuthenticatedUserId();
        var isStaff = User.IsInRole("PlatformAdmin") || User.IsInRole("CS");
        var result = await _tradeEscrowService.VerifyReceiptAsync(userId, isStaff, tradeId, ct);
        return Ok(result);
    }

    private Guid GetAuthenticatedUserId()
    {
        var sub = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(sub, out var userId))
            throw new MarketplaceApiException(401, MarketplaceErrorCodes.Unauthenticated, "Missing or invalid user subject claim.");

        return userId;
    }
}
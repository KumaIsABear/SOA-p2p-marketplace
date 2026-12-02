using Marketplace.Contracts.V1;
using Microsoft.AspNetCore.Mvc;
using Wallet.API.Application.DTOs;
using Wallet.API.Application.Services;
using Wallet.API.Infrastructure.Security;

namespace Wallet.API.Controllers;

[ApiController]
[Route("internal/v1/wallet")]
public sealed class InternalWalletController : ControllerBase
{
    private readonly IWalletQueryService _walletQueryService;
    private readonly IWalletSagaService _walletSagaService;

    public InternalWalletController(
        IWalletQueryService walletQueryService,
        IWalletSagaService walletSagaService)
    {
        _walletQueryService = walletQueryService;
        _walletSagaService = walletSagaService;
    }

    [HttpPost("bids/hold")]
    [RequireServiceCaller("marketplace")]
    public async Task<ActionResult<BidHoldResponse>> HoldBidFunds(
        [FromBody] HoldBidFundsRequest request,
        CancellationToken cancellationToken)
    {
        var hold = await _walletSagaService.HoldBidFundsAsync(request, cancellationToken);
        return Ok(hold);
    }

    [HttpPost("bids/{bidId:guid}/attach-trade")]
    [RequireServiceCaller("marketplace")]
    public async Task<ActionResult<BidHoldResponse>> AttachBidHoldToTrade(
        [FromRoute] Guid bidId,
        [FromBody] AttachBidHoldToTradeRequest request,
        CancellationToken cancellationToken)
    {
        var hold = await _walletSagaService.AttachBidHoldToTradeAsync(bidId, request, cancellationToken);
        return Ok(hold);
    }

    [HttpGet("trades/{tradeId}/trace")]
    [RequireServiceCaller("admin", "marketplace")]
    public async Task<ActionResult<WalletTradeTraceResponse>> GetTradeTrace(
        Guid tradeId,
        CancellationToken cancellationToken)
    {
        var trace = await _walletQueryService.GetTradeTraceAsync(tradeId, cancellationToken);
        return Ok(trace);
    }

    [HttpPost("receipts/verify")]
    [RequireServiceCaller("admin", "marketplace")]
    public async Task<ActionResult<SettlementReceiptVerificationResponse>> VerifySettlementReceipt(
        [FromBody] SettlementReceipt receipt,
        CancellationToken cancellationToken)
    {
        var result = await _walletQueryService.VerifySettlementReceiptAsync(receipt, cancellationToken);
        return Ok(result);
    }

    [HttpGet("supply")]
    [RequireServiceCaller("admin")]
    public async Task<ActionResult<WalletSupplyResponse>> GetSupply(CancellationToken cancellationToken)
    {
        var supply = await _walletQueryService.GetSupplyAsync(cancellationToken);
        return Ok(supply);
    }
}
using System.Text.Json;
using Marketplace.API.Application.Common;
using Marketplace.API.Application.DTOs;
using Marketplace.API.Application.Interfaces;
using Marketplace.API.Application.Options;
using Marketplace.API.Domain.Entities;
using Marketplace.API.Domain.Enums;
using Marketplace.API.Infrastructure.Persistence;
using Marketplace.Contracts.V1;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Marketplace.API.Application.Services;

public sealed class TradeEscrowService : ITradeEscrowService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly MarketplaceDbContext _db;
    private readonly IAuthStatusClient _authClient;
    private readonly IInventoryClient _inventoryClient;
    private readonly IWalletClient _walletClient;
    private readonly IDistributedListingLock _distributedLock;
    private readonly ISendEndpointProvider _sendEndpointProvider;
    private readonly EconomyOptions _economyOptions;
    private readonly ILogger<TradeEscrowService> _logger;

    public TradeEscrowService(
        MarketplaceDbContext db,
        IAuthStatusClient authClient,
        IInventoryClient inventoryClient,
        IWalletClient walletClient,
        IDistributedListingLock distributedLock,
        ISendEndpointProvider sendEndpointProvider,
        IOptions<EconomyOptions> economyOptions,
        ILogger<TradeEscrowService> logger)
    {
        _db = db;
        _authClient = authClient;
        _inventoryClient = inventoryClient;
        _walletClient = walletClient;
        _distributedLock = distributedLock;
        _sendEndpointProvider = sendEndpointProvider;
        _economyOptions = economyOptions.Value;
        _logger = logger;
    }

    public async Task<TradeDto> ConfirmTradeAsync(Guid buyerId, Guid tradeId, CancellationToken ct)
    {
        await EnsureNotBannedAsync(buyerId, ct);

        await using var lease = await _distributedLock.TryAcquireAsync(tradeId, TimeSpan.FromSeconds(_economyOptions.ListingLockTtlSeconds), ct);
        if (lease is null)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.ListingBusy, "Trade is currently being updated.");

        var trade = await _db.TradeHistories.SingleOrDefaultAsync(x => x.TradeId == tradeId, ct);
        if (trade is null || trade.BuyerId != buyerId)
            throw new MarketplaceApiException(404, MarketplaceErrorCodes.TradeNotFound, "Trade was not found.");

        if (trade.Status is TradeStatus.Settling or TradeStatus.Finalizing or TradeStatus.Completed)
            return TradeQueryService.ToDto(trade);

        if (trade.Status != TradeStatus.AwaitingConfirmation)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.TradeNotConfirmable, $"Trade in status '{trade.Status}' cannot be confirmed.");

        var saga = await _db.SagaStates.SingleOrDefaultAsync(x => x.TradeId == tradeId, ct);
        if (saga is null || saga.CurrentState != nameof(TradeStatus.AwaitingConfirmation))
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.TradeNotConfirmable, "Trade saga is not awaiting confirmation.");

        var now = DateTimeOffset.UtcNow;
        var nextOpId = Guid.NewGuid();

        saga.CurrentState = nameof(TradeStatus.Settling);
        saga.CurrentOperationId = nextOpId;
        saga.RetryCount = 0;
        saga.UpdatedAt = now;

        trade.Status = TradeStatus.Settling;
        trade.ConfirmedAt = now;
        trade.UpdatedAt = now;

        _db.SagaSteps.Add(new SagaStep
        {
            StepId = Guid.NewGuid(),
            TradeId = tradeId,
            Step = "BuyerConfirmed",
            Outcome = "Succeeded",
            At = now
        });

        _db.SagaSteps.Add(new SagaStep
        {
            StepId = Guid.NewGuid(),
            TradeId = tradeId,
            Step = "SettleTrade",
            Outcome = "Pending",
            At = now
        });

        var walletEndpoint = await _sendEndpointProvider.GetSendEndpoint(QueueNames.WalletCommandsUri);
        await walletEndpoint.Send(
            new SettleTradeCommand(
                CorrelationId: tradeId,
                OperationId: nextOpId,
                TradeId: tradeId,
                BuyerId: trade.BuyerId,
                SellerId: trade.SellerId,
                GrossGem: trade.GrossGem,
                FeeGem: trade.FeeGem,
                SellerNetGem: trade.SellerNetGem,
                WinningBidId: trade.WinningBidId
            ),
            ct
        );

        await _db.SaveChangesAsync(ct);
        return TradeQueryService.ToDto(trade);
    }

    public async Task<TradeDto> DisputeTradeAsync(Guid buyerId, Guid tradeId, DisputeTradeRequest request, CancellationToken ct)
    {
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
            throw new MarketplaceApiException(400, MarketplaceErrorCodes.ValidationError, "Dispute reason must be between 1 and 500 characters.");

        await EnsureNotBannedAsync(buyerId, ct);

        await using var lease = await _distributedLock.TryAcquireAsync(tradeId, TimeSpan.FromSeconds(_economyOptions.ListingLockTtlSeconds), ct);
        if (lease is null)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.ListingBusy, "Trade is currently being updated.");

        var trade = await _db.TradeHistories.SingleOrDefaultAsync(x => x.TradeId == tradeId, ct);
        if (trade is null || trade.BuyerId != buyerId)
            throw new MarketplaceApiException(404, MarketplaceErrorCodes.TradeNotFound, "Trade was not found.");

        if (trade.Status == TradeStatus.Disputed)
            return TradeQueryService.ToDto(trade);

        if (trade.Status != TradeStatus.AwaitingConfirmation)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.TradeNotDisputable, $"Trade in status '{trade.Status}' cannot be disputed.");

        var saga = await _db.SagaStates.SingleOrDefaultAsync(x => x.TradeId == tradeId, ct);
        if (saga is null || saga.CurrentState != nameof(TradeStatus.AwaitingConfirmation))
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.TradeNotDisputable, "Trade saga is not awaiting confirmation.");

        var now = DateTimeOffset.UtcNow;

        saga.CurrentState = nameof(TradeStatus.Disputed);
        saga.DisputeReason = reason;
        saga.RequiresReview = true;
        saga.UpdatedAt = now;

        trade.Status = TradeStatus.Disputed;
        trade.DisputedAt = now;
        trade.DisputeReason = reason;
        trade.RequiresReview = true;
        trade.UpdatedAt = now;

        _db.SagaSteps.Add(new SagaStep
        {
            StepId = Guid.NewGuid(),
            TradeId = tradeId,
            Step = "BuyerDisputed",
            Outcome = "Disputed",
            ErrorCode = "DISPUTE_OPENED",
            At = now
        });

        await _db.SaveChangesAsync(ct);
        return TradeQueryService.ToDto(trade);
    }

    public async Task<TradeReceiptDto> GetReceiptAsync(Guid requesterId, bool isStaff, Guid tradeId, CancellationToken ct)
    {
        await EnsureNotBannedAsync(requesterId, ct);

        var trade = await _db.TradeHistories
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.TradeId == tradeId, ct);

        if (trade is null || (!isStaff && trade.BuyerId != requesterId && trade.SellerId != requesterId))
            throw new MarketplaceApiException(404, MarketplaceErrorCodes.TradeNotFound, "Trade was not found.");

        var transferReceipt = Deserialize<TransferReceipt>(trade.TransferReceiptJson);
        var settlementReceipt = Deserialize<SettlementReceipt>(trade.SettlementReceiptJson);

        if (transferReceipt is null && settlementReceipt is null)
            throw new MarketplaceApiException(404, MarketplaceErrorCodes.ReceiptNotAvailable, "Receipts are not yet available for this trade.");

        return new TradeReceiptDto(
            trade.TradeId,
            trade.ListingId,
            trade.GameId,
            trade.Status,
            transferReceipt,
            settlementReceipt
        );
    }

    public async Task<ReceiptVerificationDto> VerifyReceiptAsync(Guid requesterId, bool isStaff, Guid tradeId, CancellationToken ct)
    {
        await EnsureNotBannedAsync(requesterId, ct);

        var trade = await _db.TradeHistories
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.TradeId == tradeId, ct);

        if (trade is null || (!isStaff && trade.BuyerId != requesterId && trade.SellerId != requesterId))
            throw new MarketplaceApiException(404, MarketplaceErrorCodes.TradeNotFound, "Trade was not found.");

        var transferReceipt = Deserialize<TransferReceipt>(trade.TransferReceiptJson);
        var settlementReceipt = Deserialize<SettlementReceipt>(trade.SettlementReceiptJson);

        ReceiptCheckResultDto invCheck;
        if (transferReceipt is null)
        {
            invCheck = new ReceiptCheckResultDto(false, false, "TransferReceipt not yet issued.");
        }
        else
        {
            var resp = await _inventoryClient.VerifyTransferReceiptAsync(transferReceipt, ct);
            invCheck = resp is null
                ? new ReceiptCheckResultDto(true, false, "Inventory service unavailable for verification.")
                : new ReceiptCheckResultDto(true, resp.Valid, resp.Valid ? $"Verified ({resp.CurrentStatus})." : (resp.Reason ?? "Invalid signature or record mismatch."));
        }

        ReceiptCheckResultDto walletCheck;
        if (settlementReceipt is null)
        {
            walletCheck = new ReceiptCheckResultDto(false, false, "SettlementReceipt not yet issued (escrow not settled).");
        }
        else
        {
            var resp = await _walletClient.VerifySettlementReceiptAsync(settlementReceipt, ct);
            walletCheck = resp is null
                ? new ReceiptCheckResultDto(true, false, "Wallet service unavailable for verification.")
                : new ReceiptCheckResultDto(true, resp.Valid, resp.Valid ? $"Verified ({resp.CurrentStatus})." : (resp.Reason ?? "Invalid signature or ledger mismatch."));
        }

        var allVerified = invCheck.Present && invCheck.Verified &&
            (trade.Status == TradeStatus.Completed
                ? walletCheck.Present && walletCheck.Verified
                : (!walletCheck.Present || walletCheck.Verified));

        return new ReceiptVerificationDto(
            trade.TradeId,
            allVerified,
            invCheck,
            walletCheck,
            DateTimeOffset.UtcNow
        );
    }

    public async Task<int> AutoConfirmExpiredTradesAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var expiredIds = await _db.TradeHistories
            .AsNoTracking()
            .Where(x => x.Status == TradeStatus.AwaitingConfirmation && x.ConfirmDeadlineAt != null && x.ConfirmDeadlineAt <= now)
            .OrderBy(x => x.ConfirmDeadlineAt)
            .Select(x => x.TradeId)
            .Take(20)
            .ToListAsync(ct);

        var count = 0;
        foreach (var tradeId in expiredIds)
        {
            if (await TryAutoConfirmSingleAsync(tradeId, ct))
                count++;
        }

        return count;
    }

    private async Task<bool> TryAutoConfirmSingleAsync(Guid tradeId, CancellationToken ct)
    {
        await using var lease = await _distributedLock.TryAcquireAsync(tradeId, TimeSpan.FromSeconds(_economyOptions.ListingLockTtlSeconds), ct);
        if (lease is null)
            return false;

        var trade = await _db.TradeHistories.SingleOrDefaultAsync(x => x.TradeId == tradeId, ct);
        var now = DateTimeOffset.UtcNow;
        if (trade is null || trade.Status != TradeStatus.AwaitingConfirmation || !trade.ConfirmDeadlineAt.HasValue || trade.ConfirmDeadlineAt.Value > now)
            return false;

        if (string.IsNullOrEmpty(trade.TransferReceiptJson))
        {
            _logger.LogWarning("Skipping auto-confirm for trade {TradeId} because TransferReceipt is missing.", tradeId);
            return false;
        }

        var saga = await _db.SagaStates.SingleOrDefaultAsync(x => x.TradeId == tradeId, ct);
        if (saga is null || saga.CurrentState != nameof(TradeStatus.AwaitingConfirmation))
            return false;

        var nextOpId = Guid.NewGuid();
        saga.CurrentState = nameof(TradeStatus.Settling);
        saga.CurrentOperationId = nextOpId;
        saga.RetryCount = 0;
        saga.UpdatedAt = now;

        trade.Status = TradeStatus.Settling;
        trade.ConfirmedAt = now;
        trade.UpdatedAt = now;

        _db.SagaSteps.Add(new SagaStep
        {
            StepId = Guid.NewGuid(),
            TradeId = tradeId,
            Step = "AutoConfirmed",
            Outcome = "Succeeded",
            At = now
        });

        _db.SagaSteps.Add(new SagaStep
        {
            StepId = Guid.NewGuid(),
            TradeId = tradeId,
            Step = "SettleTrade",
            Outcome = "Pending",
            At = now
        });

        var walletEndpoint = await _sendEndpointProvider.GetSendEndpoint(QueueNames.WalletCommandsUri);
        await walletEndpoint.Send(
            new SettleTradeCommand(
                CorrelationId: tradeId,
                OperationId: nextOpId,
                TradeId: tradeId,
                BuyerId: trade.BuyerId,
                SellerId: trade.SellerId,
                GrossGem: trade.GrossGem,
                FeeGem: trade.FeeGem,
                SellerNetGem: trade.SellerNetGem,
                WinningBidId: trade.WinningBidId
            ),
            ct
        );

        await _db.SaveChangesAsync(ct);
        return true;
    }

    private async Task EnsureNotBannedAsync(Guid userId, CancellationToken ct)
    {
        var access = await _authClient.GetAccessStatusAsync(userId, ct);
        if (string.Equals(access.Status, "Banned", StringComparison.OrdinalIgnoreCase))
            throw new MarketplaceApiException(403, MarketplaceErrorCodes.AccountBanned, "Account is banned.");
    }

    public static T? Deserialize<T>(string? json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }
}
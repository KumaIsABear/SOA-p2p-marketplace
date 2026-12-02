using System.Security.Cryptography;
using System.Text;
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

public sealed class InternalMarketplaceService : IInternalMarketplaceService
{
    private const string ResolveDisputeOperation = "ResolveDispute";

    private readonly MarketplaceDbContext _db;
    private readonly IDistributedListingLock _distributedLock;
    private readonly ISendEndpointProvider _sendEndpointProvider;
    private readonly EconomyOptions _economyOptions;

    public InternalMarketplaceService(
        MarketplaceDbContext db,
        IDistributedListingLock distributedLock,
        ISendEndpointProvider sendEndpointProvider,
        IOptions<EconomyOptions> economyOptions)
    {
        _db = db;
        _distributedLock = distributedLock;
        _sendEndpointProvider = sendEndpointProvider;
        _economyOptions = economyOptions.Value;
    }

    public async Task<MarketTradeTraceDto> GetTradeTraceAsync(Guid tradeId, CancellationToken ct)
    {
        var trade = await _db.TradeHistories
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.TradeId == tradeId, ct);

        if (trade is null)
            throw new MarketplaceApiException(404, MarketplaceErrorCodes.TradeNotFound, "Trade was not found.");

        var steps = await _db.SagaSteps
            .AsNoTracking()
            .Where(x => x.TradeId == tradeId)
            .OrderBy(x => x.At)
            .ThenBy(x => x.StepId)
            .Select(x => new SagaStepDto(x.Step, x.Outcome, x.At, x.ErrorCode))
            .ToListAsync(ct);

        var transferReceipt = TradeEscrowService.Deserialize<TransferReceipt>(trade.TransferReceiptJson);
        var settlementReceipt = TradeEscrowService.Deserialize<SettlementReceipt>(trade.SettlementReceiptJson);

        return new MarketTradeTraceDto(TradeQueryService.ToDto(trade), trade.TradeId, transferReceipt, settlementReceipt, steps);
    }

    public async Task<TradePageDto> SearchTradesByUserAsync(
        Guid userId,
        string? status,
        int page,
        int pageSize,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken ct)
    {
        var errors = new List<string>();

        if (userId == Guid.Empty)
            errors.Add("userId is required.");

        TradeStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (Enum.TryParse<TradeStatus>(status.Trim(), ignoreCase: true, out var s))
                parsedStatus = s;
            else
                errors.Add($"Invalid trade status '{status}'.");
        }

        if (page < 1)
            errors.Add("page must be at least 1.");

        if (pageSize is < 1 or > 100)
            errors.Add("pageSize must be between 1 and 100.");

        if (from.HasValue && to.HasValue && from.Value > to.Value)
            errors.Add("from cannot be later than to.");

        if (errors.Count > 0)
            throw new MarketplaceApiException(400, MarketplaceErrorCodes.ValidationError, "Request validation failed.", errors.ToArray());

        IQueryable<TradeHistory> query = _db.TradeHistories
            .AsNoTracking()
            .Where(x => x.BuyerId == userId || x.SellerId == userId);

        if (parsedStatus.HasValue)
            query = query.Where(x => x.Status == parsedStatus.Value);

        if (from.HasValue)
            query = query.Where(x => x.CreatedAt >= from.Value.ToUniversalTime());

        if (to.HasValue)
            query = query.Where(x => x.CreatedAt < to.Value.ToUniversalTime());

        var totalCount = await query.LongCountAsync(ct);

        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.TradeId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => TradeQueryService.ToDto(x))
            .ToListAsync(ct);

        return new TradePageDto(items, page, pageSize, totalCount);
    }

    public async Task<TradePageDto> GetDisputesAsync(int page, int pageSize, CancellationToken ct)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            throw new MarketplaceApiException(400, MarketplaceErrorCodes.ValidationError, "page must be >= 1 and pageSize between 1 and 100.");

        var query = _db.TradeHistories
            .AsNoTracking()
            .Where(x => x.Status == TradeStatus.Disputed);

        var totalCount = await query.LongCountAsync(ct);

        var items = await query
            .OrderBy(x => x.DisputedAt ?? x.UpdatedAt)
            .ThenBy(x => x.TradeId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => TradeQueryService.ToDto(x))
            .ToListAsync(ct);

        return new TradePageDto(items, page, pageSize, totalCount);
    }

    public async Task<TradeDto> ResolveDisputeAsync(Guid tradeId, ResolveDisputeRequest request, CancellationToken ct)
    {
        var decision = request.Decision?.Trim() ?? string.Empty;
        var isSettle = string.Equals(decision, "Settle", StringComparison.OrdinalIgnoreCase);
        var isRefund = string.Equals(decision, "Refund", StringComparison.OrdinalIgnoreCase);

        if (!isSettle && !isRefund)
            throw new MarketplaceApiException(400, MarketplaceErrorCodes.ValidationError, "decision must be 'Refund' or 'Settle'.");

        if (request.ActorId == Guid.Empty)
            throw new MarketplaceApiException(400, MarketplaceErrorCodes.ValidationError, "actorId is required.");

        if (request.OperationId == Guid.Empty)
            throw new MarketplaceApiException(400, MarketplaceErrorCodes.ValidationError, "operationId is required.");

        var normalizedDecision = isSettle ? "Settle" : "Refund";
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? normalizedDecision : request.Reason.Trim();
        var scope = $"dispute:{tradeId:D}";
        var idempKey = request.OperationId.ToString("D");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{tradeId:D}|{normalizedDecision}|{reason}")));

        var existingIdemp = await _db.HttpIdempotencyRecords
            .AsNoTracking()
            .SingleOrDefaultAsync(x =>
                x.ActorId == request.ActorId &&
                x.Operation == ResolveDisputeOperation &&
                x.ResourceScope == scope &&
                x.IdempotencyKey == idempKey, ct);

        if (existingIdemp is not null)
        {
            if (!string.Equals(existingIdemp.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                throw new MarketplaceApiException(409, MarketplaceErrorCodes.IdempotencyConflict, "operationId was already used with a different resolution payload.");

            var replayed = await _db.TradeHistories.AsNoTracking().SingleOrDefaultAsync(x => x.TradeId == tradeId, ct);
            if (replayed is null)
                throw new MarketplaceApiException(404, MarketplaceErrorCodes.TradeNotFound, "Trade was not found.");

            return TradeQueryService.ToDto(replayed);
        }

        await using var lease = await _distributedLock.TryAcquireAsync(tradeId, TimeSpan.FromSeconds(_economyOptions.ListingLockTtlSeconds), ct);
        if (lease is null)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.ListingBusy, "Trade is currently being updated.");

        var trade = await _db.TradeHistories.SingleOrDefaultAsync(x => x.TradeId == tradeId, ct);
        if (trade is null)
            throw new MarketplaceApiException(404, MarketplaceErrorCodes.TradeNotFound, "Trade was not found.");

        if (trade.Status != TradeStatus.Disputed)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.TradeNotDisputed, $"Trade in status '{trade.Status}' is not disputed.");

        var saga = await _db.SagaStates.SingleOrDefaultAsync(x => x.TradeId == tradeId, ct);
        if (saga is null || saga.CurrentState != nameof(TradeStatus.Disputed))
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.TradeNotDisputed, "Trade saga is not in Disputed state.");

        var now = DateTimeOffset.UtcNow;
        var nextOpId = Guid.NewGuid();

        _db.HttpIdempotencyRecords.Add(new HttpIdempotencyRecord
        {
            RecordId = Guid.NewGuid(),
            ActorId = request.ActorId,
            Operation = ResolveDisputeOperation,
            ResourceScope = scope,
            IdempotencyKey = idempKey,
            RequestFingerprint = fingerprint,
            ResourceId = tradeId,
            ResponseStatusCode = 200,
            CreatedAt = now,
            UpdatedAt = now
        });

        if (isSettle)
        {
            saga.CurrentState = nameof(TradeStatus.Settling);
            saga.CurrentOperationId = nextOpId;
            saga.RetryCount = 0;
            saga.RequiresReview = false;
            saga.UpdatedAt = now;

            trade.Status = TradeStatus.Settling;
            trade.ConfirmedAt = now;
            trade.RequiresReview = false;
            trade.UpdatedAt = now;

            _db.SagaSteps.Add(new SagaStep
            {
                StepId = Guid.NewGuid(),
                TradeId = tradeId,
                Step = "DisputeResolved",
                Outcome = "Settle",
                ErrorCode = reason.Length <= 64 ? reason : reason[..64],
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
        }
        else
        {
            saga.CurrentState = nameof(TradeStatus.ReversingItem);
            saga.CurrentOperationId = nextOpId;
            saga.RetryCount = 0;
            saga.RequiresReview = false;
            saga.FailureReason = "DISPUTE_REFUNDED";
            saga.UpdatedAt = now;

            trade.Status = TradeStatus.ReversingItem;
            trade.FailureCode = "DISPUTE_REFUNDED";
            trade.RequiresReview = false;
            trade.UpdatedAt = now;

            _db.SagaSteps.Add(new SagaStep
            {
                StepId = Guid.NewGuid(),
                TradeId = tradeId,
                Step = "DisputeResolved",
                Outcome = "Refund",
                ErrorCode = reason.Length <= 64 ? reason : reason[..64],
                At = now
            });

            _db.SagaSteps.Add(new SagaStep
            {
                StepId = Guid.NewGuid(),
                TradeId = tradeId,
                Step = "ReverseItemTransfer",
                Outcome = "Pending",
                At = now
            });

            var invEndpoint = await _sendEndpointProvider.GetSendEndpoint(QueueNames.InventoryCommandsUri);
            await invEndpoint.Send(
                new ReverseItemTransferCommand(
                    CorrelationId: tradeId,
                    OperationId: nextOpId,
                    TradeId: tradeId,
                    GameId: trade.GameId,
                    ListingId: trade.ListingId,
                    ItemId: trade.ItemId,
                    SellerId: trade.SellerId,
                    BuyerId: trade.BuyerId
                ),
                ct
            );
        }

        await _db.SaveChangesAsync(ct);
        return TradeQueryService.ToDto(trade);
    }

    public async Task<MarketListingStatsDto> GetStatsAsync(CancellationToken ct)
    {
        var count = await _db.Listings
            .AsNoTracking()
            .LongCountAsync(x => x.Status == ListingStatus.Active, ct);

        return new MarketListingStatsDto(count, DateTimeOffset.UtcNow);
    }
}
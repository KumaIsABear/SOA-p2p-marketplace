using Marketplace.API.Application.DTOs;
using Marketplace.API.Application.Interfaces;
using Marketplace.API.Application.Options;
using Marketplace.API.Domain.Entities;
using Marketplace.API.Domain.Enums;
using Marketplace.API.Domain.Services;
using Marketplace.API.Infrastructure.Persistence;
using Marketplace.Contracts.V1;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Marketplace.API.Application.Services;

public sealed class AuctionClosingService : IAuctionClosingService
{
    private readonly MarketplaceDbContext _db;
    private readonly IDistributedListingLock _listingLock;
    private readonly IWalletClient _walletClient;
    private readonly IPublishEndpoint _publishEndpoint;
    private readonly ISendEndpointProvider _sendEndpointProvider;
    private readonly EconomyOptions _economyOptions;
    private readonly ILogger<AuctionClosingService> _logger;

    public AuctionClosingService(
        MarketplaceDbContext db,
        IDistributedListingLock listingLock,
        IWalletClient walletClient,
        IPublishEndpoint publishEndpoint,
        ISendEndpointProvider sendEndpointProvider,
        IOptions<EconomyOptions> economyOptions,
        ILogger<AuctionClosingService> logger)
    {
        _db = db;
        _listingLock = listingLock;
        _walletClient = walletClient;
        _publishEndpoint = publishEndpoint;
        _sendEndpointProvider = sendEndpointProvider;
        _economyOptions = economyOptions.Value;
        _logger = logger;
    }

    public async Task<int> CloseExpiredAuctionsAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var expiredIds = await _db.Listings
            .AsNoTracking()
            .Where(x => x.ListingType == ListingType.Auction && x.Status == ListingStatus.Active && x.EndsAt != null && x.EndsAt <= now)
            .OrderBy(x => x.EndsAt)
            .Select(x => x.ListingId)
            .Take(20)
            .ToListAsync(ct);

        var closedCount = 0;
        foreach (var listingId in expiredIds)
        {
            if (await TryCloseAuctionAsync(listingId, ct))
                closedCount++;
        }

        return closedCount;
    }

    private async Task<bool> TryCloseAuctionAsync(Guid listingId, CancellationToken ct)
    {
        await using var lease = await _listingLock.TryAcquireAsync(listingId, TimeSpan.FromSeconds(_economyOptions.ListingLockTtlSeconds), ct);
        if (lease is null)
            return false;

        var listing = await _db.Listings.SingleOrDefaultAsync(x => x.ListingId == listingId, ct);
        var now = DateTimeOffset.UtcNow;
        if (listing is null || listing.Status != ListingStatus.Active || listing.ListingType != ListingType.Auction || !listing.EndsAt.HasValue || listing.EndsAt.Value > now)
            return false;

        if (listing.BidCount == 0 || !listing.HighestBidderId.HasValue || !listing.WinningBidId.HasValue || !listing.CurrentHighestBid.HasValue)
        {
            listing.Status = ListingStatus.Expired;
            listing.Version++;
            listing.UpdatedAt = now;

            await _publishEndpoint.Publish(
                new ListingExpiredEvent(listingId, Guid.NewGuid(), now, listing.ToSnapshot()),
                ct
            );

            var invEndpoint = await _sendEndpointProvider.GetSendEndpoint(QueueNames.InventoryCommandsUri);
            await invEndpoint.Send(
                new UnlockItemCommand(listingId, Guid.NewGuid(), listing.ListingId, listing.ItemId, listing.SellerId),
                ct
            );

            await _db.SaveChangesAsync(ct);
            return true;
        }

        var winnerId = listing.HighestBidderId.Value;
        var winningBidId = listing.WinningBidId.Value;
        var winningAmount = listing.CurrentHighestBid.Value;
        var tradeId = Guid.NewGuid();
        var operationId = Guid.NewGuid();

        var attachResult = await _walletClient.AttachBidHoldToTradeAsync(
            winningBidId,
            new AttachBidHoldToTradeRequestDto(listing.ListingId, tradeId, winnerId, winningAmount),
            ct
        );

        if (attachResult.Outcome != WalletCallOutcomeType.Succeeded)
        {
            _logger.LogWarning("Could not attach winning bid hold {BidId} for auction {ListingId}: {Code} {Detail}", winningBidId, listingId, attachResult.ErrorCode, attachResult.ErrorDetail);
            return false;
        }

        var amounts = PriceCalculator.ComputeTradeAmountsFromGross(winningAmount, listing.FeeBasisPoints);
        var unitPrice = Math.Max(1, winningAmount / listing.Quantity);

        var winningBid = await _db.Bids.SingleOrDefaultAsync(x => x.BidId == winningBidId, ct);
        if (winningBid is not null)
        {
            winningBid.Status = BidStatus.Won;
            winningBid.UpdatedAt = now;
        }

        listing.Status = ListingStatus.Processing;
        listing.UnitPrice = unitPrice;
        listing.GrossGem = amounts.GrossGem;
        listing.FeeGem = amounts.FeeGem;
        listing.SellerNetGem = amounts.SellerNetGem;
        listing.Version++;
        listing.UpdatedAt = now;

        var trade = new TradeHistory
        {
            TradeId = tradeId,
            ListingId = listing.ListingId,
            GameId = listing.GameId,
            BuyerId = winnerId,
            SellerId = listing.SellerId,
            ItemId = listing.ItemId,
            TemplateId = listing.TemplateId,
            WinningBidId = winningBidId,
            Quantity = listing.Quantity,
            UnitPrice = unitPrice,
            GrossGem = amounts.GrossGem,
            FeeGem = amounts.FeeGem,
            SellerNetGem = amounts.SellerNetGem,
            Status = TradeStatus.Transferring,
            IdempotencyKey = $"auction:{listing.ListingId:D}",
            CreatedAt = now,
            UpdatedAt = now
        };

        var sagaState = new TradeSagaState
        {
            CorrelationId = tradeId,
            TradeId = tradeId,
            ListingId = listing.ListingId,
            GameId = listing.GameId,
            BuyerId = winnerId,
            SellerId = listing.SellerId,
            ItemId = listing.ItemId,
            TemplateId = listing.TemplateId,
            WinningBidId = winningBidId,
            Quantity = listing.Quantity,
            UnitPrice = unitPrice,
            GrossGem = amounts.GrossGem,
            FeeGem = amounts.FeeGem,
            SellerNetGem = amounts.SellerNetGem,
            CurrentState = nameof(TradeStatus.Transferring),
            CurrentOperationId = operationId,
            RetryCount = 0,
            RequiresReview = false,
            UpdatedAt = now
        };

        _db.TradeHistories.Add(trade);
        _db.SagaStates.Add(sagaState);
        _db.SagaSteps.Add(new SagaStep
        {
            StepId = Guid.NewGuid(),
            TradeId = tradeId,
            Step = "AuctionClosed",
            Outcome = "FundsAttached",
            At = now
        });

        await _publishEndpoint.Publish(
            new ListingProcessingEvent(tradeId, Guid.NewGuid(), now, listing.ToSnapshot()),
            ct
        );

        var invTransferEndpoint = await _sendEndpointProvider.GetSendEndpoint(QueueNames.InventoryCommandsUri);
        await invTransferEndpoint.Send(
            new TransferItemCommand(
                tradeId,
                operationId,
                tradeId,
                listing.GameId,
                listing.ListingId,
                listing.ItemId,
                listing.TemplateId,
                listing.SellerId,
                winnerId,
                listing.Quantity
            ),
            ct
        );

        await _db.SaveChangesAsync(ct);
        return true;
    }
}
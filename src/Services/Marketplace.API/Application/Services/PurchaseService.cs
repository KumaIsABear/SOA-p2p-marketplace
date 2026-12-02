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

public sealed class PurchaseService : IPurchaseService
{
    private readonly MarketplaceDbContext _db;
    private readonly IAuthStatusClient _authClient;
    private readonly IDistributedListingLock _listingLock;
    private readonly IPublishEndpoint _publishEndpoint;
    private readonly ISendEndpointProvider _sendEndpointProvider;
    private readonly EconomyOptions _economyOptions;

    public PurchaseService(
        MarketplaceDbContext db,
        IAuthStatusClient authClient,
        IDistributedListingLock listingLock,
        IPublishEndpoint publishEndpoint,
        ISendEndpointProvider sendEndpointProvider,
        IOptions<EconomyOptions> economyOptions)
    {
        _db = db;
        _authClient = authClient;
        _listingLock = listingLock;
        _publishEndpoint = publishEndpoint;
        _sendEndpointProvider = sendEndpointProvider;
        _economyOptions = economyOptions.Value;
    }

    public async Task<PurchaseAcceptedDto> PurchaseListingAsync(
        Guid buyerId,
        Guid listingId,
        string idempotencyKey,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new MarketplaceApiException(400, MarketplaceErrorCodes.ValidationError, "Idempotency-Key header is required.");

        var access = await _authClient.GetAccessStatusAsync(buyerId, ct);
        if (string.Equals(access.Status, "Banned", StringComparison.OrdinalIgnoreCase))
            throw new MarketplaceApiException(403, MarketplaceErrorCodes.AccountBanned, "Account is banned.");
        if (string.Equals(access.Status, "TradeRestricted", StringComparison.OrdinalIgnoreCase) || !access.CanTrade)
            throw new MarketplaceApiException(403, MarketplaceErrorCodes.TradeRestricted, "Account is restricted from trading.");

        var trimmedKey = idempotencyKey.Trim();
        var existingTrade = await _db.TradeHistories
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.BuyerId == buyerId && x.IdempotencyKey == trimmedKey, ct);

        if (existingTrade is not null)
        {
            if (existingTrade.ListingId != listingId)
                throw new MarketplaceApiException(409, MarketplaceErrorCodes.IdempotencyConflict, "Idempotency-Key was already used for another listing.");

            return ToAcceptedDto(existingTrade);
        }

        await using var lease = await _listingLock.TryAcquireAsync(listingId, TimeSpan.FromSeconds(_economyOptions.ListingLockTtlSeconds), ct);
        if (lease is null)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.ListingBusy, "Listing is currently being purchased by another buyer.");

        var listing = await _db.Listings.AsNoTracking().SingleOrDefaultAsync(x => x.ListingId == listingId, ct);
        if (listing is null)
            throw new MarketplaceApiException(404, MarketplaceErrorCodes.ListingNotFound, "Listing was not found.");
        if (listing.ListingType != ListingType.FixedPrice)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.InvalidListingType, "Auction listings cannot be purchased directly; place a bid instead.");
        if (listing.Status != ListingStatus.Active)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.ListingNotActive, "Listing is no longer active.");
        if (listing.SellerId == buyerId)
            throw new MarketplaceApiException(422, MarketplaceErrorCodes.SelfPurchase, "You cannot purchase your own listing.");

        var now = DateTimeOffset.UtcNow;
        var expectedVersion = listing.Version;
        var tradeId = Guid.NewGuid();
        var operationId = Guid.NewGuid();

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var updated = await _db.Listings
            .Where(x => x.ListingId == listingId
                && x.Status == ListingStatus.Active
                && x.ListingType == ListingType.FixedPrice
                && x.Version == expectedVersion)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, ListingStatus.Processing)
                .SetProperty(x => x.Version, expectedVersion + 1)
                .SetProperty(x => x.UpdatedAt, now), ct);

        if (updated == 0)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.ListingNotActive, "Listing is no longer active.");

        listing.Status = ListingStatus.Processing;
        listing.Version = expectedVersion + 1;
        listing.UpdatedAt = now;

        var trade = new TradeHistory
        {
            TradeId = tradeId,
            ListingId = listing.ListingId,
            GameId = listing.GameId,
            BuyerId = buyerId,
            SellerId = listing.SellerId,
            ItemId = listing.ItemId,
            TemplateId = listing.TemplateId,
            WinningBidId = null,
            Quantity = listing.Quantity,
            UnitPrice = listing.UnitPrice,
            GrossGem = listing.GrossGem,
            FeeGem = listing.FeeGem,
            SellerNetGem = listing.SellerNetGem,
            Status = TradeStatus.HoldingFunds,
            IdempotencyKey = trimmedKey,
            CreatedAt = now,
            UpdatedAt = now
        };

        var sagaState = new TradeSagaState
        {
            CorrelationId = tradeId,
            TradeId = tradeId,
            ListingId = listing.ListingId,
            GameId = listing.GameId,
            BuyerId = buyerId,
            SellerId = listing.SellerId,
            ItemId = listing.ItemId,
            TemplateId = listing.TemplateId,
            WinningBidId = null,
            Quantity = listing.Quantity,
            UnitPrice = listing.UnitPrice,
            GrossGem = listing.GrossGem,
            FeeGem = listing.FeeGem,
            SellerNetGem = listing.SellerNetGem,
            CurrentState = nameof(TradeStatus.HoldingFunds),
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
            Step = "PurchaseRequested",
            Outcome = "Accepted",
            At = now
        });

        await _publishEndpoint.Publish(
            new ListingProcessingEvent(tradeId, Guid.NewGuid(), now, listing.ToSnapshot()),
            ct
        );

        var walletEndpoint = await _sendEndpointProvider.GetSendEndpoint(QueueNames.WalletCommandsUri);
        await walletEndpoint.Send(
            new HoldBuyerFundsCommand(tradeId, operationId, tradeId, buyerId, listing.GrossGem),
            ct
        );

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return ToAcceptedDto(trade);
    }

    private static PurchaseAcceptedDto ToAcceptedDto(TradeHistory trade) => new(
        trade.TradeId,
        trade.ListingId,
        trade.Status,
        trade.GrossGem,
        trade.FeeGem,
        trade.SellerNetGem,
        $"/api/v1/marketplace/trades/{trade.TradeId:D}"
    );
}
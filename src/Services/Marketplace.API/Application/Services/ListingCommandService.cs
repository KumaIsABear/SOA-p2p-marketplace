using System.Security.Cryptography;
using System.Text;
using Marketplace.API.Application.Common;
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

public sealed class ListingCommandService : IListingCommandService
{
    private const string CreateListingOperation = "CreateListing";
    private const string PlaceBidOperation = "PlaceBid";

    private readonly MarketplaceDbContext _db;
    private readonly IAuthStatusClient _authClient;
    private readonly IInventoryClient _inventoryClient;
    private readonly IWalletClient _walletClient;
    private readonly IPlatformFeeProvider _feeProvider;
    private readonly IDistributedListingLock _listingLock;
    private readonly IPublishEndpoint _publishEndpoint;
    private readonly ISendEndpointProvider _sendEndpointProvider;
    private readonly EconomyOptions _economyOptions;
    private readonly ILogger<ListingCommandService> _logger;

    public ListingCommandService(
        MarketplaceDbContext db,
        IAuthStatusClient authClient,
        IInventoryClient inventoryClient,
        IWalletClient walletClient,
        IPlatformFeeProvider feeProvider,
        IDistributedListingLock listingLock,
        IPublishEndpoint publishEndpoint,
        ISendEndpointProvider sendEndpointProvider,
        IOptions<EconomyOptions> economyOptions,
        ILogger<ListingCommandService> logger)
    {
        _db = db;
        _authClient = authClient;
        _inventoryClient = inventoryClient;
        _walletClient = walletClient;
        _feeProvider = feeProvider;
        _listingLock = listingLock;
        _publishEndpoint = publishEndpoint;
        _sendEndpointProvider = sendEndpointProvider;
        _economyOptions = economyOptions.Value;
        _logger = logger;
    }

    public async Task<CreateListingOutcome> CreateListingAsync(
        Guid sellerId,
        string idempotencyKey,
        CreateListingRequest request,
        CancellationToken ct)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            errors.Add("Idempotency-Key header is required.");
        if (request.ItemId == Guid.Empty)
            errors.Add("itemId is required.");
        if (request.Quantity <= 0)
            errors.Add("quantity must be at least 1.");

        if (request.ListingType == ListingType.FixedPrice)
        {
            if (request.UnitPrice < PriceCalculator.MinimumListingPriceGem)
                errors.Add($"unitPrice must be at least {PriceCalculator.MinimumListingPriceGem} Gem for FixedPrice listings.");
        }
        else if (request.ListingType == ListingType.Auction)
        {
            if (request.StartingPrice < PriceCalculator.MinimumListingPriceGem)
                errors.Add($"startingPrice must be at least {PriceCalculator.MinimumListingPriceGem} Gem for Auction listings.");
            if (request.MinBidIncrement < 1)
                errors.Add("minBidIncrement must be at least 1 Gem.");
            if (request.DurationSeconds is < 15 or > 604_800)
                errors.Add("durationSeconds must be between 15 and 604800 seconds.");
        }
        else
        {
            errors.Add("listingType must be FixedPrice or Auction.");
        }

        if (errors.Count > 0)
            throw new MarketplaceApiException(400, MarketplaceErrorCodes.ValidationError, "Request validation failed.", errors.ToArray());

        await EnsureCanTradeAsync(sellerId, ct);

        var trimmedKey = idempotencyKey.Trim();
        var fingerprint = ComputeHash($"{request.ItemId:D}|{request.Quantity}|{request.ListingType}|{request.UnitPrice}|{request.StartingPrice}|{request.MinBidIncrement}|{request.DurationSeconds}");

        var existingIdemp = await _db.HttpIdempotencyRecords
            .AsNoTracking()
            .SingleOrDefaultAsync(x =>
                x.ActorId == sellerId &&
                x.Operation == CreateListingOperation &&
                x.ResourceScope == "listings" &&
                x.IdempotencyKey == trimmedKey, ct);

        if (existingIdemp is not null)
        {
            if (!string.Equals(existingIdemp.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                throw new MarketplaceApiException(409, MarketplaceErrorCodes.IdempotencyConflict, "Idempotency-Key was already used with a different payload.");

            if (existingIdemp.ResponseStatusCode is >= 400 and < 500)
                throw new MarketplaceApiException(existingIdemp.ResponseStatusCode, existingIdemp.ErrorCode ?? MarketplaceErrorCodes.ItemLocked, existingIdemp.ErrorDetail ?? "Listing creation previously failed.");

            if (existingIdemp.ResourceId.HasValue)
            {
                var existingListing = await _db.Listings.AsNoTracking().SingleOrDefaultAsync(x => x.ListingId == existingIdemp.ResourceId.Value, ct);
                if (existingListing is not null)
                    return new CreateListingOutcome(existingListing.Status == ListingStatus.PendingLock ? 202 : 200, ToDto(existingListing));
            }
        }

        var item = await _inventoryClient.GetItemAsync(request.ItemId, ct);
        if (item is null)
            throw new MarketplaceApiException(404, MarketplaceErrorCodes.ItemNotFound, "Inventory item was not found.");
        if (item.OwnerId == Guid.Parse("00000000-0000-0000-0000-000000000099")
            && !string.Equals(item.Status, "Available", StringComparison.OrdinalIgnoreCase))
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.ItemLocked, "Item is currently held in the Marketplace Escrow Vault.");
        if (item.OwnerId != sellerId)
            throw new MarketplaceApiException(403, MarketplaceErrorCodes.ItemNotOwned, "You do not own this inventory item.");
        if (!item.Tradable)
            throw new MarketplaceApiException(422, MarketplaceErrorCodes.ItemNotTradable, "This item is not tradable.");
        if (item.Quantity != request.Quantity)
            throw new MarketplaceApiException(422, MarketplaceErrorCodes.QuantityMismatch, $"Listing quantity must match item quantity ({item.Quantity}).");
        if (!string.Equals(item.Status, "Available", StringComparison.OrdinalIgnoreCase))
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.ItemLocked, "Item is not available for listing.");

        var feeBasisPoints = await _feeProvider.GetFeeBasisPointsAsync(ct);
        var now = DateTimeOffset.UtcNow;

        long unitPrice;
        TradeAmounts amounts;
        long startingPrice = 0;
        long minBidIncrement = 0;
        DateTimeOffset? endsAt = null;

        if (request.ListingType == ListingType.FixedPrice)
        {
            unitPrice = request.UnitPrice;
            amounts = PriceCalculator.ComputeTradeAmounts(request.UnitPrice, request.Quantity, feeBasisPoints);
        }
        else
        {
            startingPrice = request.StartingPrice;
            minBidIncrement = request.MinBidIncrement;
            endsAt = now.AddSeconds(request.DurationSeconds);
            unitPrice = Math.Max(1, startingPrice / request.Quantity);
            amounts = PriceCalculator.ComputeTradeAmountsFromGross(startingPrice, feeBasisPoints);
        }

        var listingId = Guid.NewGuid();
        var listing = new Listing
        {
            ListingId = listingId,
            SellerId = sellerId,
            GameId = item.GameId,
            GameCode = item.GameCode,
            GameName = item.GameName,
            ItemId = item.ItemId,
            TemplateId = item.TemplateId,
            ExternalItemCode = item.ExternalItemCode,
            ItemName = item.Name,
            ItemMetadataJson = string.IsNullOrWhiteSpace(item.ItemMetadataJson) ? "[]" : item.ItemMetadataJson,
            Quantity = request.Quantity,
            ListingType = request.ListingType,
            UnitPrice = unitPrice,
            GrossGem = amounts.GrossGem,
            FeeGem = amounts.FeeGem,
            SellerNetGem = amounts.SellerNetGem,
            FeeBasisPoints = feeBasisPoints,
            StartingPrice = startingPrice,
            MinBidIncrement = minBidIncrement,
            CurrentHighestBid = null,
            HighestBidderId = null,
            WinningBidId = null,
            BidCount = 0,
            EndsAt = endsAt,
            Status = ListingStatus.PendingLock,
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now
        };

        var idempRecord = new HttpIdempotencyRecord
        {
            RecordId = Guid.NewGuid(),
            ActorId = sellerId,
            Operation = CreateListingOperation,
            ResourceScope = "listings",
            IdempotencyKey = trimmedKey,
            RequestFingerprint = fingerprint,
            ResourceId = listingId,
            ResponseStatusCode = 202,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Listings.Add(listing);
        _db.HttpIdempotencyRecords.Add(idempRecord);
        await _db.SaveChangesAsync(ct);

        var lockResult = await _inventoryClient.LockItemAsync(
            new LockItemRequestDto(listingId, item.ItemId, sellerId, request.Quantity, item.TemplateId),
            ct
        );

        if (lockResult.Outcome == LockCallOutcomeType.Succeeded && lockResult.Data is not null)
        {
            var lockedAt = DateTimeOffset.UtcNow;
            listing.Status = ListingStatus.Active;
            listing.Version++;
            listing.UpdatedAt = lockedAt;

            if (lockResult.Data.Item is not null)
            {
                listing.GameId = lockResult.Data.Item.GameId;
                listing.GameCode = lockResult.Data.Item.GameCode;
                listing.GameName = lockResult.Data.Item.GameName;
                listing.ExternalItemCode = lockResult.Data.Item.ExternalItemCode;
                listing.ItemName = lockResult.Data.Item.Name;
                listing.ItemMetadataJson = string.IsNullOrWhiteSpace(lockResult.Data.Item.ItemMetadataJson) ? "[]" : lockResult.Data.Item.ItemMetadataJson;
            }

            idempRecord.ResponseStatusCode = 201;
            idempRecord.UpdatedAt = lockedAt;

            await _publishEndpoint.Publish(
                new ListingCreatedEvent(listingId, Guid.NewGuid(), lockedAt, listing.ToSnapshot()),
                ct
            );

            await _db.SaveChangesAsync(ct);
            return new CreateListingOutcome(201, ToDto(listing));
        }

        if (lockResult.Outcome == LockCallOutcomeType.BusinessRejected)
        {
            var failedAt = DateTimeOffset.UtcNow;
            listing.Status = ListingStatus.CreateFailed;
            listing.Version++;
            listing.UpdatedAt = failedAt;

            var statusCode = lockResult.StatusCode ?? 409;
            var errorCode = lockResult.ErrorCode ?? MarketplaceErrorCodes.ItemLocked;
            var errorDetail = lockResult.ErrorDetail ?? "Inventory rejected item lock.";

            idempRecord.ResponseStatusCode = statusCode;
            idempRecord.ErrorCode = errorCode;
            idempRecord.ErrorDetail = errorDetail;
            idempRecord.UpdatedAt = failedAt;

            await _db.SaveChangesAsync(ct);
            throw new MarketplaceApiException(statusCode, errorCode, errorDetail);
        }

        return new CreateListingOutcome(202, ToDto(listing));
    }

    public async Task<CancelListingResultDto> CancelListingAsync(Guid sellerId, Guid listingId, CancellationToken ct)
    {
        await EnsureNotBannedAsync(sellerId, ct);

        await using var lease = await _listingLock.TryAcquireAsync(listingId, TimeSpan.FromSeconds(_economyOptions.ListingLockTtlSeconds), ct);
        if (lease is null)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.ListingBusy, "Listing is currently being modified.");

        var listing = await _db.Listings.AsNoTracking().SingleOrDefaultAsync(x => x.ListingId == listingId, ct);
        if (listing is null)
            throw new MarketplaceApiException(404, MarketplaceErrorCodes.ListingNotFound, "Listing was not found.");
        if (listing.SellerId != sellerId)
            throw new MarketplaceApiException(403, MarketplaceErrorCodes.Forbidden, "Only the listing seller can cancel this listing.");

        if (listing.Status == ListingStatus.Cancelled)
        {
            return new CancelListingResultDto(
                listing.ListingId,
                nameof(ListingStatus.Cancelled),
                listing.InventoryUnlockedAt.HasValue ? "Unlocked" : "PendingUnlock"
            );
        }

        if (listing.Status != ListingStatus.Active)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.ListingNotActive, "Only active listings can be cancelled.");

        if (listing.ListingType == ListingType.Auction && listing.BidCount > 0)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.AuctionHasBids, "Auction listings cannot be cancelled after receiving bids.");

        var now = DateTimeOffset.UtcNow;
        var expectedVersion = listing.Version;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var updated = await _db.Listings
            .Where(x => x.ListingId == listingId && x.Status == ListingStatus.Active && x.Version == expectedVersion)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, ListingStatus.Cancelled)
                .SetProperty(x => x.Version, expectedVersion + 1)
                .SetProperty(x => x.UpdatedAt, now), ct);

        if (updated == 0)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.ListingNotActive, "Only active listings can be cancelled.");

        listing.Status = ListingStatus.Cancelled;
        listing.Version = expectedVersion + 1;
        listing.UpdatedAt = now;

        await _publishEndpoint.Publish(
            new ListingCancelledEvent(listingId, Guid.NewGuid(), now, listing.ToSnapshot()),
            ct
        );

        var invEndpoint = await _sendEndpointProvider.GetSendEndpoint(QueueNames.InventoryCommandsUri);
        await invEndpoint.Send(
            new UnlockItemCommand(listingId, Guid.NewGuid(), listing.ListingId, listing.ItemId, listing.SellerId),
            ct
        );

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new CancelListingResultDto(listing.ListingId, nameof(ListingStatus.Cancelled), "PendingUnlock");
    }

    public async Task<ListingDto> GetListingAsync(Guid requesterId, Guid listingId, CancellationToken ct)
    {
        await EnsureNotBannedAsync(requesterId, ct);

        var listing = await _db.Listings.AsNoTracking().SingleOrDefaultAsync(x => x.ListingId == listingId, ct);
        if (listing is null)
            throw new MarketplaceApiException(404, MarketplaceErrorCodes.ListingNotFound, "Listing was not found.");

        return ToDto(listing);
    }

    public async Task<ListingPageDto> GetMyListingsAsync(Guid sellerId, string? status, int page, int pageSize, CancellationToken ct)
    {
        var errors = new List<string>();
        ListingStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (Enum.TryParse<ListingStatus>(status.Trim(), ignoreCase: true, out var st))
                parsedStatus = st;
            else
                errors.Add($"Invalid listing status '{status}'.");
        }
        if (page < 1)
            errors.Add("page must be at least 1.");
        if (pageSize is < 1 or > 100)
            errors.Add("pageSize must be between 1 and 100.");

        if (errors.Count > 0)
            throw new MarketplaceApiException(400, MarketplaceErrorCodes.ValidationError, "Request validation failed.", errors.ToArray());

        await EnsureNotBannedAsync(sellerId, ct);

        var query = _db.Listings.AsNoTracking().Where(x => x.SellerId == sellerId);
        if (parsedStatus.HasValue)
            query = query.Where(x => x.Status == parsedStatus.Value);

        var totalCount = await query.LongCountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.ListingId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => ToDto(x))
            .ToListAsync(ct);

        return new ListingPageDto(items, page, pageSize, totalCount);
    }

    public async Task<PlaceBidOutcome> PlaceBidAsync(
        Guid bidderId,
        Guid listingId,
        string idempotencyKey,
        PlaceBidRequest request,
        CancellationToken ct)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            errors.Add("Idempotency-Key header is required.");
        if (request.Amount < 1)
            errors.Add("amount must be at least 1 Gem.");

        if (errors.Count > 0)
            throw new MarketplaceApiException(400, MarketplaceErrorCodes.ValidationError, "Request validation failed.", errors.ToArray());

        await EnsureCanTradeAsync(bidderId, ct);

        var trimmedKey = idempotencyKey.Trim();
        var scope = $"bids:{listingId:D}";
        var fingerprint = ComputeHash($"{listingId:D}|{request.Amount}");

        var existingIdemp = await _db.HttpIdempotencyRecords
            .AsNoTracking()
            .SingleOrDefaultAsync(x =>
                x.ActorId == bidderId &&
                x.Operation == PlaceBidOperation &&
                x.ResourceScope == scope &&
                x.IdempotencyKey == trimmedKey, ct);

        if (existingIdemp is not null)
        {
            if (!string.Equals(existingIdemp.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                throw new MarketplaceApiException(409, MarketplaceErrorCodes.IdempotencyConflict, "Idempotency-Key was already used with a different bid amount.");

            if (existingIdemp.ResourceId.HasValue)
            {
                var existingBid = await _db.Bids.AsNoTracking().SingleOrDefaultAsync(x => x.BidId == existingIdemp.ResourceId.Value, ct);
                var existingListing = await _db.Listings.AsNoTracking().SingleOrDefaultAsync(x => x.ListingId == listingId, ct);
                if (existingBid is not null && existingListing is not null)
                    return new PlaceBidOutcome(200, ToBidDto(existingBid), ToDto(existingListing));
            }
        }

        await using var lease = await _listingLock.TryAcquireAsync(listingId, TimeSpan.FromSeconds(_economyOptions.ListingLockTtlSeconds), ct);
        if (lease is null)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.ListingBusy, "Listing is currently processing another bid.");

        var listing = await _db.Listings.SingleOrDefaultAsync(x => x.ListingId == listingId, ct);
        if (listing is null)
            throw new MarketplaceApiException(404, MarketplaceErrorCodes.ListingNotFound, "Listing was not found.");
        if (listing.Status != ListingStatus.Active)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.ListingNotActive, "Listing is not active.");
        if (listing.ListingType != ListingType.Auction)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.InvalidListingType, "Bids can only be placed on Auction listings.");
        if (listing.SellerId == bidderId)
            throw new MarketplaceApiException(422, MarketplaceErrorCodes.SelfBid, "You cannot bid on your own listing.");

        var now = DateTimeOffset.UtcNow;
        if (listing.EndsAt.HasValue && now >= listing.EndsAt.Value)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.AuctionEnded, "This auction has already ended.");
        if (listing.HighestBidderId == bidderId)
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.AlreadyHighestBidder, "You are already the highest bidder.");

        var minRequired = listing.BidCount == 0
            ? listing.StartingPrice
            : checked((listing.CurrentHighestBid ?? listing.StartingPrice) + listing.MinBidIncrement);

        if (request.Amount < minRequired)
            throw new MarketplaceApiException(422, MarketplaceErrorCodes.BidTooLow, $"Bid amount must be at least {minRequired} Gem.");

        var bidId = Guid.NewGuid();
        var holdResult = await _walletClient.HoldBidFundsAsync(
            new HoldBidFundsRequestDto(listingId, bidId, bidderId, request.Amount),
            ct
        );

        if (holdResult.Outcome == WalletCallOutcomeType.BusinessRejected)
        {
            throw new MarketplaceApiException(
                holdResult.StatusCode ?? 422,
                holdResult.ErrorCode ?? MarketplaceErrorCodes.InsufficientBalance,
                holdResult.ErrorDetail ?? "Insufficient available Gem balance to place bid."
            );
        }

        if (holdResult.Outcome != WalletCallOutcomeType.Succeeded)
            throw new MarketplaceApiException(503, MarketplaceErrorCodes.DependencyUnavailable, "Wallet service is unavailable to hold bid funds.");

        var prevBidId = listing.WinningBidId;
        var prevBidderId = listing.HighestBidderId;
        var prevAmount = listing.CurrentHighestBid;

        var bid = new Bid
        {
            BidId = bidId,
            ListingId = listingId,
            BidderId = bidderId,
            Amount = request.Amount,
            Status = BidStatus.Active,
            CreatedAt = now,
            UpdatedAt = now
        };

        var amounts = PriceCalculator.ComputeTradeAmountsFromGross(request.Amount, listing.FeeBasisPoints);

        if (prevBidId.HasValue)
        {
            var prevBid = await _db.Bids.SingleOrDefaultAsync(x => x.BidId == prevBidId.Value, ct);
            if (prevBid is not null)
            {
                prevBid.Status = BidStatus.Outbid;
                prevBid.UpdatedAt = now;
            }
        }

        listing.CurrentHighestBid = request.Amount;
        listing.HighestBidderId = bidderId;
        listing.WinningBidId = bidId;
        listing.BidCount++;
        listing.GrossGem = amounts.GrossGem;
        listing.FeeGem = amounts.FeeGem;
        listing.SellerNetGem = amounts.SellerNetGem;
        listing.UnitPrice = Math.Max(1, request.Amount / listing.Quantity);
        listing.Version++;
        listing.UpdatedAt = now;

        _db.Bids.Add(bid);
        _db.HttpIdempotencyRecords.Add(new HttpIdempotencyRecord
        {
            RecordId = Guid.NewGuid(),
            ActorId = bidderId,
            Operation = PlaceBidOperation,
            ResourceScope = scope,
            IdempotencyKey = trimmedKey,
            RequestFingerprint = fingerprint,
            ResourceId = bidId,
            ResponseStatusCode = 201,
            CreatedAt = now,
            UpdatedAt = now
        });

        await _publishEndpoint.Publish(
            new ListingBidPlacedEvent(listingId, Guid.NewGuid(), now, listing.ToSnapshot()),
            ct
        );

        if (prevBidId.HasValue && prevBidderId.HasValue && prevAmount.HasValue)
        {
            var walletEndpoint = await _sendEndpointProvider.GetSendEndpoint(QueueNames.WalletCommandsUri);
            await walletEndpoint.Send(
                new ReleaseBidHoldCommand(listingId, Guid.NewGuid(), listingId, prevBidId.Value, prevBidderId.Value, prevAmount.Value),
                ct
            );
        }

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _logger.LogWarning(ex, "Concurrency conflict saving bid {BidId} on listing {ListingId}; compensating new bid hold.", bidId, listingId);
            _db.ChangeTracker.Clear();
            var walletEndpoint = await _sendEndpointProvider.GetSendEndpoint(QueueNames.WalletCommandsUri);
            await walletEndpoint.Send(
                new ReleaseBidHoldCommand(listingId, Guid.NewGuid(), listingId, bidId, bidderId, request.Amount),
                ct
            );
            await _db.SaveChangesAsync(ct);
            throw new MarketplaceApiException(409, MarketplaceErrorCodes.ListingBusy, "Listing was modified concurrently. Please retry your bid.");
        }

        return new PlaceBidOutcome(201, ToBidDto(bid), ToDto(listing));
    }

    public async Task<IReadOnlyList<BidDto>> GetBidsAsync(Guid requesterId, Guid listingId, CancellationToken ct)
    {
        await EnsureNotBannedAsync(requesterId, ct);

        var exists = await _db.Listings.AsNoTracking().AnyAsync(x => x.ListingId == listingId, ct);
        if (!exists)
            throw new MarketplaceApiException(404, MarketplaceErrorCodes.ListingNotFound, "Listing was not found.");

        return await _db.Bids
            .AsNoTracking()
            .Where(x => x.ListingId == listingId)
            .OrderByDescending(x => x.Amount)
            .ThenByDescending(x => x.CreatedAt)
            .Take(50)
            .Select(x => ToBidDto(x))
            .ToListAsync(ct);
    }

    private async Task EnsureNotBannedAsync(Guid userId, CancellationToken ct)
    {
        var access = await _authClient.GetAccessStatusAsync(userId, ct);
        if (string.Equals(access.Status, "Banned", StringComparison.OrdinalIgnoreCase))
            throw new MarketplaceApiException(403, MarketplaceErrorCodes.AccountBanned, "Account is banned.");
    }

    private async Task EnsureCanTradeAsync(Guid userId, CancellationToken ct)
    {
        var access = await _authClient.GetAccessStatusAsync(userId, ct);
        if (string.Equals(access.Status, "Banned", StringComparison.OrdinalIgnoreCase))
            throw new MarketplaceApiException(403, MarketplaceErrorCodes.AccountBanned, "Account is banned.");
        if (string.Equals(access.Status, "TradeRestricted", StringComparison.OrdinalIgnoreCase) || !access.CanTrade)
            throw new MarketplaceApiException(403, MarketplaceErrorCodes.TradeRestricted, "Account is restricted from trading.");
    }

    private static string ComputeHash(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes);
    }

    public static ListingDto ToDto(Listing x) => new(
        x.ListingId,
        x.SellerId,
        x.GameId,
        x.GameCode,
        x.GameName,
        x.ItemId,
        x.TemplateId,
        x.ExternalItemCode,
        x.ItemName,
        x.ItemMetadataJson,
        x.Quantity,
        x.ListingType,
        x.UnitPrice,
        x.GrossGem,
        x.StartingPrice,
        x.MinBidIncrement,
        x.CurrentHighestBid,
        x.HighestBidderId,
        x.BidCount,
        x.EndsAt,
        x.Status,
        x.Version,
        x.CreatedAt,
        x.UpdatedAt
    );

    public static BidDto ToBidDto(Bid b) => new(
        b.BidId,
        b.ListingId,
        b.BidderId,
        b.Amount,
        b.Status.ToString(),
        b.CreatedAt
    );
}
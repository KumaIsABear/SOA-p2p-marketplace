namespace Marketplace.API.Application.Common;

public static class MarketplaceErrorCodes
{
    public const string ValidationError = "VALIDATION_ERROR";
    public const string Unauthenticated = "UNAUTHENTICATED";
    public const string Forbidden = "FORBIDDEN";
    public const string AccountBanned = "ACCOUNT_BANNED";
    public const string TradeRestricted = "TRADE_RESTRICTED";
    public const string DependencyUnavailable = "DEPENDENCY_UNAVAILABLE";
    public const string InternalError = "INTERNAL_ERROR";

    public const string GameInactive = "GAME_INACTIVE";
    public const string ItemNotFound = "ITEM_NOT_FOUND";
    public const string ItemNotOwned = "ITEM_NOT_OWNED";
    public const string ItemNotTradable = "ITEM_NOT_TRADABLE";
    public const string ItemLocked = "ITEM_LOCKED";
    public const string QuantityMismatch = "QUANTITY_MISMATCH";
    public const string IdempotencyConflict = "IDEMPOTENCY_CONFLICT";

    public const string ListingNotFound = "LISTING_NOT_FOUND";
    public const string ListingBusy = "LISTING_BUSY";
    public const string ListingNotActive = "LISTING_NOT_ACTIVE";
    public const string InvalidListingType = "INVALID_LISTING_TYPE";
    public const string BidTooLow = "BID_TOO_LOW";
    public const string AuctionEnded = "AUCTION_ENDED";
    public const string AuctionHasBids = "AUCTION_HAS_BIDS";
    public const string AlreadyHighestBidder = "ALREADY_HIGHEST_BIDDER";
    public const string SelfBid = "SELF_BID";
    public const string InsufficientBalance = "INSUFFICIENT_BALANCE";

    public const string TradeNotFound = "TRADE_NOT_FOUND";
    public const string SelfPurchase = "SELF_PURCHASE";
    public const string TradeFailed = "TRADE_FAILED";
    public const string TradeNotConfirmable = "TRADE_NOT_CONFIRMABLE";
    public const string TradeNotDisputable = "TRADE_NOT_DISPUTABLE";
    public const string TradeNotDisputed = "TRADE_NOT_DISPUTED";
    public const string ReceiptNotAvailable = "RECEIPT_NOT_AVAILABLE";
}
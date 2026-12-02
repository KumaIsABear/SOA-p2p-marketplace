using Inventory.API.Domain.Enums;
using Marketplace.Contracts.V1;

namespace Inventory.API.Application.DTOs;

public sealed record GameDto(
    Guid GameId,
    string GameCode,
    string Name,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt
);

public sealed record CreateGameRequest(
    string GameCode,
    string Name,
    bool IsActive = true
);

public sealed record UpdateGameRequest(
    string? Name,
    bool? IsActive
);

public sealed record GameInventorySummaryDto(
    Guid GameId,
    string GameCode,
    string GameName,
    bool IsActive,
    int Capacity,
    int UsedSlots
);

public sealed record InventoryItemDto(
    Guid ItemId,
    Guid OwnerId,
    Guid GameId,
    string GameCode,
    string GameName,
    Guid TemplateId,
    string ExternalItemCode,
    string Name,
    string ItemMetadataJson,
    bool Tradable,
    int Quantity,
    InventoryItemStatus Status,
    Guid? ListingId,
    Guid? TradeId
);

public sealed record InventoryViewDto(
    Guid UserId,
    Guid? GameId,
    int Capacity,
    int UsedSlots,
    IReadOnlyList<InventoryItemDto> Items,
    IReadOnlyList<GameInventorySummaryDto> Games
);

public sealed record GrantItemRequest(
    Guid UserId,
    Guid TemplateId,
    int Quantity,
    string? ItemMetadataJson = null
);

public sealed record LockItemRequest(
    Guid ListingId,
    Guid ItemId,
    Guid SellerId,
    int Quantity,
    Guid TemplateId
);

public sealed record LockItemResultDto(
    Guid ListingId,
    InventoryItemDto Item,
    DateTimeOffset LockedAt
);

public sealed record UnlockItemRequest(
    Guid ItemId,
    Guid SellerId
);

public enum ItemLockLookupStatus
{
    Locked,
    Released,
    NotFound
}

public sealed record ItemLockStatusDto(
    Guid ListingId,
    Guid? ItemId,
    ItemLockLookupStatus Status
);

public sealed record ItemTransferTraceDto(
    Guid TransferId,
    Guid TradeId,
    Guid GameId,
    Guid ItemId,
    Guid SellerId,
    Guid BuyerId,
    int Quantity,
    ItemTransferStatus Status,
    DateTimeOffset DeliveredAt,
    string ReceiptSignature,
    TransferReceipt Receipt,
    DateTimeOffset UpdatedAt
);

public sealed record ReceiptVerificationDto(
    bool Valid,
    string? Reason,
    Guid TransferId,
    Guid TradeId,
    ItemTransferStatus? CurrentStatus
);
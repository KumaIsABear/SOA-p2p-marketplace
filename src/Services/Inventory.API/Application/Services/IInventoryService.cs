using Inventory.API.Application.DTOs;
using Marketplace.Contracts.V1;

namespace Inventory.API.Application.Services;

public interface IInventoryService
{
    Task<InventoryViewDto> GetPlayerInventoryAsync(
        Guid userId,
        Guid? gameId = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<GameDto>> GetGamesAsync(
        bool activeOnly = false,
        CancellationToken cancellationToken = default);

    Task<GameDto> CreateGameAsync(
        CreateGameRequest request,
        CancellationToken cancellationToken = default);

    Task<GameDto> UpdateGameAsync(
        Guid gameId,
        UpdateGameRequest request,
        CancellationToken cancellationToken = default);

    Task<InventoryItemDto> GrantItemAsync(
        string actorId,
        string idempotencyKey,
        GrantItemRequest request,
        CancellationToken cancellationToken = default);

    Task<InventoryItemDto> GetItemAsync(Guid itemId, CancellationToken cancellationToken = default);

    Task<LockItemResultDto> LockItemAsync(LockItemRequest request, CancellationToken cancellationToken = default);

    Task<ItemLockStatusDto> UnlockItemAsync(
        Guid listingId,
        UnlockItemRequest request,
        CancellationToken cancellationToken = default);

    Task<ItemLockStatusDto> GetLockStatusAsync(Guid listingId, CancellationToken cancellationToken = default);

    Task<ItemTransferTraceDto> GetTradeTransferTraceAsync(Guid tradeId, CancellationToken cancellationToken = default);

    Task<ReceiptVerificationDto> VerifyTransferReceiptAsync(
        TransferReceipt receipt,
        CancellationToken cancellationToken = default);
}
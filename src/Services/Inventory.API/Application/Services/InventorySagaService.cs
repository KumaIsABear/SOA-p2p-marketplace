using System.Data;
using Inventory.API.Application.Exceptions;
using Inventory.API.Domain;
using Inventory.API.Domain.Entities;
using Inventory.API.Domain.Enums;
using Inventory.API.Domain.Errors;
using Inventory.API.Infrastructure.Options;
using Inventory.API.Infrastructure.Persistence;
using Inventory.API.Infrastructure.Security;
using Marketplace.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Inventory.API.Application.Services;

public sealed class InventorySagaService : IInventorySagaService
{
    private readonly InventoryDbContext _dbContext;
    private readonly InventoryOptions _options;
    private readonly ITransferReceiptSigner _receiptSigner;

    public InventorySagaService(
        InventoryDbContext dbContext,
        IOptions<InventoryOptions> options,
        ITransferReceiptSigner receiptSigner)
    {
        _dbContext = dbContext;
        _options = options.Value;
        _receiptSigner = receiptSigner;
    }

    public Task<TransferItemSagaResult> HandleTransferItemAsync(
        TransferItemCommand command,
        CancellationToken cancellationToken = default)
    {
        ValidateTransferCommand(command);

        return ExecuteInLocalTransactionAsync(async ct =>
        {
            var fastReplay = await TryGetTransferReplayAsync(command, asNoTracking: true, ct);
            if (fastReplay is not null)
            {
                return fastReplay;
            }

            var firstUserId = command.SellerId.CompareTo(command.BuyerId) < 0
                ? command.SellerId
                : command.BuyerId;
            var secondUserId = firstUserId == command.SellerId
                ? command.BuyerId
                : command.SellerId;

            var firstInventory = firstUserId == command.BuyerId
                ? await EnsureAndLockInventoryRowAsync(firstUserId, command.GameId, ct)
                : await LockInventoryRowAsync(firstUserId, command.GameId, ct);

            var secondInventory = secondUserId == command.BuyerId
                ? await EnsureAndLockInventoryRowAsync(secondUserId, command.GameId, ct)
                : await LockInventoryRowAsync(secondUserId, command.GameId, ct);

            var sellerInventory = firstUserId == command.SellerId ? firstInventory : secondInventory;
            var buyerInventory = firstUserId == command.BuyerId ? firstInventory : secondInventory;

            if (buyerInventory is null)
            {
                throw new InventoryInvariantViolationException(
                    $"Buyer inventory ({command.BuyerId}, {command.GameId}) could not be initialized.");
            }

            var lockedReplay = await TryGetTransferReplayAsync(command, asNoTracking: false, ct);
            if (lockedReplay is not null)
            {
                return lockedReplay;
            }

            var now = DateTimeOffset.UtcNow;

            var item = await _dbContext.InventoryItems
                .FirstOrDefaultAsync(x => x.ItemId == command.ItemId, ct);

            var itemLock = await _dbContext.ItemLocks
                .FirstOrDefaultAsync(x => x.ListingId == command.ListingId, ct);

            var lockValid = sellerInventory is not null
                && item is not null
                && item.OwnerId == CustodyVaultConstants.EscrowVaultUserId
                && item.GameId == command.GameId
                && item.Status == InventoryItemStatus.Locked
                && item.ListingId == command.ListingId
                && item.TemplateId == command.TemplateId
                && item.Quantity == command.Quantity
                && itemLock is not null
                && itemLock.Status == ItemLockStatusType.Locked
                && itemLock.GameId == command.GameId
                && itemLock.ItemId == command.ItemId
                && itemLock.SellerId == command.SellerId;

            if (!lockValid)
            {
                return await PersistTransferRejectionAsync(
                    command,
                    InventoryErrorCodes.ItemLockMismatch,
                    now,
                    ct);
            }

            var buyerItemCount = await _dbContext.InventoryItems
                .CountAsync(x => x.OwnerId == command.BuyerId && x.GameId == command.GameId, ct);

            var buyerUsedSlots = buyerItemCount + buyerInventory.ReservedSlots;
            if (buyerUsedSlots >= buyerInventory.Capacity)
            {
                return await PersistTransferRejectionAsync(
                    command,
                    InventoryErrorCodes.InventoryFull,
                    now,
                    ct);
            }

            // Keep item.OwnerId in EscrowVaultUserId during AwaitingConfirmation; reserve Buyer delivery slot
            item!.Status = InventoryItemStatus.PendingConfirmation;
            item.TradeId = command.TradeId;
            item.Version++;

            buyerInventory.ReservedSlots += 1;
            buyerInventory.Version++;

            var transferId = Guid.NewGuid();
            var receipt = _receiptSigner.CreateSignedReceipt(
                transferId,
                command.TradeId,
                command.GameId,
                item.ItemId,
                command.SellerId,
                command.BuyerId,
                command.Quantity,
                now);

            var transfer = new ItemTransfer
            {
                TradeId = command.TradeId,
                TransferId = transferId,
                GameId = command.GameId,
                ItemId = item.ItemId,
                SellerId = command.SellerId,
                BuyerId = command.BuyerId,
                Quantity = command.Quantity,
                Status = ItemTransferStatus.PendingConfirmation,
                DeliveredAt = receipt.DeliveredAt,
                ReceiptSignature = receipt.Signature,
                UpdatedAt = now
            };

            _dbContext.ItemTransfers.Add(transfer);
            await _dbContext.SaveChangesAsync(ct);

            return TransferItemSagaResult.Succeeded(new ItemTransferredEvent(
                command.CorrelationId,
                command.OperationId,
                now,
                command.TradeId,
                command.ListingId,
                item.ItemId,
                command.BuyerId,
                item.Quantity,
                receipt));
        }, cancellationToken);
    }

    public Task<ItemTransferFinalizedEvent> HandleFinalizeItemTransferAsync(
        FinalizeItemTransferCommand command,
        CancellationToken cancellationToken = default)
    {
        ValidateFinalizeCommand(command);

        return ExecuteInLocalTransactionAsync(async ct =>
        {
            var transferPeek = await _dbContext.ItemTransfers
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.TradeId == command.TradeId, ct);

            if (transferPeek is null)
            {
                throw new InventoryInvariantViolationException(
                    $"ItemTransfer for trade {command.TradeId} was not found.");
            }

            // Canonical lock order prevents SQL deadlocks when releasing both reserved slots
            var firstUserId = transferPeek.SellerId.CompareTo(transferPeek.BuyerId) < 0
                ? transferPeek.SellerId
                : transferPeek.BuyerId;
            var secondUserId = firstUserId == transferPeek.SellerId
                ? transferPeek.BuyerId
                : transferPeek.SellerId;

            var firstInventory = await LockInventoryRowAsync(firstUserId, transferPeek.GameId, ct);
            var secondInventory = await LockInventoryRowAsync(secondUserId, transferPeek.GameId, ct);

            var sellerInventory = firstUserId == transferPeek.SellerId ? firstInventory : secondInventory;
            var buyerInventory = firstUserId == transferPeek.BuyerId ? firstInventory : secondInventory;

            var transfer = await _dbContext.ItemTransfers
                .FirstOrDefaultAsync(x => x.TradeId == command.TradeId, ct);

            if (transfer is null)
            {
                throw new InventoryInvariantViolationException(
                    $"ItemTransfer for trade {command.TradeId} was not found.");
            }

            if (transfer.GameId != command.GameId
                || transfer.ItemId != command.ItemId
                || transfer.BuyerId != command.BuyerId)
            {
                throw new InventoryInvariantViolationException(
                    $"Finalize command payload does not match ItemTransfer for trade {command.TradeId}.");
            }

            var now = DateTimeOffset.UtcNow;

            if (transfer.Status == ItemTransferStatus.Finalized)
            {
                return new ItemTransferFinalizedEvent(
                    command.CorrelationId,
                    command.OperationId,
                    now,
                    command.TradeId,
                    command.ListingId,
                    command.ItemId);
            }

            if (transfer.Status != ItemTransferStatus.PendingConfirmation)
            {
                throw new InventoryInvariantViolationException(
                    $"Cannot finalize trade {command.TradeId} from status {transfer.Status}.");
            }

            if (sellerInventory is null || buyerInventory is null)
            {
                throw new InventoryInvariantViolationException(
                    $"Seller or buyer inventory was not found for trade {command.TradeId}.");
            }

            var item = await _dbContext.InventoryItems
                .FirstOrDefaultAsync(x => x.ItemId == command.ItemId, ct);

            if (item is null
                || item.OwnerId != CustodyVaultConstants.EscrowVaultUserId
                || item.GameId != command.GameId
                || item.Status != InventoryItemStatus.PendingConfirmation
                || item.TradeId != command.TradeId
                || item.ListingId != command.ListingId)
            {
                throw new InventoryInvariantViolationException(
                    $"Item {command.ItemId} is not in PendingConfirmation state matching trade {command.TradeId}.");
            }

            var itemLock = await _dbContext.ItemLocks
                .FirstOrDefaultAsync(x => x.ListingId == command.ListingId, ct);

            if (itemLock is null || itemLock.ItemId != command.ItemId || itemLock.SellerId != transfer.SellerId)
            {
                throw new InventoryInvariantViolationException(
                    $"ItemLock for listing {command.ListingId} does not match trade {command.TradeId}.");
            }

            item.OwnerId = command.BuyerId;
            item.Status = InventoryItemStatus.Available;
            item.ListingId = null;
            item.TradeId = null;
            item.Version++;

            itemLock.Status = ItemLockStatusType.Released;
            itemLock.UpdatedAt = now;

            sellerInventory.ReservedSlots = Math.Max(0, sellerInventory.ReservedSlots - 1);
            sellerInventory.Version++;

            buyerInventory.ReservedSlots = Math.Max(0, buyerInventory.ReservedSlots - 1);
            buyerInventory.Version++;

            transfer.Status = ItemTransferStatus.Finalized;
            transfer.UpdatedAt = now;

            await _dbContext.SaveChangesAsync(ct);

            return new ItemTransferFinalizedEvent(
                command.CorrelationId,
                command.OperationId,
                now,
                command.TradeId,
                command.ListingId,
                command.ItemId);
        }, cancellationToken);
    }

    public Task<ItemTransferReversedEvent> HandleReverseItemTransferAsync(
        ReverseItemTransferCommand command,
        CancellationToken cancellationToken = default)
    {
        ValidateReverseCommand(command);

        return ExecuteInLocalTransactionAsync(async ct =>
        {
            var firstUserId = command.SellerId.CompareTo(command.BuyerId) < 0
                ? command.SellerId
                : command.BuyerId;
            var secondUserId = firstUserId == command.SellerId
                ? command.BuyerId
                : command.SellerId;

            var firstInventory = await LockInventoryRowAsync(firstUserId, command.GameId, ct);
            var secondInventory = await LockInventoryRowAsync(secondUserId, command.GameId, ct);

            var sellerInventory = firstUserId == command.SellerId ? firstInventory : secondInventory;
            var buyerInventory = firstUserId == command.BuyerId ? firstInventory : secondInventory;

            var transfer = await _dbContext.ItemTransfers
                .FirstOrDefaultAsync(x => x.TradeId == command.TradeId, ct);

            if (transfer is null)
            {
                throw new InventoryInvariantViolationException(
                    $"ItemTransfer for trade {command.TradeId} was not found.");
            }

            if (transfer.GameId != command.GameId
                || transfer.ItemId != command.ItemId
                || transfer.SellerId != command.SellerId
                || transfer.BuyerId != command.BuyerId)
            {
                throw new InventoryInvariantViolationException(
                    $"Reverse command payload does not match ItemTransfer for trade {command.TradeId}.");
            }

            if (transfer.Status == ItemTransferStatus.Finalized)
            {
                throw new InventoryInvariantViolationException(
                    $"Cannot reverse trade {command.TradeId} because it has already been finalized.");
            }

            var now = DateTimeOffset.UtcNow;

            if (transfer.Status == ItemTransferStatus.Reversed)
            {
                return new ItemTransferReversedEvent(
                    command.CorrelationId,
                    command.OperationId,
                    now,
                    command.TradeId,
                    command.ListingId,
                    command.ItemId);
            }

            if (sellerInventory is null || buyerInventory is null)
            {
                throw new InventoryInvariantViolationException(
                    $"Seller or buyer inventory was not found for trade {command.TradeId}.");
            }

            var item = await _dbContext.InventoryItems
                .FirstOrDefaultAsync(x => x.ItemId == command.ItemId, ct);

            if (item is null
                || item.OwnerId != CustodyVaultConstants.EscrowVaultUserId
                || item.GameId != command.GameId
                || item.Status != InventoryItemStatus.PendingConfirmation
                || item.TradeId != command.TradeId)
            {
                throw new InventoryInvariantViolationException(
                    $"Item {command.ItemId} is not in PendingConfirmation state matching trade {command.TradeId}.");
            }

            var itemLock = await _dbContext.ItemLocks
                .FirstOrDefaultAsync(x => x.ListingId == command.ListingId, ct);

            if (itemLock is null
                || itemLock.ItemId != command.ItemId
                || itemLock.SellerId != command.SellerId
                || itemLock.Status != ItemLockStatusType.Locked)
            {
                throw new InventoryInvariantViolationException(
                    $"ItemLock for listing {command.ListingId} must remain Locked to reverse trade {command.TradeId}.");
            }

            // Item stays in Escrow Vault as Locked; only Buyer reserved slot is released
            item.OwnerId = CustodyVaultConstants.EscrowVaultUserId;
            item.Status = InventoryItemStatus.Locked;
            item.ListingId = command.ListingId;
            item.TradeId = null;
            item.Version++;

            buyerInventory.ReservedSlots = Math.Max(0, buyerInventory.ReservedSlots - 1);
            buyerInventory.Version++;

            transfer.Status = ItemTransferStatus.Reversed;
            transfer.UpdatedAt = now;

            await _dbContext.SaveChangesAsync(ct);

            return new ItemTransferReversedEvent(
                command.CorrelationId,
                command.OperationId,
                now,
                command.TradeId,
                command.ListingId,
                command.ItemId);
        }, cancellationToken);
    }

    public Task<ItemUnlockedEvent> HandleUnlockItemAsync(
        UnlockItemCommand command,
        CancellationToken cancellationToken = default)
    {
        ValidateUnlockCommand(command);

        return ExecuteInLocalTransactionAsync(async ct =>
        {
            var gameId = await _dbContext.ItemLocks
                .AsNoTracking()
                .Where(x => x.ListingId == command.ListingId)
                .Select(x => (Guid?)x.GameId)
                .FirstOrDefaultAsync(ct)
                ?? await _dbContext.InventoryItems
                    .AsNoTracking()
                    .Where(x => x.ItemId == command.ItemId)
                    .Select(x => (Guid?)x.GameId)
                    .FirstOrDefaultAsync(ct);

            Domain.Entities.Inventory? sellerInventory = null;
            if (gameId.HasValue)
            {
                sellerInventory = await LockInventoryRowAsync(command.SellerId, gameId.Value, ct);
            }

            var now = DateTimeOffset.UtcNow;

            var existingLock = await _dbContext.ItemLocks
                .FirstOrDefaultAsync(x => x.ListingId == command.ListingId, ct);

            if (existingLock is not null)
            {
                if (existingLock.ItemId != command.ItemId || existingLock.SellerId != command.SellerId)
                {
                    throw new InventoryInvariantViolationException(
                        $"ItemLock for listing {command.ListingId} does not match unlock command.");
                }

                if (existingLock.Status == ItemLockStatusType.Released)
                {
                    return new ItemUnlockedEvent(
                        command.CorrelationId,
                        command.OperationId,
                        now,
                        command.ListingId,
                        command.ItemId,
                        command.SellerId);
                }

                var lockedItem = await _dbContext.InventoryItems
                    .FirstOrDefaultAsync(x => x.ItemId == existingLock.ItemId, ct);

                if (lockedItem is null)
                {
                    throw new InventoryInvariantViolationException(
                        $"Locked item {existingLock.ItemId} for listing {command.ListingId} was not found.");
                }

                if (lockedItem.Status == InventoryItemStatus.PendingConfirmation)
                {
                    throw new InventoryInvariantViolationException(
                        $"Item {lockedItem.ItemId} is in PendingConfirmation and cannot be unlocked.");
                }

                if (lockedItem.OwnerId != CustodyVaultConstants.EscrowVaultUserId && lockedItem.OwnerId != command.SellerId)
                {
                    throw new InventoryInvariantViolationException(
                        $"Item {lockedItem.ItemId} owner does not match seller {command.SellerId}.");
                }

                if (lockedItem.Status == InventoryItemStatus.Locked)
                {
                    if (lockedItem.ListingId != command.ListingId)
                    {
                        throw new InventoryInvariantViolationException(
                            $"Item {lockedItem.ItemId} is locked by a different listing.");
                    }

                    var wasInVault = lockedItem.OwnerId == CustodyVaultConstants.EscrowVaultUserId;
                    lockedItem.OwnerId = command.SellerId;
                    lockedItem.Status = InventoryItemStatus.Available;
                    lockedItem.ListingId = null;
                    lockedItem.TradeId = null;
                    lockedItem.Version++;

                    if (wasInVault && sellerInventory is not null)
                    {
                        sellerInventory.ReservedSlots = Math.Max(0, sellerInventory.ReservedSlots - 1);
                        sellerInventory.Version++;
                    }
                }

                existingLock.Status = ItemLockStatusType.Released;
                existingLock.UpdatedAt = now;

                await _dbContext.SaveChangesAsync(ct);

                return new ItemUnlockedEvent(
                    command.CorrelationId,
                    command.OperationId,
                    now,
                    command.ListingId,
                    command.ItemId,
                    command.SellerId);
            }

            // Tombstone branch: LockItem never ran, so ReservedSlots was not incremented
            var targetItem = await _dbContext.InventoryItems
                .FirstOrDefaultAsync(x => x.ItemId == command.ItemId, ct);

            if (targetItem is null)
            {
                throw new InventoryInvariantViolationException(
                    $"Cannot create unlock tombstone for listing {command.ListingId} because item {command.ItemId} does not exist.");
            }

            if (targetItem.Status == InventoryItemStatus.PendingConfirmation)
            {
                throw new InventoryInvariantViolationException(
                    $"Item {targetItem.ItemId} is in PendingConfirmation and cannot be unlocked.");
            }

            if (targetItem.OwnerId != command.SellerId)
            {
                throw new InventoryInvariantViolationException(
                    $"Item {targetItem.ItemId} is not owned by seller {command.SellerId}.");
            }

            if (targetItem.Status == InventoryItemStatus.Locked && targetItem.ListingId == command.ListingId)
            {
                targetItem.Status = InventoryItemStatus.Available;
                targetItem.ListingId = null;
                targetItem.TradeId = null;
                targetItem.Version++;
            }

            var tombstone = new ItemLock
            {
                ListingId = command.ListingId,
                GameId = targetItem.GameId,
                ItemId = targetItem.ItemId,
                SellerId = command.SellerId,
                TemplateId = targetItem.TemplateId,
                Quantity = targetItem.Quantity,
                Status = ItemLockStatusType.Released,
                LockedAt = now,
                UpdatedAt = now
            };

            _dbContext.ItemLocks.Add(tombstone);
            await _dbContext.SaveChangesAsync(ct);

            return new ItemUnlockedEvent(
                command.CorrelationId,
                command.OperationId,
                now,
                command.ListingId,
                command.ItemId,
                command.SellerId);
        }, cancellationToken);
    }

    private async Task<TransferItemSagaResult?> TryGetTransferReplayAsync(
        TransferItemCommand command,
        bool asNoTracking,
        CancellationToken cancellationToken)
    {
        var transferQuery = asNoTracking
            ? _dbContext.ItemTransfers.AsNoTracking()
            : _dbContext.ItemTransfers.AsQueryable();

        var existingTransfer = await transferQuery
            .FirstOrDefaultAsync(x => x.TradeId == command.TradeId, cancellationToken);

        if (existingTransfer is not null)
        {
            if (existingTransfer.Status == ItemTransferStatus.Reversed)
            {
                throw new InventoryInvariantViolationException(
                    $"Cannot replay transfer for trade {command.TradeId} because it has already been reversed.");
            }

            if (existingTransfer.GameId != command.GameId
                || existingTransfer.ItemId != command.ItemId
                || existingTransfer.SellerId != command.SellerId
                || existingTransfer.BuyerId != command.BuyerId
                || existingTransfer.Quantity != command.Quantity)
            {
                throw new InventoryInvariantViolationException(
                    $"Transfer replay payload mismatch for trade {command.TradeId}.");
            }

            var replayReceipt = new TransferReceipt(
                existingTransfer.TransferId,
                existingTransfer.TradeId,
                existingTransfer.GameId,
                existingTransfer.ItemId,
                existingTransfer.SellerId,
                existingTransfer.BuyerId,
                existingTransfer.Quantity,
                existingTransfer.DeliveredAt,
                existingTransfer.ReceiptSignature);

            return TransferItemSagaResult.Succeeded(new ItemTransferredEvent(
                command.CorrelationId,
                command.OperationId,
                DateTimeOffset.UtcNow,
                command.TradeId,
                command.ListingId,
                existingTransfer.ItemId,
                existingTransfer.BuyerId,
                existingTransfer.Quantity,
                replayReceipt));
        }

        var rejectionQuery = asNoTracking
            ? _dbContext.InventoryOperationRejections.AsNoTracking()
            : _dbContext.InventoryOperationRejections.AsQueryable();

        var existingRejection = await rejectionQuery
            .FirstOrDefaultAsync(x => x.OperationId == command.OperationId, cancellationToken);

        if (existingRejection is not null)
        {
            if (existingRejection.TradeId != command.TradeId
                || !string.Equals(existingRejection.CommandType, nameof(TransferItemCommand), StringComparison.Ordinal))
            {
                throw new InventoryInvariantViolationException(
                    $"OperationId {command.OperationId} was already rejected for a different trade or command.");
            }

            return TransferItemSagaResult.Failed(new ItemTransferFailedEvent(
                command.CorrelationId,
                command.OperationId,
                DateTimeOffset.UtcNow,
                command.TradeId,
                existingRejection.FailureCode));
        }

        return null;
    }

    private async Task<TransferItemSagaResult> PersistTransferRejectionAsync(
        TransferItemCommand command,
        string failureCode,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var rejection = new InventoryOperationRejection
        {
            OperationId = command.OperationId,
            TradeId = command.TradeId,
            CommandType = nameof(TransferItemCommand),
            FailureCode = failureCode,
            CreatedAt = now
        };

        _dbContext.InventoryOperationRejections.Add(rejection);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return TransferItemSagaResult.Failed(new ItemTransferFailedEvent(
            command.CorrelationId,
            command.OperationId,
            now,
            command.TradeId,
            failureCode));
    }

    private async Task<Domain.Entities.Inventory?> EnsureAndLockInventoryRowAsync(
        Guid userId,
        Guid gameId,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.IsSqlServer())
        {
            await _dbContext.Database.ExecuteSqlRawAsync(
                """
                IF NOT EXISTS (SELECT 1 FROM [Inventories] WITH (UPDLOCK, HOLDLOCK) WHERE [UserId] = {0} AND [GameId] = {1})
                BEGIN
                    INSERT INTO [Inventories] ([UserId], [GameId], [Capacity], [ReservedSlots], [Version])
                    VALUES ({0}, {1}, {2}, 0, 1);
                END
                """,
                [userId, gameId, _options.DefaultCapacity],
                cancellationToken);

            return await LockInventoryRowAsync(userId, gameId, cancellationToken);
        }

        var existing = await _dbContext.Inventories
            .SingleOrDefaultAsync(x => x.UserId == userId && x.GameId == gameId, cancellationToken);

        if (existing is not null)
        {
            return existing;
        }

        var created = new Domain.Entities.Inventory
        {
            UserId = userId,
            GameId = gameId,
            Capacity = _options.DefaultCapacity,
            ReservedSlots = 0,
            Version = 1
        };

        _dbContext.Inventories.Add(created);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return created;
    }

    private async Task<Domain.Entities.Inventory?> LockInventoryRowAsync(
        Guid userId,
        Guid gameId,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.IsSqlServer())
        {
            return await _dbContext.Inventories
                .FromSqlRaw(
                    "SELECT [UserId], [GameId], [Capacity], [ReservedSlots], [Version] FROM [Inventories] WITH (UPDLOCK, ROWLOCK) WHERE [UserId] = {0} AND [GameId] = {1}",
                    userId,
                    gameId)
                .SingleOrDefaultAsync(cancellationToken);
        }

        return await _dbContext.Inventories
            .SingleOrDefaultAsync(x => x.UserId == userId && x.GameId == gameId, cancellationToken);
    }

    private async Task<T> ExecuteInLocalTransactionAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.CurrentTransaction is not null || !_dbContext.Database.IsSqlServer())
        {
            return await action(cancellationToken);
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        var result = await action(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private static void ValidateTransferCommand(TransferItemCommand command)
    {
        if (command.OperationId == Guid.Empty
            || command.TradeId == Guid.Empty
            || command.GameId == Guid.Empty
            || command.ListingId == Guid.Empty
            || command.ItemId == Guid.Empty
            || command.TemplateId == Guid.Empty
            || command.SellerId == Guid.Empty
            || command.BuyerId == Guid.Empty
            || command.Quantity < 1)
        {
            throw new InventoryInvariantViolationException("TransferItemCommand contains invalid identifiers or quantity.");
        }

        if (command.SellerId == command.BuyerId)
        {
            throw new InventoryInvariantViolationException("SellerId and BuyerId cannot be the same player.");
        }
    }

    private static void ValidateFinalizeCommand(FinalizeItemTransferCommand command)
    {
        if (command.OperationId == Guid.Empty
            || command.TradeId == Guid.Empty
            || command.GameId == Guid.Empty
            || command.ListingId == Guid.Empty
            || command.ItemId == Guid.Empty
            || command.BuyerId == Guid.Empty)
        {
            throw new InventoryInvariantViolationException("FinalizeItemTransferCommand contains invalid identifiers.");
        }
    }

    private static void ValidateReverseCommand(ReverseItemTransferCommand command)
    {
        if (command.OperationId == Guid.Empty
            || command.TradeId == Guid.Empty
            || command.GameId == Guid.Empty
            || command.ListingId == Guid.Empty
            || command.ItemId == Guid.Empty
            || command.SellerId == Guid.Empty
            || command.BuyerId == Guid.Empty)
        {
            throw new InventoryInvariantViolationException("ReverseItemTransferCommand contains invalid identifiers.");
        }

        if (command.SellerId == command.BuyerId)
        {
            throw new InventoryInvariantViolationException("SellerId and BuyerId cannot be the same player.");
        }
    }

    private static void ValidateUnlockCommand(UnlockItemCommand command)
    {
        if (command.OperationId == Guid.Empty
            || command.ListingId == Guid.Empty
            || command.ItemId == Guid.Empty
            || command.SellerId == Guid.Empty)
        {
            throw new InventoryInvariantViolationException("UnlockItemCommand contains invalid identifiers.");
        }
    }
}
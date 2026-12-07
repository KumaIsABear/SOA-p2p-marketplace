using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Inventory.API.Application.DTOs;
using Inventory.API.Application.Exceptions;
using Inventory.API.Domain;
using Inventory.API.Domain.Entities;
using Inventory.API.Domain.Enums;
using Inventory.API.Domain.Errors;
using Inventory.API.Infrastructure.Options;
using Inventory.API.Infrastructure.Persistence;
using Inventory.API.Infrastructure.Security;
using Marketplace.Contracts.V1;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Inventory.API.Application.Services;

public sealed class InventoryService : IInventoryService
{
    private const string GrantOperationName = "INV-I01:GrantItem";
    private const string GrantResourceScope = "inventory:items";
    private const int MaxConcurrencyRetries = 3;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly InventoryDbContext _dbContext;
    private readonly InventoryOptions _options;
    private readonly ITransferReceiptSigner _receiptSigner;

    public InventoryService(
        InventoryDbContext dbContext,
        IOptions<InventoryOptions> options,
        ITransferReceiptSigner receiptSigner)
    {
        _dbContext = dbContext;
        _options = options.Value;
        _receiptSigner = receiptSigner;
    }

    public async Task<InventoryViewDto> GetPlayerInventoryAsync(
        Guid userId,
        Guid? gameId = null,
        CancellationToken cancellationToken = default)
    {
        if (gameId.HasValue)
        {
            if (gameId.Value == Guid.Empty)
            {
                throw new InventoryApiException(
                    StatusCodes.Status400BadRequest,
                    InventoryErrorCodes.ValidationError,
                    "gameId must be a valid non-empty UUID.",
                    errors: ["gameId must be a valid non-empty UUID."]);
            }

            var game = await _dbContext.Games
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.GameId == gameId.Value, cancellationToken);

            if (game is null)
            {
                throw new InventoryApiException(
                    StatusCodes.Status404NotFound,
                    InventoryErrorCodes.GameNotFound,
                    "Game was not found.");
            }

            var inventory = await EnsureInventoryExistsAsync(userId, game.GameId, cancellationToken);

            var ownedItems = await _dbContext.InventoryItems
                .AsNoTracking()
                .Include(x => x.Template)
                .ThenInclude(x => x.Game)
                .Where(x => x.OwnerId == userId && x.GameId == game.GameId)
                .ToListAsync(cancellationToken);

            var vaultItems = await GetPlayerVaultItemsAsync(userId, game.GameId, cancellationToken);

            var visibleItems = ownedItems
                .Concat(vaultItems)
                .OrderBy(x => x.ItemId)
                .Select(MapToItemDto)
                .ToList();

            var usedSlots = ownedItems.Count + inventory.ReservedSlots;
            var summary = new GameInventorySummaryDto(
                game.GameId,
                game.GameCode,
                game.Name,
                game.IsActive,
                inventory.Capacity,
                usedSlots);

            return new InventoryViewDto(
                inventory.UserId,
                game.GameId,
                inventory.Capacity,
                usedSlots,
                visibleItems,
                [summary]);
        }

        var games = await _dbContext.Games
            .AsNoTracking()
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var inventories = await _dbContext.Inventories
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .ToListAsync(cancellationToken);

        var allOwnedItems = await _dbContext.InventoryItems
            .AsNoTracking()
            .Include(x => x.Template)
            .ThenInclude(x => x.Game)
            .Where(x => x.OwnerId == userId)
            .ToListAsync(cancellationToken);

        var allVaultItems = await GetPlayerVaultItemsAsync(userId, null, cancellationToken);

        var inventoryByGame = inventories.ToDictionary(x => x.GameId);
        var ownedCountByGame = allOwnedItems
            .GroupBy(x => x.GameId)
            .ToDictionary(g => g.Key, g => g.Count());

        var gameSummaries = games
            .Select(g =>
            {
                inventoryByGame.TryGetValue(g.GameId, out var inv);
                ownedCountByGame.TryGetValue(g.GameId, out var count);
                var cap = inv?.Capacity ?? _options.DefaultCapacity;
                var reserved = inv?.ReservedSlots ?? 0;
                return new GameInventorySummaryDto(g.GameId, g.GameCode, g.Name, g.IsActive, cap, count + reserved);
            })
            .ToList();

        var allItemDtos = allOwnedItems
            .Concat(allVaultItems)
            .OrderBy(x => x.GameId)
            .ThenBy(x => x.ItemId)
            .Select(MapToItemDto)
            .ToList();

        var totalCapacity = gameSummaries.Count > 0
            ? gameSummaries.Sum(x => x.Capacity)
            : _options.DefaultCapacity;
        var totalUsedSlots = gameSummaries.Sum(x => x.UsedSlots);

        return new InventoryViewDto(
            userId,
            null,
            totalCapacity,
            totalUsedSlots,
            allItemDtos,
            gameSummaries);
    }

    public async Task<IReadOnlyList<GameDto>> GetGamesAsync(
        bool activeOnly = false,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.Games.AsNoTracking();
        if (activeOnly)
        {
            query = query.Where(x => x.IsActive);
        }

        var games = await query
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        return games.Select(MapToGameDto).ToList();
    }

    public async Task<GameDto> CreateGameAsync(
        CreateGameRequest request,
        CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();
        var normalizedCode = (request.GameCode ?? string.Empty).Trim().ToUpperInvariant();
        var trimmedName = (request.Name ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(normalizedCode) || normalizedCode.Length > 64)
        {
            errors.Add("gameCode is required and must be at most 64 characters.");
        }

        if (string.IsNullOrWhiteSpace(trimmedName) || trimmedName.Length > 200)
        {
            errors.Add("name is required and must be at most 200 characters.");
        }

        if (errors.Count > 0)
        {
            throw new InventoryApiException(
                StatusCodes.Status400BadRequest,
                InventoryErrorCodes.ValidationError,
                "One or more validation errors occurred.",
                errors: errors);
        }

        var exists = await _dbContext.Games
            .AsNoTracking()
            .AnyAsync(x => x.GameCode == normalizedCode, cancellationToken);

        if (exists)
        {
            throw new InventoryApiException(
                StatusCodes.Status409Conflict,
                InventoryErrorCodes.GameCodeExists,
                $"Game code '{normalizedCode}' already exists.");
        }

        var now = DateTimeOffset.UtcNow;
        var game = new Game
        {
            GameId = Guid.NewGuid(),
            GameCode = normalizedCode,
            Name = trimmedName,
            IsActive = request.IsActive,
            CreatedAt = now,
            UpdatedAt = now
        };

        _dbContext.Games.Add(game);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new InventoryApiException(
                StatusCodes.Status409Conflict,
                InventoryErrorCodes.GameCodeExists,
                $"Game code '{normalizedCode}' already exists.");
        }

        return MapToGameDto(game);
    }

    public async Task<GameDto> UpdateGameAsync(
        Guid gameId,
        UpdateGameRequest request,
        CancellationToken cancellationToken = default)
    {
        if (gameId == Guid.Empty)
        {
            throw new InventoryApiException(
                StatusCodes.Status404NotFound,
                InventoryErrorCodes.GameNotFound,
                "Game was not found.");
        }

        if (request.Name is null && request.IsActive is null)
        {
            throw new InventoryApiException(
                StatusCodes.Status400BadRequest,
                InventoryErrorCodes.ValidationError,
                "At least one of name or isActive must be provided.",
                errors: ["At least one of name or isActive must be provided."]);
        }

        var game = await _dbContext.Games
            .FirstOrDefaultAsync(x => x.GameId == gameId, cancellationToken);

        if (game is null)
        {
            throw new InventoryApiException(
                StatusCodes.Status404NotFound,
                InventoryErrorCodes.GameNotFound,
                "Game was not found.");
        }

        if (request.Name is not null)
        {
            var trimmedName = request.Name.Trim();
            if (string.IsNullOrWhiteSpace(trimmedName) || trimmedName.Length > 200)
            {
                throw new InventoryApiException(
                    StatusCodes.Status400BadRequest,
                    InventoryErrorCodes.ValidationError,
                    "name must be between 1 and 200 characters.",
                    errors: ["name must be between 1 and 200 characters."]);
            }

            game.Name = trimmedName;
        }

        if (request.IsActive.HasValue)
        {
            game.IsActive = request.IsActive.Value;
        }

        game.UpdatedAt = DateTimeOffset.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        return MapToGameDto(game);
    }

    public async Task<InventoryItemDto> GrantItemAsync(
        string actorId,
        string idempotencyKey,
        GrantItemRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalizedMetadata = NormalizeAndValidateMetadataJson(request.ItemMetadataJson);
        ValidateGrantRequest(idempotencyKey, request);

        var fingerprint = ComputeGrantFingerprint(request, normalizedMetadata);

        for (var attempt = 1; attempt <= MaxConcurrencyRetries; attempt++)
        {
            _dbContext.ChangeTracker.Clear();

            await using var transaction = await _dbContext.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);

            try
            {
                var existingRecord = await _dbContext.HttpIdempotencyRecords
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.ActorId == actorId
                            && x.Operation == GrantOperationName
                            && x.ResourceScope == GrantResourceScope
                            && x.IdempotencyKey == idempotencyKey,
                        cancellationToken);

                if (existingRecord is not null)
                {
                    if (!string.Equals(existingRecord.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                    {
                        throw new InventoryApiException(
                            StatusCodes.Status409Conflict,
                            InventoryErrorCodes.IdempotencyConflict,
                            "Idempotency-Key was already used with a different request payload.");
                    }

                    await transaction.CommitAsync(cancellationToken);
                    var replayDto = JsonSerializer.Deserialize<InventoryItemDto>(existingRecord.ResponseBody, JsonOptions);
                    if (replayDto is null)
                    {
                        throw new InventoryApiException(
                            StatusCodes.Status500InternalServerError,
                            InventoryErrorCodes.InternalError,
                            "Stored idempotency response could not be read.");
                    }

                    return replayDto;
                }

                var template = await _dbContext.ItemTemplates
                    .AsNoTracking()
                    .Include(x => x.Game)
                    .FirstOrDefaultAsync(x => x.TemplateId == request.TemplateId, cancellationToken);

                if (template is null)
                {
                    throw new InventoryApiException(
                        StatusCodes.Status404NotFound,
                        InventoryErrorCodes.TemplateNotFound,
                        "Item template was not found.");
                }

                var inventory = await _dbContext.Inventories
                    .FirstOrDefaultAsync(
                        x => x.UserId == request.UserId && x.GameId == template.GameId,
                        cancellationToken);

                if (inventory is null)
                {
                    inventory = new Domain.Entities.Inventory
                    {
                        UserId = request.UserId,
                        GameId = template.GameId,
                        Capacity = _options.DefaultCapacity,
                        ReservedSlots = 0,
                        Version = 1
                    };
                    _dbContext.Inventories.Add(inventory);
                }

                var existingItemCount = await _dbContext.InventoryItems
                    .CountAsync(
                        x => x.OwnerId == request.UserId && x.GameId == template.GameId,
                        cancellationToken);

                var usedSlots = existingItemCount + inventory.ReservedSlots;
                if (usedSlots + 1 > inventory.Capacity)
                {
                    throw new InventoryApiException(
                        StatusCodes.Status409Conflict,
                        InventoryErrorCodes.InventoryFull,
                        "Target player inventory has no available slots in this game.");
                }

                var item = new InventoryItem
                {
                    ItemId = Guid.NewGuid(),
                    OwnerId = request.UserId,
                    GameId = template.GameId,
                    TemplateId = template.TemplateId,
                    ItemMetadataJson = normalizedMetadata,
                    Quantity = request.Quantity,
                    Status = InventoryItemStatus.Available,
                    ListingId = null,
                    TradeId = null,
                    Version = 1
                };

                inventory.Version++;
                _dbContext.InventoryItems.Add(item);

                var dto = new InventoryItemDto(
                    item.ItemId,
                    item.OwnerId,
                    template.GameId,
                    template.Game.GameCode,
                    template.Game.Name,
                    template.TemplateId,
                    template.ExternalItemCode,
                    template.Name,
                    item.ItemMetadataJson,
                    template.Tradable,
                    item.Quantity,
                    item.Status,
                    item.ListingId,
                    item.TradeId);

                var idempotencyRecord = new HttpIdempotencyRecord
                {
                    Id = Guid.NewGuid(),
                    ActorId = actorId,
                    Operation = GrantOperationName,
                    ResourceScope = GrantResourceScope,
                    IdempotencyKey = idempotencyKey,
                    RequestFingerprint = fingerprint,
                    StatusCode = StatusCodes.Status201Created,
                    ResponseBody = JsonSerializer.Serialize(dto, JsonOptions),
                    ResourceId = item.ItemId,
                    CreatedAt = DateTimeOffset.UtcNow
                };

                _dbContext.HttpIdempotencyRecords.Add(idempotencyRecord);

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return dto;
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxConcurrencyRetries)
            {
                await transaction.RollbackAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex) && attempt < MaxConcurrencyRetries)
            {
                await transaction.RollbackAsync(cancellationToken);
            }
        }

        throw new InventoryApiException(
            StatusCodes.Status503ServiceUnavailable,
            InventoryErrorCodes.DependencyUnavailable,
            "Could not complete item grant due to concurrent updates.");
    }

    public async Task<InventoryItemDto> GetItemAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        if (itemId == Guid.Empty)
        {
            throw new InventoryApiException(
                StatusCodes.Status404NotFound,
                InventoryErrorCodes.ItemNotFound,
                "Inventory item was not found.");
        }

        var item = await _dbContext.InventoryItems
            .AsNoTracking()
            .Include(x => x.Template)
            .ThenInclude(x => x.Game)
            .FirstOrDefaultAsync(x => x.ItemId == itemId, cancellationToken);

        if (item is null)
        {
            throw new InventoryApiException(
                StatusCodes.Status404NotFound,
                InventoryErrorCodes.ItemNotFound,
                "Inventory item was not found.");
        }

        return MapToItemDto(item);
    }

    public async Task<LockItemResultDto> LockItemAsync(LockItemRequest request, CancellationToken cancellationToken = default)
    {
        ValidateLockRequest(request);

        for (var attempt = 1; attempt <= MaxConcurrencyRetries; attempt++)
        {
            _dbContext.ChangeTracker.Clear();

            await using var transaction = await _dbContext.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);

            try
            {
                var existingLock = await _dbContext.ItemLocks
                    .FirstOrDefaultAsync(x => x.ListingId == request.ListingId, cancellationToken);

                if (existingLock is not null)
                {
                    if (existingLock.Status == ItemLockStatusType.Released)
                    {
                        throw new InventoryApiException(
                            StatusCodes.Status409Conflict,
                            InventoryErrorCodes.IdempotencyConflict,
                            "Lock for this listing has already been released and cannot be recreated.");
                    }

                    var isExactReplay = existingLock.ItemId == request.ItemId
                        && existingLock.SellerId == request.SellerId
                        && existingLock.TemplateId == request.TemplateId
                        && existingLock.Quantity == request.Quantity;

                    if (!isExactReplay)
                    {
                        throw new InventoryApiException(
                            StatusCodes.Status409Conflict,
                            InventoryErrorCodes.IdempotencyConflict,
                            "Listing lock already exists with different parameters.");
                    }

                    var lockedItem = await _dbContext.InventoryItems
                        .AsNoTracking()
                        .Include(x => x.Template)
                        .ThenInclude(x => x.Game)
                        .FirstOrDefaultAsync(x => x.ItemId == existingLock.ItemId, cancellationToken);

                    if (lockedItem is null)
                    {
                        throw new InventoryApiException(
                            StatusCodes.Status404NotFound,
                            InventoryErrorCodes.ItemNotFound,
                            "Inventory item was not found.");
                    }

                    await transaction.CommitAsync(cancellationToken);
                    return new LockItemResultDto(existingLock.ListingId, MapToItemDto(lockedItem), existingLock.LockedAt);
                }

                var item = await _dbContext.InventoryItems
                    .Include(x => x.Template)
                    .ThenInclude(x => x.Game)
                    .FirstOrDefaultAsync(x => x.ItemId == request.ItemId, cancellationToken);

                if (item is null)
                {
                    throw new InventoryApiException(
                        StatusCodes.Status404NotFound,
                        InventoryErrorCodes.ItemNotFound,
                        "Inventory item was not found.");
                }

                if (item.OwnerId == CustodyVaultConstants.EscrowVaultUserId)
                {
                    var lockedBySameSeller = await _dbContext.ItemLocks
                        .AsNoTracking()
                        .AnyAsync(
                            x => x.ItemId == item.ItemId
                                && x.SellerId == request.SellerId
                                && x.Status == ItemLockStatusType.Locked,
                            cancellationToken);

                    if (lockedBySameSeller)
                    {
                        throw new InventoryApiException(
                            StatusCodes.Status409Conflict,
                            InventoryErrorCodes.ItemLocked,
                            "This item is already held in the Marketplace Escrow Vault.");
                    }

                    throw new InventoryApiException(
                        StatusCodes.Status409Conflict,
                        InventoryErrorCodes.ItemNotOwned,
                        "The specified seller does not own this item.");
                }

                if (item.OwnerId != request.SellerId)
                {
                    throw new InventoryApiException(
                        StatusCodes.Status409Conflict,
                        InventoryErrorCodes.ItemNotOwned,
                        "The specified seller does not own this item.");
                }

                if (item.TemplateId != request.TemplateId)
                {
                    throw new InventoryApiException(
                        StatusCodes.Status400BadRequest,
                        InventoryErrorCodes.ValidationError,
                        "TemplateId does not match the inventory item.",
                        errors: ["templateId does not match the target inventory item."]);
                }

                if (!item.Template.Game.IsActive)
                {
                    throw new InventoryApiException(
                        StatusCodes.Status409Conflict,
                        InventoryErrorCodes.GameInactive,
                        "Trading is currently disabled for this game.");
                }

                if (!item.Template.Tradable)
                {
                    throw new InventoryApiException(
                        StatusCodes.Status409Conflict,
                        InventoryErrorCodes.ItemNotTradable,
                        "This item is not tradable.");
                }

                if (item.Status != InventoryItemStatus.Available)
                {
                    throw new InventoryApiException(
                        StatusCodes.Status409Conflict,
                        InventoryErrorCodes.ItemLocked,
                        "This item is already locked or pending confirmation.");
                }

                if (item.Quantity != request.Quantity)
                {
                    throw new InventoryApiException(
                        StatusCodes.Status409Conflict,
                        InventoryErrorCodes.QuantityMismatch,
                        "Requested lock quantity must match the whole item stack quantity.");
                }

                // Ensure neutral Escrow Vault bag exists for this game without hot-path locking
                await EnsureVaultInventoryExistsAsync(item.GameId, cancellationToken);

                var sellerInventory = await LockInventoryRowAsync(request.SellerId, item.GameId, cancellationToken);
                if (sellerInventory is null)
                {
                    throw new InventoryApiException(
                        StatusCodes.Status409Conflict,
                        InventoryErrorCodes.ItemNotOwned,
                        "Seller inventory was not found for this game.");
                }

                var now = DateTimeOffset.UtcNow;

                item.OwnerId = CustodyVaultConstants.EscrowVaultUserId;
                item.Status = InventoryItemStatus.Locked;
                item.ListingId = request.ListingId;
                item.Version++;

                sellerInventory.ReservedSlots += 1;
                sellerInventory.Version++;

                var itemLock = new ItemLock
                {
                    ListingId = request.ListingId,
                    GameId = item.GameId,
                    ItemId = item.ItemId,
                    SellerId = request.SellerId,
                    TemplateId = item.TemplateId,
                    Quantity = item.Quantity,
                    Status = ItemLockStatusType.Locked,
                    LockedAt = now,
                    UpdatedAt = now
                };

                _dbContext.ItemLocks.Add(itemLock);

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return new LockItemResultDto(itemLock.ListingId, MapToItemDto(item), now);
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxConcurrencyRetries)
            {
                await transaction.RollbackAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex) && attempt < MaxConcurrencyRetries)
            {
                await transaction.RollbackAsync(cancellationToken);
            }
        }

        throw new InventoryApiException(
            StatusCodes.Status409Conflict,
            InventoryErrorCodes.ItemLocked,
            "Item state changed concurrently while attempting to acquire lock.");
    }

    public async Task<ItemLockStatusDto> UnlockItemAsync(
        Guid listingId,
        UnlockItemRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateUnlockRequest(listingId, request);

        for (var attempt = 1; attempt <= MaxConcurrencyRetries; attempt++)
        {
            _dbContext.ChangeTracker.Clear();

            await using var transaction = await _dbContext.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);

            try
            {
                var now = DateTimeOffset.UtcNow;
                var existingLock = await _dbContext.ItemLocks
                    .FirstOrDefaultAsync(x => x.ListingId == listingId, cancellationToken);

                if (existingLock is not null)
                {
                    if (existingLock.ItemId != request.ItemId || existingLock.SellerId != request.SellerId)
                    {
                        throw new InventoryApiException(
                            StatusCodes.Status409Conflict,
                            InventoryErrorCodes.ItemLockMismatch,
                            "Lock ownership or item does not match the unlock request.");
                    }

                    if (existingLock.Status == ItemLockStatusType.Released)
                    {
                        await transaction.CommitAsync(cancellationToken);
                        return new ItemLockStatusDto(listingId, existingLock.ItemId, ItemLockLookupStatus.Released);
                    }

                    var sellerInventory = await LockInventoryRowAsync(request.SellerId, existingLock.GameId, cancellationToken);

                    var item = await _dbContext.InventoryItems
                        .FirstOrDefaultAsync(x => x.ItemId == existingLock.ItemId, cancellationToken);

                    if (item is null)
                    {
                        throw new InventoryApiException(
                            StatusCodes.Status409Conflict,
                            InventoryErrorCodes.ItemLockMismatch,
                            "Locked inventory item was not found.");
                    }

                    if (item.Status == InventoryItemStatus.PendingConfirmation)
                    {
                        throw new InventoryApiException(
                            StatusCodes.Status409Conflict,
                            InventoryErrorCodes.TransferPending,
                            "Item transfer is pending confirmation and cannot be unlocked.");
                    }

                    if (item.OwnerId != CustodyVaultConstants.EscrowVaultUserId && item.OwnerId != request.SellerId)
                    {
                        throw new InventoryApiException(
                            StatusCodes.Status409Conflict,
                            InventoryErrorCodes.ItemLockMismatch,
                            "Item owner does not match the unlock request.");
                    }

                    if (item.Status == InventoryItemStatus.Locked)
                    {
                        if (item.ListingId != listingId)
                        {
                            throw new InventoryApiException(
                                StatusCodes.Status409Conflict,
                                InventoryErrorCodes.ItemLockMismatch,
                                "Item is currently locked by a different listing.");
                        }

                        var wasInVault = item.OwnerId == CustodyVaultConstants.EscrowVaultUserId;
                        item.OwnerId = request.SellerId;
                        item.Status = InventoryItemStatus.Available;
                        item.ListingId = null;
                        item.Version++;

                        if (wasInVault && sellerInventory is not null)
                        {
                            sellerInventory.ReservedSlots = Math.Max(0, sellerInventory.ReservedSlots - 1);
                            sellerInventory.Version++;
                        }
                    }

                    existingLock.Status = ItemLockStatusType.Released;
                    existingLock.UpdatedAt = now;

                    await _dbContext.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);

                    return new ItemLockStatusDto(listingId, existingLock.ItemId, ItemLockLookupStatus.Released);
                }

                // Tombstone branch: LockItem never executed, so item stayed with Seller and ReservedSlots was not incremented
                var targetItem = await _dbContext.InventoryItems
                    .FirstOrDefaultAsync(x => x.ItemId == request.ItemId, cancellationToken);

                if (targetItem is null || targetItem.OwnerId != request.SellerId)
                {
                    throw new InventoryApiException(
                        StatusCodes.Status409Conflict,
                        InventoryErrorCodes.ItemLockMismatch,
                        "Target item was not found or is not owned by the specified seller.");
                }

                if (targetItem.Status == InventoryItemStatus.PendingConfirmation && targetItem.ListingId == listingId)
                {
                    throw new InventoryApiException(
                        StatusCodes.Status409Conflict,
                        InventoryErrorCodes.TransferPending,
                        "Item transfer is pending confirmation and cannot be unlocked.");
                }

                var tombstone = new ItemLock
                {
                    ListingId = listingId,
                    GameId = targetItem.GameId,
                    ItemId = targetItem.ItemId,
                    SellerId = request.SellerId,
                    TemplateId = targetItem.TemplateId,
                    Quantity = targetItem.Quantity,
                    Status = ItemLockStatusType.Released,
                    LockedAt = now,
                    UpdatedAt = now
                };

                _dbContext.ItemLocks.Add(tombstone);

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return new ItemLockStatusDto(listingId, targetItem.ItemId, ItemLockLookupStatus.Released);
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxConcurrencyRetries)
            {
                await transaction.RollbackAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex) && attempt < MaxConcurrencyRetries)
            {
                await transaction.RollbackAsync(cancellationToken);
            }
        }

        throw new InventoryApiException(
            StatusCodes.Status503ServiceUnavailable,
            InventoryErrorCodes.DependencyUnavailable,
            "Could not complete item unlock due to concurrent updates.");
    }

    public async Task<ItemLockStatusDto> GetLockStatusAsync(Guid listingId, CancellationToken cancellationToken = default)
    {
        var existingLock = await _dbContext.ItemLocks
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ListingId == listingId, cancellationToken);

        if (existingLock is null)
        {
            return new ItemLockStatusDto(listingId, null, ItemLockLookupStatus.NotFound);
        }

        var status = existingLock.Status == ItemLockStatusType.Locked
            ? ItemLockLookupStatus.Locked
            : ItemLockLookupStatus.Released;

        return new ItemLockStatusDto(existingLock.ListingId, existingLock.ItemId, status);
    }

    public async Task<ItemTransferTraceDto> GetTradeTransferTraceAsync(
        Guid tradeId,
        CancellationToken cancellationToken = default)
    {
        if (tradeId == Guid.Empty)
        {
            throw new InventoryApiException(
                StatusCodes.Status404NotFound,
                InventoryErrorCodes.TransferNotFound,
                "Item transfer record was not found.");
        }

        var transfer = await _dbContext.ItemTransfers
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TradeId == tradeId, cancellationToken);

        if (transfer is null)
        {
            throw new InventoryApiException(
                StatusCodes.Status404NotFound,
                InventoryErrorCodes.TransferNotFound,
                "Item transfer record was not found.");
        }

        var receipt = new TransferReceipt(
            transfer.TransferId,
            transfer.TradeId,
            transfer.GameId,
            transfer.ItemId,
            transfer.SellerId,
            transfer.BuyerId,
            transfer.Quantity,
            transfer.DeliveredAt,
            transfer.ReceiptSignature);

        return new ItemTransferTraceDto(
            transfer.TransferId,
            transfer.TradeId,
            transfer.GameId,
            transfer.ItemId,
            transfer.SellerId,
            transfer.BuyerId,
            transfer.Quantity,
            transfer.Status,
            transfer.DeliveredAt,
            transfer.ReceiptSignature,
            receipt,
            transfer.UpdatedAt);
    }

    public async Task<ReceiptVerificationDto> VerifyTransferReceiptAsync(
        TransferReceipt receipt,
        CancellationToken cancellationToken = default)
    {
        if (receipt.TransferId == Guid.Empty
            || receipt.TradeId == Guid.Empty
            || receipt.GameId == Guid.Empty
            || receipt.ItemId == Guid.Empty
            || receipt.SellerId == Guid.Empty
            || receipt.BuyerId == Guid.Empty
            || receipt.Quantity < 1
            || string.IsNullOrWhiteSpace(receipt.Signature))
        {
            return new ReceiptVerificationDto(
                false,
                InventoryErrorCodes.InvalidReceipt,
                receipt.TransferId,
                receipt.TradeId,
                null);
        }

        if (!_receiptSigner.VerifySignature(receipt))
        {
            return new ReceiptVerificationDto(
                false,
                "SIGNATURE_MISMATCH",
                receipt.TransferId,
                receipt.TradeId,
                null);
        }

        var transfer = await _dbContext.ItemTransfers
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TradeId == receipt.TradeId, cancellationToken);

        if (transfer is null)
        {
            return new ReceiptVerificationDto(
                false,
                InventoryErrorCodes.TransferNotFound,
                receipt.TransferId,
                receipt.TradeId,
                null);
        }

        var matchesPersisted = transfer.TransferId == receipt.TransferId
            && transfer.GameId == receipt.GameId
            && transfer.ItemId == receipt.ItemId
            && transfer.SellerId == receipt.SellerId
            && transfer.BuyerId == receipt.BuyerId
            && transfer.Quantity == receipt.Quantity
            && transfer.DeliveredAt.ToUniversalTime().ToUnixTimeMilliseconds() == receipt.DeliveredAt.ToUniversalTime().ToUnixTimeMilliseconds()
            && string.Equals(transfer.ReceiptSignature, receipt.Signature.Trim(), StringComparison.OrdinalIgnoreCase);

        if (!matchesPersisted)
        {
            return new ReceiptVerificationDto(
                false,
                "PAYLOAD_MISMATCH",
                receipt.TransferId,
                receipt.TradeId,
                transfer.Status);
        }

        return new ReceiptVerificationDto(
            true,
            null,
            transfer.TransferId,
            transfer.TradeId,
            transfer.Status);
    }

    private async Task<List<InventoryItem>> GetPlayerVaultItemsAsync(
        Guid userId,
        Guid? gameId,
        CancellationToken cancellationToken)
    {
        var result = new List<InventoryItem>();

        var sellerLockedItemIds = await _dbContext.ItemLocks
            .AsNoTracking()
            .Where(l => l.SellerId == userId
                && l.Status == ItemLockStatusType.Locked
                && (!gameId.HasValue || l.GameId == gameId.Value))
            .Select(l => l.ItemId)
            .ToListAsync(cancellationToken);

        if (sellerLockedItemIds.Count > 0)
        {
            var lockedItems = await _dbContext.InventoryItems
                .AsNoTracking()
                .Include(x => x.Template)
                .ThenInclude(x => x.Game)
                .Where(x => sellerLockedItemIds.Contains(x.ItemId)
                    && x.OwnerId == CustodyVaultConstants.EscrowVaultUserId
                    && x.Status == InventoryItemStatus.Locked)
                .ToListAsync(cancellationToken);

            result.AddRange(lockedItems);
        }

        var buyerPendingItemIds = await _dbContext.ItemTransfers
            .AsNoTracking()
            .Where(t => t.BuyerId == userId
                && t.Status == ItemTransferStatus.PendingConfirmation
                && (!gameId.HasValue || t.GameId == gameId.Value))
            .Select(t => t.ItemId)
            .ToListAsync(cancellationToken);

        if (buyerPendingItemIds.Count > 0)
        {
            var pendingItems = await _dbContext.InventoryItems
                .AsNoTracking()
                .Include(x => x.Template)
                .ThenInclude(x => x.Game)
                .Where(x => buyerPendingItemIds.Contains(x.ItemId)
                    && x.OwnerId == CustodyVaultConstants.EscrowVaultUserId
                    && x.Status == InventoryItemStatus.PendingConfirmation)
                .ToListAsync(cancellationToken);

            result.AddRange(pendingItems);
        }

        return result;
    }

    private async Task EnsureVaultInventoryExistsAsync(Guid gameId, CancellationToken cancellationToken)
    {
        // Fast lock-free check avoids hot-path serialization on the shared Vault row
        var exists = await _dbContext.Inventories
            .AsNoTracking()
            .AnyAsync(
                x => x.UserId == CustodyVaultConstants.EscrowVaultUserId && x.GameId == gameId,
                cancellationToken);

        if (exists)
        {
            return;
        }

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
                [CustodyVaultConstants.EscrowVaultUserId, gameId, CustodyVaultConstants.EscrowVaultCapacity],
                cancellationToken);
            return;
        }

        _dbContext.Inventories.Add(new Domain.Entities.Inventory
        {
            UserId = CustodyVaultConstants.EscrowVaultUserId,
            GameId = gameId,
            Capacity = CustodyVaultConstants.EscrowVaultCapacity,
            ReservedSlots = 0,
            Version = 1
        });
        await _dbContext.SaveChangesAsync(cancellationToken);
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

    private async Task<Domain.Entities.Inventory> EnsureInventoryExistsAsync(
        Guid userId,
        Guid gameId,
        CancellationToken cancellationToken)
    {
        var existing = await _dbContext.Inventories
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == userId && x.GameId == gameId, cancellationToken);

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

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return created;
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            _dbContext.Entry(created).State = EntityState.Detached;

            return await _dbContext.Inventories
                .AsNoTracking()
                .FirstAsync(x => x.UserId == userId && x.GameId == gameId, cancellationToken);
        }
    }

    private static string NormalizeAndValidateMetadataJson(string? rawMetadata)
    {
        if (string.IsNullOrWhiteSpace(rawMetadata))
        {
            return "[]";
        }

        try
        {
            using var doc = JsonDocument.Parse(rawMetadata);
            if (doc.RootElement.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))
            {
                throw new InventoryApiException(
                    StatusCodes.Status400BadRequest,
                    InventoryErrorCodes.ValidationError,
                    "itemMetadataJson must be a valid JSON array or object.",
                    errors: ["itemMetadataJson must be a valid JSON array or object."]);
            }

            return doc.RootElement.GetRawText();
        }
        catch (JsonException)
        {
            throw new InventoryApiException(
                StatusCodes.Status400BadRequest,
                InventoryErrorCodes.ValidationError,
                "itemMetadataJson must be valid JSON.",
                errors: ["itemMetadataJson must be valid JSON."]);
        }
    }

    private static void ValidateGrantRequest(string idempotencyKey, GrantItemRequest request)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 128)
        {
            errors.Add("Idempotency-Key header is required and must be between 1 and 128 characters.");
        }

        if (request.UserId == Guid.Empty)
        {
            errors.Add("userId must be a valid non-empty UUID.");
        }

        if (request.TemplateId == Guid.Empty)
        {
            errors.Add("templateId must be a valid non-empty UUID.");
        }

        if (request.Quantity < 1)
        {
            errors.Add("quantity must be greater than or equal to 1.");
        }

        if (errors.Count > 0)
        {
            throw new InventoryApiException(
                StatusCodes.Status400BadRequest,
                InventoryErrorCodes.ValidationError,
                "One or more validation errors occurred.",
                errors: errors);
        }
    }

    private static void ValidateLockRequest(LockItemRequest request)
    {
        var errors = new List<string>();

        if (request.ListingId == Guid.Empty)
        {
            errors.Add("listingId must be a valid non-empty UUID.");
        }

        if (request.ItemId == Guid.Empty)
        {
            errors.Add("itemId must be a valid non-empty UUID.");
        }

        if (request.SellerId == Guid.Empty)
        {
            errors.Add("sellerId must be a valid non-empty UUID.");
        }

        if (request.TemplateId == Guid.Empty)
        {
            errors.Add("templateId must be a valid non-empty UUID.");
        }

        if (request.Quantity < 1)
        {
            errors.Add("quantity must be greater than or equal to 1.");
        }

        if (errors.Count > 0)
        {
            throw new InventoryApiException(
                StatusCodes.Status400BadRequest,
                InventoryErrorCodes.ValidationError,
                "One or more validation errors occurred.",
                errors: errors);
        }
    }

    private static void ValidateUnlockRequest(Guid listingId, UnlockItemRequest request)
    {
        var errors = new List<string>();

        if (listingId == Guid.Empty)
        {
            errors.Add("listingId must be a valid non-empty UUID.");
        }

        if (request.ItemId == Guid.Empty)
        {
            errors.Add("itemId must be a valid non-empty UUID.");
        }

        if (request.SellerId == Guid.Empty)
        {
            errors.Add("sellerId must be a valid non-empty UUID.");
        }

        if (errors.Count > 0)
        {
            throw new InventoryApiException(
                StatusCodes.Status400BadRequest,
                InventoryErrorCodes.ValidationError,
                "One or more validation errors occurred.",
                errors: errors);
        }
    }

    private static string ComputeGrantFingerprint(GrantItemRequest request, string normalizedMetadata)
    {
        var canonical = $"{request.UserId:D}|{request.TemplateId:D}|{request.Quantity}|{normalizedMetadata}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hash);
    }

    private static GameDto MapToGameDto(Game game) => new(
        game.GameId,
        game.GameCode,
        game.Name,
        game.IsActive,
        game.CreatedAt,
        game.UpdatedAt);

    private static InventoryItemDto MapToItemDto(InventoryItem item) => new(
        item.ItemId,
        item.OwnerId,
        item.GameId,
        item.Template.Game.GameCode,
        item.Template.Game.Name,
        item.TemplateId,
        item.Template.ExternalItemCode,
        item.Template.Name,
        item.ItemMetadataJson,
        item.Template.Tradable,
        item.Quantity,
        item.Status,
        item.ListingId,
        item.TradeId);

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        return ex.InnerException is SqlException sqlEx && sqlEx.Number is 2601 or 2627;
    }
}
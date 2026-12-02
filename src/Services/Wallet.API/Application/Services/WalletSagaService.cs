using System.Text.Json;
using Marketplace.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Wallet.API.Application.DTOs;
using Wallet.API.Application.Exceptions;
using Wallet.API.Domain.Entities;
using Wallet.API.Domain.Enums;
using Wallet.API.Domain.Errors;
using Wallet.API.Infrastructure.Persistence;
using Wallet.API.Infrastructure.Security;

namespace Wallet.API.Application.Services;

public sealed class WalletSagaService : IWalletSagaService
{
    private readonly WalletDbContext _dbContext;
    private readonly ISettlementReceiptSigner _receiptSigner;

    public WalletSagaService(
        WalletDbContext dbContext,
        ISettlementReceiptSigner receiptSigner)
    {
        _dbContext = dbContext;
        _receiptSigner = receiptSigner;
    }

    public Task<HoldBuyerFundsResult> HoldBuyerFundsAsync(
        HoldBuyerFundsCommand command,
        CancellationToken cancellationToken)
    {
        return ExecuteInTransactionAsync(
            ct => HoldBuyerFundsCoreAsync(command, ct),
            cancellationToken);
    }

    public Task<BidHoldResponse> HoldBidFundsAsync(
        HoldBidFundsRequest request,
        CancellationToken cancellationToken)
    {
        return ExecuteInTransactionAsync(
            ct => HoldBidFundsCoreAsync(request, ct),
            cancellationToken);
    }

    public Task<BidHoldResponse> AttachBidHoldToTradeAsync(
        Guid bidId,
        AttachBidHoldToTradeRequest request,
        CancellationToken cancellationToken)
    {
        return ExecuteInTransactionAsync(
            ct => AttachBidHoldToTradeCoreAsync(bidId, request, ct),
            cancellationToken);
    }

    public Task ReleaseBidHoldAsync(
        ReleaseBidHoldCommand command,
        CancellationToken cancellationToken)
    {
        return ExecuteInTransactionAsync(
            async ct =>
            {
                await ReleaseBidHoldCoreAsync(command, ct);
                return true;
            },
            cancellationToken);
    }

    public Task<SettleTradeResult> SettleTradeAsync(
        SettleTradeCommand command,
        CancellationToken cancellationToken)
    {
        return ExecuteInTransactionAsync(
            ct => SettleTradeCoreAsync(command, ct),
            cancellationToken);
    }

    public Task<RefundBuyerFundsResult> RefundBuyerFundsAsync(
        RefundBuyerFundsCommand command,
        CancellationToken cancellationToken)
    {
        return ExecuteInTransactionAsync(
            ct => RefundBuyerFundsCoreAsync(command, ct),
            cancellationToken);
    }

    private async Task<HoldBuyerFundsResult> HoldBuyerFundsCoreAsync(
        HoldBuyerFundsCommand command,
        CancellationToken cancellationToken)
    {
        var existingRejection = await FindRejectionAsync(command.OperationId, cancellationToken);
        if (existingRejection is not null)
        {
            if (existingRejection.OperationType != WalletOperationType.Hold
                || existingRejection.TradeId != command.TradeId)
            {
                throw new WalletInvariantViolationException(
                    $"Operation '{command.OperationId}' was already rejected for a different operation or trade.");
            }

            return HoldBuyerFundsResult.Rejected(
                command.TradeId,
                command.BuyerId,
                command.Amount,
                existingRejection.FailureCode);
        }

        if (command.Amount <= 0)
        {
            var unexpectedHold = await LockFundHoldByTradeIdAsync(command.TradeId, cancellationToken);
            if (unexpectedHold is not null)
            {
                throw new WalletInvariantViolationException(
                    $"Fund hold for trade '{command.TradeId}' already exists while incoming hold amount is invalid.");
            }

            await PersistRejectionAsync(
                command.OperationId,
                command.TradeId,
                WalletOperationType.Hold,
                WalletErrorCodes.InvalidAmount,
                cancellationToken);

            return HoldBuyerFundsResult.Rejected(
                command.TradeId,
                command.BuyerId,
                command.Amount,
                WalletErrorCodes.InvalidAmount);
        }

        await EnsureWalletExistsAsync(command.BuyerId, cancellationToken);
        var buyerWallet = await LockWalletAsync(command.BuyerId, cancellationToken)
            ?? throw new WalletInvariantViolationException(
                $"Buyer wallet '{command.BuyerId}' could not be loaded after initialization.");

        var existingHold = await LockFundHoldByTradeIdAsync(command.TradeId, cancellationToken);
        if (existingHold is not null)
        {
            if (existingHold.BuyerId != command.BuyerId || existingHold.Amount != command.Amount)
            {
                throw new WalletInvariantViolationException(
                    $"Existing fund hold for trade '{command.TradeId}' does not match buyer or amount.");
            }

            return HoldBuyerFundsResult.Held(command.TradeId, existingHold.BuyerId, existingHold.Amount);
        }

        var availableBalance = checked(buyerWallet.TotalBalance - buyerWallet.HoldBalance);
        if (availableBalance < command.Amount)
        {
            await PersistRejectionAsync(
                command.OperationId,
                command.TradeId,
                WalletOperationType.Hold,
                WalletErrorCodes.InsufficientFunds,
                cancellationToken);

            return HoldBuyerFundsResult.Rejected(
                command.TradeId,
                command.BuyerId,
                command.Amount,
                WalletErrorCodes.InsufficientFunds);
        }

        var now = DateTimeOffset.UtcNow;

        buyerWallet.HoldBalance = checked(buyerWallet.HoldBalance + command.Amount);
        buyerWallet.Version = checked(buyerWallet.Version + 1);

        _dbContext.FundHolds.Add(new FundHold
        {
            HoldId = command.TradeId,
            TradeId = command.TradeId,
            ListingId = null,
            BidId = null,
            Purpose = FundHoldPurpose.DirectTrade,
            BuyerId = command.BuyerId,
            Amount = command.Amount,
            Status = FundHoldStatus.Held,
            CreatedAt = now,
            UpdatedAt = now
        });

        _dbContext.WalletTransactions.Add(new WalletTransaction
        {
            EntryId = Guid.NewGuid(),
            UserId = command.BuyerId,
            OperationKey = $"hold:{command.TradeId:D}",
            TradeId = command.TradeId,
            BidId = null,
            TopUpId = null,
            TotalDelta = 0L,
            HoldDelta = command.Amount,
            FeeGem = null,
            Type = WalletTransactionType.Hold,
            CreatedAt = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return HoldBuyerFundsResult.Held(command.TradeId, command.BuyerId, command.Amount);
    }

    private async Task<BidHoldResponse> HoldBidFundsCoreAsync(
        HoldBidFundsRequest request,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        if (request.ListingId == Guid.Empty) errors.Add("listingId must be a valid non-empty UUID.");
        if (request.BidId == Guid.Empty) errors.Add("bidId must be a valid non-empty UUID.");
        if (request.BidderId == Guid.Empty) errors.Add("bidderId must be a valid non-empty UUID.");
        if (request.Amount <= 0) errors.Add("amount must be greater than 0.");

        if (errors.Count > 0)
        {
            throw new WalletApiException(
                StatusCodes.Status400BadRequest,
                WalletErrorCodes.ValidationError,
                "One or more validation errors occurred.",
                errors: errors);
        }

        await EnsureWalletExistsAsync(request.BidderId, cancellationToken);
        var bidderWallet = await LockWalletAsync(request.BidderId, cancellationToken)
            ?? throw new WalletInvariantViolationException(
                $"Bidder wallet '{request.BidderId}' could not be loaded after initialization.");

        var existingHold = await LockFundHoldByBidIdAsync(request.BidId, cancellationToken);
        if (existingHold is not null)
        {
            if (existingHold.Purpose != FundHoldPurpose.AuctionBid
                || existingHold.ListingId != request.ListingId
                || existingHold.BuyerId != request.BidderId
                || existingHold.Amount != request.Amount)
            {
                throw new WalletApiException(
                    StatusCodes.Status409Conflict,
                    WalletErrorCodes.HoldMismatch,
                    "Bid hold already exists with different parameters.");
            }

            if (existingHold.Status == FundHoldStatus.Released)
            {
                throw new WalletApiException(
                    StatusCodes.Status409Conflict,
                    WalletErrorCodes.HoldAlreadyReleased,
                    "Bid hold has already been released.");
            }

            return MapToBidHoldResponse(existingHold);
        }

        var availableBalance = checked(bidderWallet.TotalBalance - bidderWallet.HoldBalance);
        if (availableBalance < request.Amount)
        {
            throw new WalletApiException(
                StatusCodes.Status409Conflict,
                WalletErrorCodes.InsufficientFunds,
                "Insufficient available Gem balance to place this bid.");
        }

        var now = DateTimeOffset.UtcNow;

        bidderWallet.HoldBalance = checked(bidderWallet.HoldBalance + request.Amount);
        bidderWallet.Version = checked(bidderWallet.Version + 1);

        var hold = new FundHold
        {
            HoldId = request.BidId,
            TradeId = null,
            ListingId = request.ListingId,
            BidId = request.BidId,
            Purpose = FundHoldPurpose.AuctionBid,
            BuyerId = request.BidderId,
            Amount = request.Amount,
            Status = FundHoldStatus.Held,
            CreatedAt = now,
            UpdatedAt = now
        };

        _dbContext.FundHolds.Add(hold);

        _dbContext.WalletTransactions.Add(new WalletTransaction
        {
            EntryId = Guid.NewGuid(),
            UserId = request.BidderId,
            OperationKey = $"bid-hold:{request.BidId:D}",
            TradeId = null,
            BidId = request.BidId,
            TopUpId = null,
            TotalDelta = 0L,
            HoldDelta = request.Amount,
            FeeGem = null,
            Type = WalletTransactionType.Hold,
            CreatedAt = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return MapToBidHoldResponse(hold);
    }

    private async Task<BidHoldResponse> AttachBidHoldToTradeCoreAsync(
        Guid bidId,
        AttachBidHoldToTradeRequest request,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        if (bidId == Guid.Empty) errors.Add("bidId must be a valid non-empty UUID.");
        if (request.ListingId == Guid.Empty) errors.Add("listingId must be a valid non-empty UUID.");
        if (request.TradeId == Guid.Empty) errors.Add("tradeId must be a valid non-empty UUID.");
        if (request.BuyerId == Guid.Empty) errors.Add("buyerId must be a valid non-empty UUID.");
        if (request.Amount <= 0) errors.Add("amount must be greater than 0.");

        if (errors.Count > 0)
        {
            throw new WalletApiException(
                StatusCodes.Status400BadRequest,
                WalletErrorCodes.ValidationError,
                "One or more validation errors occurred.",
                errors: errors);
        }

        var hold = await LockFundHoldByBidIdAsync(bidId, cancellationToken);
        if (hold is null)
        {
            throw new WalletApiException(
                StatusCodes.Status404NotFound,
                WalletErrorCodes.HoldNotFound,
                "Bid fund hold was not found.");
        }

        if (hold.Purpose != FundHoldPurpose.AuctionBid
            || hold.ListingId != request.ListingId
            || hold.BuyerId != request.BuyerId
            || hold.Amount != request.Amount)
        {
            throw new WalletApiException(
                StatusCodes.Status409Conflict,
                WalletErrorCodes.HoldMismatch,
                "Bid fund hold does not match the auction winner parameters.");
        }

        if (hold.TradeId == request.TradeId)
        {
            return MapToBidHoldResponse(hold);
        }

        if (hold.TradeId.HasValue && hold.TradeId.Value != request.TradeId)
        {
            throw new WalletApiException(
                StatusCodes.Status409Conflict,
                WalletErrorCodes.HoldMismatch,
                "Bid fund hold is already attached to a different trade.");
        }

        if (hold.Status == FundHoldStatus.Released)
        {
            throw new WalletApiException(
                StatusCodes.Status409Conflict,
                WalletErrorCodes.HoldAlreadyReleased,
                "Bid fund hold has already been released.");
        }

        if (hold.Status != FundHoldStatus.Held)
        {
            throw new WalletApiException(
                StatusCodes.Status409Conflict,
                WalletErrorCodes.HoldInvalidStatus,
                $"Bid fund hold cannot be attached from status '{hold.Status}'.");
        }

        hold.TradeId = request.TradeId;
        hold.UpdatedAt = DateTimeOffset.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);

        return MapToBidHoldResponse(hold);
    }

    private async Task ReleaseBidHoldCoreAsync(
        ReleaseBidHoldCommand command,
        CancellationToken cancellationToken)
    {
        if (command.BidId == Guid.Empty
            || command.ListingId == Guid.Empty
            || command.BidderId == Guid.Empty
            || command.Amount <= 0)
        {
            throw new WalletInvariantViolationException(
                $"ReleaseBidHoldCommand for bid '{command.BidId}' contains invalid identifiers or amount.");
        }

        var bidderWallet = await LockWalletAsync(command.BidderId, cancellationToken);
        var hold = await LockFundHoldByBidIdAsync(command.BidId, cancellationToken);

        if (hold is null)
        {
            throw new WalletInvariantViolationException(
                $"Bid fund hold for bid '{command.BidId}' was not found.");
        }

        if (hold.Purpose != FundHoldPurpose.AuctionBid
            || hold.ListingId != command.ListingId
            || hold.BuyerId != command.BidderId
            || hold.Amount != command.Amount)
        {
            throw new WalletInvariantViolationException(
                $"Bid fund hold for bid '{command.BidId}' does not match release command payload.");
        }

        if (hold.Status == FundHoldStatus.Released)
        {
            return;
        }

        if (hold.Status == FundHoldStatus.Settled || hold.TradeId.HasValue)
        {
            throw new WalletInvariantViolationException(
                $"Bid fund hold for bid '{command.BidId}' is already bound to a trade or settled and cannot be released as outbid.");
        }

        if (hold.Status != FundHoldStatus.Held)
        {
            throw new WalletInvariantViolationException(
                $"Bid fund hold for bid '{command.BidId}' has unexpected status '{hold.Status}'.");
        }

        if (bidderWallet is null || bidderWallet.HoldBalance < command.Amount)
        {
            throw new WalletInvariantViolationException(
                $"Bidder wallet '{command.BidderId}' has insufficient held balance to release bid '{command.BidId}'.");
        }

        var now = DateTimeOffset.UtcNow;

        bidderWallet.HoldBalance = checked(bidderWallet.HoldBalance - command.Amount);
        bidderWallet.Version = checked(bidderWallet.Version + 1);

        hold.Status = FundHoldStatus.Released;
        hold.UpdatedAt = now;

        _dbContext.WalletTransactions.Add(new WalletTransaction
        {
            EntryId = Guid.NewGuid(),
            UserId = command.BidderId,
            OperationKey = $"bid-release:{command.BidId:D}",
            TradeId = null,
            BidId = command.BidId,
            TopUpId = null,
            TotalDelta = 0L,
            HoldDelta = checked(-command.Amount),
            FeeGem = null,
            Type = WalletTransactionType.Release,
            CreatedAt = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<SettleTradeResult> SettleTradeCoreAsync(
        SettleTradeCommand command,
        CancellationToken cancellationToken)
    {
        var existingRejection = await FindRejectionAsync(command.OperationId, cancellationToken);
        if (existingRejection is not null)
        {
            if (existingRejection.OperationType != WalletOperationType.Settle
                || existingRejection.TradeId != command.TradeId)
            {
                throw new WalletInvariantViolationException(
                    $"Operation '{command.OperationId}' was already rejected for a different operation or trade.");
            }

            return SettleTradeResult.Rejected(command.TradeId, existingRejection.FailureCode);
        }

        if (command.BuyerId == command.SellerId)
        {
            await PersistRejectionAsync(
                command.OperationId,
                command.TradeId,
                WalletOperationType.Settle,
                WalletErrorCodes.SelfPurchase,
                cancellationToken);

            return SettleTradeResult.Rejected(command.TradeId, WalletErrorCodes.SelfPurchase);
        }

        if (!AreSettlementAmountsValid(command.GrossGem, command.FeeGem, command.SellerNetGem))
        {
            await PersistRejectionAsync(
                command.OperationId,
                command.TradeId,
                WalletOperationType.Settle,
                WalletErrorCodes.InvalidSettlementAmounts,
                cancellationToken);

            return SettleTradeResult.Rejected(command.TradeId, WalletErrorCodes.InvalidSettlementAmounts);
        }

        await EnsureWalletExistsAsync(command.SellerId, cancellationToken);

        var (firstUserId, secondUserId) = command.BuyerId.CompareTo(command.SellerId) < 0
            ? (command.BuyerId, command.SellerId)
            : (command.SellerId, command.BuyerId);

        var firstWallet = await LockWalletAsync(firstUserId, cancellationToken);
        var secondWallet = await LockWalletAsync(secondUserId, cancellationToken);

        var buyerWallet = firstUserId == command.BuyerId ? firstWallet : secondWallet;
        var sellerWallet = firstUserId == command.SellerId ? firstWallet : secondWallet;

        var hold = await LockFundHoldByTradeIdAsync(command.TradeId, cancellationToken);
        if (hold is null && command.WinningBidId.HasValue)
        {
            hold = await LockFundHoldByBidIdAsync(command.WinningBidId.Value, cancellationToken);
            if (hold is not null && hold.TradeId.HasValue && hold.TradeId.Value != command.TradeId)
            {
                await PersistRejectionAsync(
                    command.OperationId,
                    command.TradeId,
                    WalletOperationType.Settle,
                    WalletErrorCodes.HoldMismatch,
                    cancellationToken);

                return SettleTradeResult.Rejected(command.TradeId, WalletErrorCodes.HoldMismatch);
            }
        }

        if (hold is null)
        {
            await PersistRejectionAsync(
                command.OperationId,
                command.TradeId,
                WalletOperationType.Settle,
                WalletErrorCodes.HoldNotFound,
                cancellationToken);

            return SettleTradeResult.Rejected(command.TradeId, WalletErrorCodes.HoldNotFound);
        }

        if (hold.Status == FundHoldStatus.Settled)
        {
            if (hold.BuyerId != command.BuyerId || hold.Amount != command.GrossGem)
            {
                throw new WalletInvariantViolationException(
                    $"Settled fund hold for trade '{command.TradeId}' does not match incoming settlement command.");
            }

            var existingCredit = await _dbContext.WalletTransactions
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    t => t.TradeId == command.TradeId && t.Type == WalletTransactionType.SettlementCredit,
                    cancellationToken);

            if (existingCredit is not null
                && (existingCredit.UserId != command.SellerId || existingCredit.TotalDelta != command.SellerNetGem))
            {
                throw new WalletInvariantViolationException(
                    $"Existing settlement credit for trade '{command.TradeId}' does not match seller or net amount.");
            }

            var existingReceipt = await _dbContext.SettlementReceipts
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.TradeId == command.TradeId, cancellationToken);

            SettlementReceipt replayReceipt;
            if (existingReceipt is not null)
            {
                var ids = JsonSerializer.Deserialize<Guid[]>(existingReceipt.LedgerEntryIdsJson) ?? [];
                replayReceipt = new SettlementReceipt(
                    existingReceipt.TradeId,
                    existingReceipt.BuyerId,
                    existingReceipt.SellerId,
                    existingReceipt.GrossGem,
                    existingReceipt.FeeGem,
                    existingReceipt.SellerNetGem,
                    ids,
                    existingReceipt.SettledAt.ToUniversalTime(),
                    existingReceipt.Signature);
            }
            else
            {
                var rawLedgerEntries = await _dbContext.WalletTransactions
                    .AsNoTracking()
                    .Where(t => t.TradeId == command.TradeId
                        && (t.Type == WalletTransactionType.SettlementDebit
                            || t.Type == WalletTransactionType.SettlementCredit
                            || t.Type == WalletTransactionType.TaxBurn))
                    .Select(t => new { t.EntryId, t.CreatedAt })
                    .ToListAsync(cancellationToken);

                var ledgerIds = rawLedgerEntries
                    .OrderBy(t => t.CreatedAt)
                    .ThenBy(t => t.EntryId)
                    .Select(t => t.EntryId)
                    .ToList();

                replayReceipt = _receiptSigner.CreateSignedReceipt(
                    command.TradeId,
                    command.BuyerId,
                    command.SellerId,
                    command.GrossGem,
                    command.FeeGem,
                    command.SellerNetGem,
                    ledgerIds,
                    hold.UpdatedAt);
            }

            return SettleTradeResult.Settled(
                command.TradeId,
                command.GrossGem,
                command.FeeGem,
                command.SellerNetGem,
                replayReceipt);
        }

        if (hold.Status == FundHoldStatus.Released)
        {
            await PersistRejectionAsync(
                command.OperationId,
                command.TradeId,
                WalletOperationType.Settle,
                WalletErrorCodes.HoldAlreadyReleased,
                cancellationToken);

            return SettleTradeResult.Rejected(command.TradeId, WalletErrorCodes.HoldAlreadyReleased);
        }

        if (hold.Status != FundHoldStatus.Held)
        {
            await PersistRejectionAsync(
                command.OperationId,
                command.TradeId,
                WalletOperationType.Settle,
                WalletErrorCodes.HoldInvalidStatus,
                cancellationToken);

            return SettleTradeResult.Rejected(command.TradeId, WalletErrorCodes.HoldInvalidStatus);
        }

        if (hold.BuyerId != command.BuyerId || hold.Amount != command.GrossGem)
        {
            await PersistRejectionAsync(
                command.OperationId,
                command.TradeId,
                WalletOperationType.Settle,
                WalletErrorCodes.HoldMismatch,
                cancellationToken);

            return SettleTradeResult.Rejected(command.TradeId, WalletErrorCodes.HoldMismatch);
        }

        if (buyerWallet is null || sellerWallet is null)
        {
            throw new WalletInvariantViolationException(
                $"Buyer or seller wallet could not be locked for trade '{command.TradeId}'.");
        }

        if (buyerWallet.TotalBalance < command.GrossGem || buyerWallet.HoldBalance < command.GrossGem)
        {
            throw new WalletInvariantViolationException(
                $"Buyer wallet '{command.BuyerId}' has insufficient total or held balance to settle trade '{command.TradeId}'.");
        }

        var now = DateTimeOffset.UtcNow;

        buyerWallet.TotalBalance = checked(buyerWallet.TotalBalance - command.GrossGem);
        buyerWallet.HoldBalance = checked(buyerWallet.HoldBalance - command.GrossGem);
        buyerWallet.Version = checked(buyerWallet.Version + 1);

        sellerWallet.TotalBalance = checked(sellerWallet.TotalBalance + command.SellerNetGem);
        sellerWallet.Version = checked(sellerWallet.Version + 1);

        hold.TradeId ??= command.TradeId;
        hold.Status = FundHoldStatus.Settled;
        hold.UpdatedAt = now;

        var debitEntry = new WalletTransaction
        {
            EntryId = Guid.NewGuid(),
            UserId = command.BuyerId,
            OperationKey = $"settle:{command.TradeId:D}:debit:{command.BuyerId:D}",
            TradeId = command.TradeId,
            BidId = hold.BidId,
            TopUpId = null,
            TotalDelta = checked(-command.GrossGem),
            HoldDelta = checked(-command.GrossGem),
            FeeGem = null,
            Type = WalletTransactionType.SettlementDebit,
            CreatedAt = now
        };

        var creditEntry = new WalletTransaction
        {
            EntryId = Guid.NewGuid(),
            UserId = command.SellerId,
            OperationKey = $"settle:{command.TradeId:D}:credit:{command.SellerId:D}",
            TradeId = command.TradeId,
            BidId = hold.BidId,
            TopUpId = null,
            TotalDelta = command.SellerNetGem,
            HoldDelta = 0L,
            FeeGem = null,
            Type = WalletTransactionType.SettlementCredit,
            CreatedAt = now
        };

        var taxBurnEntry = new WalletTransaction
        {
            EntryId = Guid.NewGuid(),
            UserId = command.SellerId,
            OperationKey = $"settle:{command.TradeId:D}:taxburn:{command.SellerId:D}",
            TradeId = command.TradeId,
            BidId = hold.BidId,
            TopUpId = null,
            TotalDelta = 0L,
            HoldDelta = 0L,
            FeeGem = command.FeeGem,
            Type = WalletTransactionType.TaxBurn,
            CreatedAt = now
        };

        _dbContext.WalletTransactions.AddRange(debitEntry, creditEntry, taxBurnEntry);

        Guid[] ledgerEntryIds = [debitEntry.EntryId, creditEntry.EntryId, taxBurnEntry.EntryId];
        var receipt = _receiptSigner.CreateSignedReceipt(
            command.TradeId,
            command.BuyerId,
            command.SellerId,
            command.GrossGem,
            command.FeeGem,
            command.SellerNetGem,
            ledgerEntryIds,
            now);

        _dbContext.SettlementReceipts.Add(new SettlementReceiptRecord
        {
            TradeId = receipt.TradeId,
            BuyerId = receipt.BuyerId,
            SellerId = receipt.SellerId,
            GrossGem = receipt.GrossGem,
            FeeGem = receipt.FeeGem,
            SellerNetGem = receipt.SellerNetGem,
            LedgerEntryIdsJson = JsonSerializer.Serialize(ledgerEntryIds),
            SettledAt = receipt.SettledAt,
            Signature = receipt.Signature
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return SettleTradeResult.Settled(
            command.TradeId,
            command.GrossGem,
            command.FeeGem,
            command.SellerNetGem,
            receipt);
    }

    private async Task<RefundBuyerFundsResult> RefundBuyerFundsCoreAsync(
        RefundBuyerFundsCommand command,
        CancellationToken cancellationToken)
    {
        if (command.Amount <= 0)
        {
            throw new WalletInvariantViolationException(
                $"Refund amount for trade '{command.TradeId}' must be positive.");
        }

        var buyerWallet = await LockWalletAsync(command.BuyerId, cancellationToken);
        var hold = await LockFundHoldByTradeIdAsync(command.TradeId, cancellationToken);

        if (hold is null && command.WinningBidId.HasValue)
        {
            hold = await LockFundHoldByBidIdAsync(command.WinningBidId.Value, cancellationToken);
            if (hold is not null && hold.TradeId.HasValue && hold.TradeId.Value != command.TradeId)
            {
                throw new WalletInvariantViolationException(
                    $"Bid fund hold '{command.WinningBidId.Value}' is attached to a different trade.");
            }
        }

        if (hold is null)
        {
            throw new WalletInvariantViolationException(
                $"Fund hold for trade '{command.TradeId}' does not exist and cannot be refunded.");
        }

        if (hold.Status == FundHoldStatus.Settled)
        {
            throw new WalletInvariantViolationException(
                $"Fund hold for trade '{command.TradeId}' is already Settled and must never be released.");
        }

        if (hold.BuyerId != command.BuyerId || hold.Amount != command.Amount)
        {
            throw new WalletInvariantViolationException(
                $"Fund hold for trade '{command.TradeId}' does not match buyer or refund amount.");
        }

        if (hold.Status == FundHoldStatus.Released)
        {
            return new RefundBuyerFundsResult(command.TradeId, hold.Amount);
        }

        if (hold.Status != FundHoldStatus.Held)
        {
            throw new WalletInvariantViolationException(
                $"Fund hold for trade '{command.TradeId}' has unexpected status '{hold.Status}'.");
        }

        if (buyerWallet is null || buyerWallet.HoldBalance < command.Amount)
        {
            throw new WalletInvariantViolationException(
                $"Buyer wallet '{command.BuyerId}' has insufficient held balance to release trade '{command.TradeId}'.");
        }

        var now = DateTimeOffset.UtcNow;

        buyerWallet.HoldBalance = checked(buyerWallet.HoldBalance - command.Amount);
        buyerWallet.Version = checked(buyerWallet.Version + 1);

        hold.TradeId ??= command.TradeId;
        hold.Status = FundHoldStatus.Released;
        hold.UpdatedAt = now;

        _dbContext.WalletTransactions.Add(new WalletTransaction
        {
            EntryId = Guid.NewGuid(),
            UserId = command.BuyerId,
            OperationKey = $"release:{command.TradeId:D}",
            TradeId = command.TradeId,
            BidId = hold.BidId,
            TopUpId = null,
            TotalDelta = 0L,
            HoldDelta = checked(-command.Amount),
            FeeGem = null,
            Type = WalletTransactionType.Release,
            CreatedAt = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new RefundBuyerFundsResult(command.TradeId, hold.Amount);
    }

    private async Task<TResult> ExecuteInTransactionAsync<TResult>(
        Func<CancellationToken, Task<TResult>> action,
        CancellationToken cancellationToken)
    {
        IDbContextTransaction? ownedTransaction = null;

        if (_dbContext.Database.CurrentTransaction is null && _dbContext.Database.IsRelational())
        {
            ownedTransaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }

        try
        {
            var result = await action(cancellationToken);

            if (ownedTransaction is not null)
            {
                await ownedTransaction.CommitAsync(cancellationToken);
            }

            return result;
        }
        finally
        {
            if (ownedTransaction is not null)
            {
                await ownedTransaction.DisposeAsync();
            }
        }
    }

    private Task<WalletOperationRejection?> FindRejectionAsync(
        Guid operationId,
        CancellationToken cancellationToken)
    {
        return _dbContext.WalletOperationRejections
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.OperationId == operationId, cancellationToken);
    }

    private async Task PersistRejectionAsync(
        Guid operationId,
        Guid tradeId,
        WalletOperationType operationType,
        string failureCode,
        CancellationToken cancellationToken)
    {
        _dbContext.WalletOperationRejections.Add(new WalletOperationRejection
        {
            OperationId = operationId,
            TradeId = tradeId,
            OperationType = operationType,
            FailureCode = failureCode,
            CreatedAt = DateTimeOffset.UtcNow
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task EnsureWalletExistsAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (_dbContext.Database.IsSqlServer())
        {
            await _dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                IF NOT EXISTS (SELECT 1 FROM dbo.Wallets WITH (UPDLOCK, HOLDLOCK) WHERE UserId = {userId})
                BEGIN
                    INSERT INTO dbo.Wallets (UserId, TotalBalance, HoldBalance, Version)
                    VALUES ({userId}, 0, 0, 1);
                END
                """,
                cancellationToken);
            return;
        }

        var exists = await _dbContext.Wallets
            .AnyAsync(w => w.UserId == userId, cancellationToken);

        if (!exists)
        {
            _dbContext.Wallets.Add(new Domain.Entities.Wallet
            {
                UserId = userId,
                TotalBalance = 0L,
                HoldBalance = 0L,
                Version = 1L
            });

            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private Task<Domain.Entities.Wallet?> LockWalletAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.IsSqlServer())
        {
            return _dbContext.Wallets
                .FromSqlInterpolated(
                    $"SELECT UserId, TotalBalance, HoldBalance, Version FROM dbo.Wallets WITH (UPDLOCK, ROWLOCK) WHERE UserId = {userId}")
                .FirstOrDefaultAsync(cancellationToken);
        }

        return _dbContext.Wallets
            .FirstOrDefaultAsync(w => w.UserId == userId, cancellationToken);
    }

    private Task<FundHold?> LockFundHoldByTradeIdAsync(
        Guid tradeId,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.IsSqlServer())
        {
            return _dbContext.FundHolds
                .FromSqlInterpolated(
                    $"SELECT HoldId, TradeId, ListingId, BidId, Purpose, BuyerId, Amount, Status, CreatedAt, UpdatedAt FROM dbo.FundHolds WITH (UPDLOCK, ROWLOCK) WHERE TradeId = {tradeId}")
                .FirstOrDefaultAsync(cancellationToken);
        }

        return _dbContext.FundHolds
            .FirstOrDefaultAsync(h => h.TradeId == tradeId, cancellationToken);
    }

    private Task<FundHold?> LockFundHoldByBidIdAsync(
        Guid bidId,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.IsSqlServer())
        {
            return _dbContext.FundHolds
                .FromSqlInterpolated(
                    $"SELECT HoldId, TradeId, ListingId, BidId, Purpose, BuyerId, Amount, Status, CreatedAt, UpdatedAt FROM dbo.FundHolds WITH (UPDLOCK, ROWLOCK) WHERE BidId = {bidId}")
                .FirstOrDefaultAsync(cancellationToken);
        }

        return _dbContext.FundHolds
            .FirstOrDefaultAsync(h => h.BidId == bidId, cancellationToken);
    }

    private static BidHoldResponse MapToBidHoldResponse(FundHold hold) => new(
        hold.HoldId,
        hold.TradeId,
        hold.ListingId!.Value,
        hold.BidId!.Value,
        hold.BuyerId,
        hold.Amount,
        hold.Status,
        hold.CreatedAt.ToUniversalTime(),
        hold.UpdatedAt.ToUniversalTime());

    private static bool AreSettlementAmountsValid(long grossGem, long feeGem, long sellerNetGem)
    {
        if (grossGem <= 0 || feeGem < 0 || sellerNetGem < 0)
        {
            return false;
        }

        try
        {
            return checked(feeGem + sellerNetGem) == grossGem;
        }
        catch (OverflowException)
        {
            return false;
        }
    }
}
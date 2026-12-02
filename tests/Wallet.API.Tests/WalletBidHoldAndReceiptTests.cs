using Marketplace.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Wallet.API.Application.DTOs;
using Wallet.API.Application.Exceptions;
using Wallet.API.Domain.Enums;
using Wallet.API.Tests.Helpers;
using WalletEntity = Wallet.API.Domain.Entities.Wallet;

namespace Wallet.API.Tests;

public sealed class WalletBidHoldAndReceiptTests {
    [Fact]
    public async Task AuctionBidLifecycle_OutbidReleaseAndWinnerSettlement_ProducesVerifiableReceipt() {
        await using var fixture = new WalletTestFixture();
        var bidderA = Guid.NewGuid();
        var bidderB = Guid.NewGuid();
        var sellerId = Guid.NewGuid();
        var listingId = Guid.NewGuid();
        var bidA = Guid.NewGuid();
        var bidB = Guid.NewGuid();
        var tradeId = Guid.NewGuid();

        await using (var seedDb = fixture.CreateDbContext()) {
            seedDb.Wallets.AddRange(
                new WalletEntity { UserId = bidderA, TotalBalance = 1000L, HoldBalance = 0L, Version = 1L },
                new WalletEntity { UserId = bidderB, TotalBalance = 1000L, HoldBalance = 0L, Version = 1L },
                new WalletEntity { UserId = sellerId, TotalBalance = 200L, HoldBalance = 0L, Version = 1L }
            );
            await seedDb.SaveChangesAsync();
        }

        await using (var db = fixture.CreateDbContext()) {
            var saga = fixture.CreateSagaService(db);

            var holdA = await saga.HoldBidFundsAsync(new HoldBidFundsRequest(listingId, bidA, bidderA, 500L), CancellationToken.None);
            var holdAReplay = await saga.HoldBidFundsAsync(new HoldBidFundsRequest(listingId, bidA, bidderA, 500L), CancellationToken.None);
            Assert.Equal(holdA.HoldId, holdAReplay.HoldId);

            var holdB = await saga.HoldBidFundsAsync(new HoldBidFundsRequest(listingId, bidB, bidderB, 700L), CancellationToken.None);
            Assert.Equal(FundHoldStatus.Held, holdB.Status);

            await saga.ReleaseBidHoldAsync(
                new ReleaseBidHoldCommand(Guid.NewGuid(), Guid.NewGuid(), listingId, bidA, bidderA, 500L),
                CancellationToken.None
            );
            await saga.ReleaseBidHoldAsync(
                new ReleaseBidHoldCommand(Guid.NewGuid(), Guid.NewGuid(), listingId, bidA, bidderA, 500L),
                CancellationToken.None
            );

            var attached = await saga.AttachBidHoldToTradeAsync(
                bidB,
                new AttachBidHoldToTradeRequest(listingId, tradeId, bidderB, 700L),
                CancellationToken.None
            );
            Assert.Equal(tradeId, attached.TradeId);

            var settled = await saga.SettleTradeAsync(
                new SettleTradeCommand(Guid.NewGuid(), Guid.NewGuid(), tradeId, bidderB, sellerId, 700L, 35L, 665L, bidB),
                CancellationToken.None
            );
            Assert.True(settled.IsSettled);
            Assert.NotNull(settled.Receipt);
        }

        await using (var verifyDb = fixture.CreateDbContext()) {
            var walletA = await verifyDb.Wallets.AsNoTracking().SingleAsync(w => w.UserId == bidderA);
            var walletB = await verifyDb.Wallets.AsNoTracking().SingleAsync(w => w.UserId == bidderB);
            var walletSeller = await verifyDb.Wallets.AsNoTracking().SingleAsync(w => w.UserId == sellerId);

            Assert.Equal(1000L, walletA.TotalBalance);
            Assert.Equal(0L, walletA.HoldBalance);

            Assert.Equal(300L, walletB.TotalBalance);
            Assert.Equal(0L, walletB.HoldBalance);

            Assert.Equal(865L, walletSeller.TotalBalance);

            var queryService = fixture.CreateQueryService(verifyDb);
            var trace = await queryService.GetTradeTraceAsync(tradeId, CancellationToken.None);

            Assert.Equal(SettlementStatus.Settled, trace.SettlementStatus);
            Assert.NotNull(trace.Hold);
            Assert.Equal(FundHoldPurpose.AuctionBid, trace.Hold!.Purpose);
            Assert.Equal(bidB, trace.Hold.BidId);
            Assert.NotNull(trace.SettlementReceipt);
            Assert.Equal(4, trace.Entries.Count);

            var validCheck = await queryService.VerifySettlementReceiptAsync(trace.SettlementReceipt!, CancellationToken.None);
            Assert.True(validCheck.Valid);
            Assert.Null(validCheck.Reason);

            var tampered = trace.SettlementReceipt! with { GrossGem = 701L };
            var tamperedCheck = await queryService.VerifySettlementReceiptAsync(tampered, CancellationToken.None);
            Assert.False(tamperedCheck.Valid);
            Assert.Equal("SIGNATURE_MISMATCH", tamperedCheck.Reason);
        }
    }

    [Fact]
    public async Task HoldBidFunds_InsufficientAvailableBalance_ThrowsWalletApiException() {
        await using var fixture = new WalletTestFixture();
        var bidderId = Guid.NewGuid();

        await using (var seedDb = fixture.CreateDbContext()) {
            seedDb.Wallets.Add(new WalletEntity { UserId = bidderId, TotalBalance = 300L, HoldBalance = 0L, Version = 1L });
            await seedDb.SaveChangesAsync();
        }

        await using var db = fixture.CreateDbContext();
        var saga = fixture.CreateSagaService(db);

        await Assert.ThrowsAsync<WalletApiException>(() =>
            saga.HoldBidFundsAsync(new HoldBidFundsRequest(Guid.NewGuid(), Guid.NewGuid(), bidderId, 301L), CancellationToken.None)
        );
    }
}
using Admin.API.Application.DTOs;
using Admin.API.Application.Interfaces;
using Admin.API.Application.Options;
using Admin.API.Application.Services;
using Admin.API.Infrastructure.Persistence;
using Marketplace.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Admin.API.Tests;

public sealed class PlatformAdminAndSupportTests {
    private static AdminDbContext CreateUnconnectedDbContext() {
        var options = new DbContextOptionsBuilder<AdminDbContext>()
            .UseSqlServer("Server=.;Database=AdminUnitTestUnused;")
            .Options;
        return new AdminDbContext(options);
    }

    [Fact]
    public async Task GameAdmin_CreateAndUpdateGame_ValidatesAndMapsConflicts() {
        var gameId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var inventoryClient = new StubInventoryInternalClient {
            OnCreateGame = req => new InternalCallResult<GameDto>(
                InternalCallOutcome.Success,
                new GameDto(gameId, req.GameCode.ToUpperInvariant(), req.Name, req.IsActive, now, now)
            ),
            OnUpdateGame = (id, req) => new InternalCallResult<GameDto>(
                InternalCallOutcome.Success,
                new GameDto(id, "CHRONO_BLADE", req.Name ?? "Chrono Blade", req.IsActive ?? true, now, now)
            )
        };

        var service = new GameAdminService(inventoryClient);

        var invalid = await service.CreateGameAsync(new CreateGameRequest(" ", ""), "trace-1", CancellationToken.None);
        Assert.False(invalid.IsSuccess);
        Assert.Equal("VALIDATION_ERROR", invalid.Error!.Code);

        var created = await service.CreateGameAsync(new CreateGameRequest("chrono_blade", "Chrono Blade", true), "trace-2", CancellationToken.None);
        Assert.True(created.IsSuccess);
        Assert.Equal(gameId, created.Value!.GameId);

        inventoryClient.OnCreateGame = _ => new InternalCallResult<GameDto>(InternalCallOutcome.Conflict, null, "GAME_CODE_EXISTS", "Duplicate code.");
        var duplicate = await service.CreateGameAsync(new CreateGameRequest("CHRONO_BLADE", "Chrono Blade", true), "trace-3", CancellationToken.None);
        Assert.False(duplicate.IsSuccess);
        Assert.Equal("GAME_CODE_EXISTS", duplicate.Error!.Code);

        var emptyPatch = await service.UpdateGameAsync(gameId, new UpdateGameRequest(null, null), "trace-4", CancellationToken.None);
        Assert.False(emptyPatch.IsSuccess);
        Assert.Equal("VALIDATION_ERROR", emptyPatch.Error!.Code);

        var toggled = await service.UpdateGameAsync(gameId, new UpdateGameRequest(null, false), "trace-5", CancellationToken.None);
        Assert.True(toggled.IsSuccess);
        Assert.False(toggled.Value!.IsActive);
    }

    [Fact]
    public async Task SupportService_ResolveDispute_NormalizesDecisionAndForwardsLockedContract() {
        await using var db = CreateUnconnectedDbContext();
        var tradeId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        InternalResolveDisputeRequest? captured = null;

        var marketClient = new StubMarketplaceInternalClient {
            OnResolveDispute = (id, req) => {
                captured = req;
                return new InternalCallResult<TradeDto>(
                    InternalCallOutcome.Success,
                    CreateSampleTrade(id, "ReversingItem")
                );
            }
        };

        var service = new SupportService(
            db,
            marketClient,
            new StubWalletInternalClient(),
            new StubInventoryInternalClient(),
            new StubAuthInternalClient()
        );

        var badDecision = await service.ResolveDisputeAsync(
            tradeId,
            actorId,
            null,
            new ResolveDisputeRequest("Cancel", "Invalid action"),
            "trace-1",
            CancellationToken.None
        );
        Assert.False(badDecision.IsSuccess);
        Assert.Equal("VALIDATION_ERROR", badDecision.Error!.Code);

        var resolved = await service.ResolveDisputeAsync(
            tradeId,
            actorId,
            null,
            new ResolveDisputeRequest("refund", "Item metadata did not match listing"),
            "trace-2",
            CancellationToken.None
        );

        Assert.True(resolved.IsSuccess);
        Assert.NotNull(captured);
        Assert.Equal("Refund", captured!.Decision);
        Assert.Equal(actorId, captured.ActorId);
        Assert.NotEqual(Guid.Empty, captured.OperationId);
        Assert.Equal("Item metadata did not match listing", captured.Reason);
    }

    [Theory]
    [InlineData("AwaitingConfirmation")]
    [InlineData("Disputed")]
    public async Task SupportService_SearchTrades_AcceptsEscrowStatuses(string escrowStatus) {
        await using var db = CreateUnconnectedDbContext();
        string? capturedStatus = null;

        var marketClient = new StubMarketplaceInternalClient {
            OnSearchTrades = (_, status) => {
                capturedStatus = status;
                return new InternalCallResult<TradePageDto>(
                    InternalCallOutcome.Success,
                    new TradePageDto([], 1, 20, 0)
                );
            }
        };

        var service = new SupportService(
            db,
            marketClient,
            new StubWalletInternalClient(),
            new StubInventoryInternalClient(),
            new StubAuthInternalClient()
        );

        var result = await service.SearchTradesAsync(Guid.NewGuid(), escrowStatus, 1, 20, null, null, "trace-1", CancellationToken.None);
        Assert.True(result.IsSuccess);
        Assert.Equal(escrowStatus, capturedStatus);
    }

    [Fact]
    public async Task SupportService_GetTradeTrace_AggregatesReceiptsAcrossServices() {
        await using var db = CreateUnconnectedDbContext();
        var tradeId = Guid.NewGuid();
        var gameId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var sellerId = Guid.NewGuid();
        var buyerId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var transferReceipt = new TransferReceipt(Guid.NewGuid(), tradeId, gameId, itemId, sellerId, buyerId, 1, now, "sig-transfer");
        var settlementReceipt = new SettlementReceipt(tradeId, buyerId, sellerId, 1000, 50, 950, [Guid.NewGuid()], now, "sig-settlement");

        var marketClient = new StubMarketplaceInternalClient {
            OnGetTradeTrace = id => new InternalCallResult<MarketTradeTraceDto>(
                InternalCallOutcome.Success,
                new MarketTradeTraceDto(CreateSampleTrade(id, "Completed"), Guid.NewGuid(), [], transferReceipt, settlementReceipt)
            )
        };

        var walletClient = new StubWalletInternalClient {
            OnGetTradeTrace = id => new InternalCallResult<WalletTradeTraceDto>(
                InternalCallOutcome.Success,
                new WalletTradeTraceDto(id, null, "Settled", [], settlementReceipt)
            )
        };

        var inventoryClient = new StubInventoryInternalClient {
            OnGetTradeTrace = id => new InternalCallResult<ItemTransferTraceDto>(
                InternalCallOutcome.Success,
                new ItemTransferTraceDto(id, itemId, sellerId, buyerId, 1, "Finalized", now, transferReceipt.TransferId, gameId, now, transferReceipt.Signature, transferReceipt)
            )
        };

        var service = new SupportService(db, marketClient, walletClient, inventoryClient, new StubAuthInternalClient());
        var result = await service.GetTradeTraceAsync(tradeId, "trace-1", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value!.Partial);
        Assert.Equal("sig-transfer", result.Value.Marketplace.TransferReceipt?.Signature);
        Assert.Equal("sig-settlement", result.Value.Wallet?.SettlementReceipt?.Signature);
        Assert.Equal("sig-transfer", result.Value.Inventory?.Receipt?.Signature);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(5001)]
    public async Task PlatformFeeService_UpdateConfig_RejectsOutOfRangeBasisPoints(int invalidBps) {
        await using var db = CreateUnconnectedDbContext();
        var service = new PlatformFeeService(
            db,
            new StubPlatformFeeCache(),
            Options.Create(new EconomyOptions { DefaultFeeBasisPoints = 500 }),
            NullLogger<PlatformFeeService>.Instance
        );

        var result = await service.UpdateConfigAsync(
            Guid.NewGuid(),
            null,
            new UpdatePlatformFeeRequest(invalidBps, "Test update"),
            CancellationToken.None
        );

        Assert.False(result.IsSuccess);
        Assert.Equal("VALIDATION_ERROR", result.Error!.Code);
    }

    [Fact]
    public async Task MarketAnalyticsService_Validation_RejectsEmptyGameIdAndOversizedRange() {
        await using var db = CreateUnconnectedDbContext();
        var service = new MarketAnalyticsService(
            db,
            new StubAnalyticsCache(),
            new StubWalletInternalClient(),
            new StubMarketplaceInternalClient(),
            Options.Create(new AnalyticsOptions { TimeZoneId = "Asia/Ho_Chi_Minh" }),
            NullLogger<MarketAnalyticsService>.Instance
        );

        var overview = await service.GetOverviewAsync(null, Guid.Empty, "trace-1", CancellationToken.None);
        Assert.False(overview.IsSuccess);
        Assert.Equal("VALIDATION_ERROR", overview.Error!.Code);

        var history = await service.GetHistoryAsync(
            Guid.NewGuid(),
            null,
            new DateOnly(2026, 10, 1),
            new DateOnly(2026, 12, 1),
            1,
            20,
            CancellationToken.None
        );
        Assert.False(history.IsSuccess);
        Assert.Equal("VALIDATION_ERROR", history.Error!.Code);
    }

    private static TradeDto CreateSampleTrade(Guid tradeId, string status) {
        var now = DateTimeOffset.UtcNow;
        return new TradeDto(
            tradeId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            1000,
            1000,
            50,
            950,
            status,
            null,
            false,
            now,
            now,
            null
        );
    }

    private sealed class StubPlatformFeeCache : IPlatformFeeCache {
        public Task<PlatformFeeSnapshot?> GetAsync(CancellationToken cancellationToken) => Task.FromResult<PlatformFeeSnapshot?>(null);
        public Task SetAsync(PlatformFeeSnapshot snapshot, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class StubAnalyticsCache : IAnalyticsCache {
        public Task<MarketStatisticDto?> GetAsync(DateOnly day, Guid gameId, Guid templateId, CancellationToken cancellationToken) =>
            Task.FromResult<MarketStatisticDto?>(null);
        public Task SetAsync(MarketStatisticDto statistic, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class StubAuthInternalClient : IAuthInternalClient {
        public Task<InternalCallResult<AccessStatusDto>> UpdateUserStatusAsync(
            Guid userId,
            InternalModerationRequest request,
            string correlationId,
            CancellationToken cancellationToken
        ) => Task.FromResult(new InternalCallResult<AccessStatusDto>(InternalCallOutcome.Unavailable));
    }

    private sealed class StubWalletInternalClient : IWalletInternalClient {
        public Func<Guid, InternalCallResult<WalletTradeTraceDto>>? OnGetTradeTrace { get; set; }

        public Task<InternalCallResult<WalletSupplyDto>> GetSupplyAsync(string correlationId, CancellationToken cancellationToken) =>
            Task.FromResult(new InternalCallResult<WalletSupplyDto>(InternalCallOutcome.Unavailable));

        public Task<InternalCallResult<WalletTradeTraceDto>> GetTradeTraceAsync(Guid tradeId, string correlationId, CancellationToken cancellationToken) =>
            Task.FromResult(OnGetTradeTrace?.Invoke(tradeId) ?? new InternalCallResult<WalletTradeTraceDto>(InternalCallOutcome.Unavailable));
    }

    private sealed class StubInventoryInternalClient : IInventoryInternalClient {
        public Func<Guid, InternalCallResult<ItemTransferTraceDto>>? OnGetTradeTrace { get; set; }
        public Func<CreateGameRequest, InternalCallResult<GameDto>>? OnCreateGame { get; set; }
        public Func<Guid, UpdateGameRequest, InternalCallResult<GameDto>>? OnUpdateGame { get; set; }

        public Task<InternalCallResult<ItemTransferTraceDto>> GetTradeTransferTraceAsync(Guid tradeId, string correlationId, CancellationToken cancellationToken) =>
            Task.FromResult(OnGetTradeTrace?.Invoke(tradeId) ?? new InternalCallResult<ItemTransferTraceDto>(InternalCallOutcome.Unavailable));

        public Task<InternalCallResult<IReadOnlyList<GameDto>>> GetGamesAsync(bool activeOnly, string correlationId, CancellationToken cancellationToken) =>
            Task.FromResult(new InternalCallResult<IReadOnlyList<GameDto>>(InternalCallOutcome.Success, Array.Empty<GameDto>()));

        public Task<InternalCallResult<GameDto>> CreateGameAsync(CreateGameRequest request, string correlationId, CancellationToken cancellationToken) =>
            Task.FromResult(OnCreateGame?.Invoke(request) ?? new InternalCallResult<GameDto>(InternalCallOutcome.Unavailable));

        public Task<InternalCallResult<GameDto>> UpdateGameAsync(Guid gameId, UpdateGameRequest request, string correlationId, CancellationToken cancellationToken) =>
            Task.FromResult(OnUpdateGame?.Invoke(gameId, request) ?? new InternalCallResult<GameDto>(InternalCallOutcome.Unavailable));
    }

    private sealed class StubMarketplaceInternalClient : IMarketplaceInternalClient {
        public Func<Guid, InternalCallResult<MarketTradeTraceDto>>? OnGetTradeTrace { get; set; }
        public Func<Guid, string?, InternalCallResult<TradePageDto>>? OnSearchTrades { get; set; }
        public Func<Guid, InternalResolveDisputeRequest, InternalCallResult<TradeDto>>? OnResolveDispute { get; set; }

        public Task<InternalCallResult<MarketListingStatsDto>> GetStatsAsync(string correlationId, CancellationToken cancellationToken) =>
            Task.FromResult(new InternalCallResult<MarketListingStatsDto>(InternalCallOutcome.Unavailable));

        public Task<InternalCallResult<MarketTradeTraceDto>> GetTradeTraceAsync(Guid tradeId, string correlationId, CancellationToken cancellationToken) =>
            Task.FromResult(OnGetTradeTrace?.Invoke(tradeId) ?? new InternalCallResult<MarketTradeTraceDto>(InternalCallOutcome.Unavailable));

        public Task<InternalCallResult<TradePageDto>> SearchTradesAsync(
            Guid userId,
            string? status,
            int page,
            int pageSize,
            DateTimeOffset? from,
            DateTimeOffset? to,
            string correlationId,
            CancellationToken cancellationToken
        ) => Task.FromResult(OnSearchTrades?.Invoke(userId, status) ?? new InternalCallResult<TradePageDto>(InternalCallOutcome.Unavailable));

        public Task<InternalCallResult<TradePageDto>> GetDisputesAsync(int page, int pageSize, string correlationId, CancellationToken cancellationToken) =>
            Task.FromResult(new InternalCallResult<TradePageDto>(InternalCallOutcome.Success, new TradePageDto([], page, pageSize, 0)));

        public Task<InternalCallResult<TradeDto>> ResolveDisputeAsync(
            Guid tradeId,
            InternalResolveDisputeRequest request,
            string correlationId,
            CancellationToken cancellationToken
        ) => Task.FromResult(OnResolveDispute?.Invoke(tradeId, request) ?? new InternalCallResult<TradeDto>(InternalCallOutcome.Unavailable));
    }
}
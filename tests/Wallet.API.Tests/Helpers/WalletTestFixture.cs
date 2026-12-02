using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Wallet.API.Application.Services;
using Wallet.API.Infrastructure.Options;
using Wallet.API.Infrastructure.Persistence;
using Wallet.API.Infrastructure.Security;

namespace Wallet.API.Tests.Helpers;

public sealed class WalletTestFixture : IAsyncDisposable {
    private readonly SqliteConnection _connection;
    private readonly ISettlementReceiptSigner _receiptSigner;

    public WalletTestFixture() {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _receiptSigner = new SettlementReceiptSigner(
            Options.Create(new ReceiptSigningOptions {
                Secret = "TestWalletReceiptSigningSecret_AtLeast32Bytes!"
            })
        );

        using var db = CreateDbContext();
        db.Database.EnsureCreated();
    }

    public WalletDbContext CreateDbContext() {
        var options = new DbContextOptionsBuilder<WalletDbContext>()
            .UseSqlite(_connection)
            .Options;

        return new WalletDbContext(options);
    }

    public WalletSagaService CreateSagaService(WalletDbContext dbContext) {
        return new WalletSagaService(dbContext, _receiptSigner);
    }

    public WalletQueryService CreateQueryService(WalletDbContext dbContext) {
        return new WalletQueryService(
            dbContext,
            Options.Create(new TopUpPackagesOptions()),
            _receiptSigner
        );
    }

    public TopUpSettlementService CreateTopUpSettlementService(WalletDbContext dbContext) {
        return new TopUpSettlementService(dbContext, NullLogger<TopUpSettlementService>.Instance);
    }

    public async ValueTask DisposeAsync() {
        await _connection.DisposeAsync();
    }
}
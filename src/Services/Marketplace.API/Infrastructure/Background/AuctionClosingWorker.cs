using Marketplace.API.Application.Interfaces;
using Marketplace.API.Application.Options;
using Microsoft.Extensions.Options;

namespace Marketplace.API.Infrastructure.Background;

public sealed class AuctionClosingWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly EconomyOptions _options;
    private readonly ILogger<AuctionClosingWorker> _logger;

    public AuctionClosingWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<EconomyOptions> options,
        ILogger<AuctionClosingWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(2, _options.AuctionPollIntervalSeconds));
        using var timer = new PeriodicTimer(interval);

        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var closingService = scope.ServiceProvider.GetRequiredService<IAuctionClosingService>();
                var closed = await closingService.CloseExpiredAuctionsAsync(stoppingToken);
                if (closed > 0)
                    _logger.LogInformation("Closed {Count} expired auction(s).", closed);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while closing expired auctions.");
            }
        }
    }
}
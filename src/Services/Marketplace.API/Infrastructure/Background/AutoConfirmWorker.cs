using Marketplace.API.Application.Interfaces;
using Marketplace.API.Application.Options;
using Microsoft.Extensions.Options;

namespace Marketplace.API.Infrastructure.Background;

public sealed class AutoConfirmWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly EconomyOptions _options;
    private readonly ILogger<AutoConfirmWorker> _logger;

    public AutoConfirmWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<EconomyOptions> options,
        ILogger<AutoConfirmWorker> logger)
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
                var escrowService = scope.ServiceProvider.GetRequiredService<ITradeEscrowService>();
                var confirmed = await escrowService.AutoConfirmExpiredTradesAsync(stoppingToken);
                if (confirmed > 0)
                    _logger.LogInformation("Auto-confirmed {Count} trade(s) after confirmation window expired.", confirmed);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while auto-confirming expired trades.");
            }
        }
    }
}
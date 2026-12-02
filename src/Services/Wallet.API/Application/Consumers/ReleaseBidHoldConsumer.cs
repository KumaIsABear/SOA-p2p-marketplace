using Marketplace.Contracts.V1;
using MassTransit;
using Wallet.API.Application.Services;

namespace Wallet.API.Application.Consumers;

public sealed class ReleaseBidHoldConsumer : IConsumer<ReleaseBidHoldCommand>
{
    private readonly IWalletSagaService _walletSagaService;

    public ReleaseBidHoldConsumer(IWalletSagaService walletSagaService)
    {
        _walletSagaService = walletSagaService;
    }

    public Task Consume(ConsumeContext<ReleaseBidHoldCommand> context)
    {
        return _walletSagaService.ReleaseBidHoldAsync(context.Message, context.CancellationToken);
    }
}
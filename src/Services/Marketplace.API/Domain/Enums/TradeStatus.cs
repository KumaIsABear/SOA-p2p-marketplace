namespace Marketplace.API.Domain.Enums;

public enum TradeStatus
{
    HoldingFunds,
    Transferring,
    AwaitingConfirmation,
    Disputed,
    Settling,
    Finalizing,
    ReversingItem,
    ReleasingFunds,
    Completed,
    Failed
}
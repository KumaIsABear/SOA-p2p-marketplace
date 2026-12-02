using Marketplace.API.Application.DTOs;
using Marketplace.Contracts.V1;

namespace Marketplace.API.Application.Interfaces;

public interface IWalletClient
{
    Task<WalletBidHoldCallResult> HoldBidFundsAsync(HoldBidFundsRequestDto request, CancellationToken ct);
    Task<WalletBidHoldCallResult> AttachBidHoldToTradeAsync(Guid bidId, AttachBidHoldToTradeRequestDto request, CancellationToken ct);
    Task<WalletTradeTraceDto?> GetTradeTraceAsync(Guid tradeId, CancellationToken ct);
    Task<WalletReceiptVerificationResponseDto?> VerifySettlementReceiptAsync(SettlementReceipt receipt, CancellationToken ct);
}
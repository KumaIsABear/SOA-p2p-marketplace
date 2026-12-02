using Marketplace.API.Application.DTOs;

namespace Marketplace.API.Application.Interfaces;

public interface ITradeEscrowService
{
    Task<TradeDto> ConfirmTradeAsync(Guid buyerId, Guid tradeId, CancellationToken ct);
    Task<TradeDto> DisputeTradeAsync(Guid buyerId, Guid tradeId, DisputeTradeRequest request, CancellationToken ct);
    Task<TradeReceiptDto> GetReceiptAsync(Guid requesterId, bool isStaff, Guid tradeId, CancellationToken ct);
    Task<ReceiptVerificationDto> VerifyReceiptAsync(Guid requesterId, bool isStaff, Guid tradeId, CancellationToken ct);
    Task<int> AutoConfirmExpiredTradesAsync(CancellationToken ct);
}
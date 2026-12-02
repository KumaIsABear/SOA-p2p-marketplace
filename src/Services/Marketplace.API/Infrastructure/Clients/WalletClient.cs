using System.Text.Json;
using Marketplace.API.Application.Common;
using Marketplace.API.Application.DTOs;
using Marketplace.API.Application.Interfaces;
using Marketplace.Contracts.V1;

namespace Marketplace.API.Infrastructure.Clients;

public sealed class WalletClient : IWalletClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly ILogger<WalletClient> _logger;

    public WalletClient(HttpClient http, ILogger<WalletClient> logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task<WalletBidHoldCallResult> HoldBidFundsAsync(HoldBidFundsRequestDto request, CancellationToken ct)
    {
        try
        {
            using var response = await _http.PostAsJsonAsync("/internal/v1/wallet/bids/hold", request, JsonOptions, ct);

            if (response.IsSuccessStatusCode)
            {
                var data = await response.Content.ReadFromJsonAsync<BidHoldResponseDto>(JsonOptions, ct);
                return data is not null
                    ? new WalletBidHoldCallResult(WalletCallOutcomeType.Succeeded, Data: data)
                    : new WalletBidHoldCallResult(WalletCallOutcomeType.UnknownFailure);
            }

            if ((int)response.StatusCode is >= 400 and < 500)
            {
                var problem = await TryReadProblemAsync(response, ct);
                return new WalletBidHoldCallResult(
                    WalletCallOutcomeType.BusinessRejected,
                    StatusCode: (int)response.StatusCode,
                    ErrorCode: problem?.Code ?? MarketplaceErrorCodes.InsufficientBalance,
                    ErrorDetail: problem?.Detail ?? "Wallet rejected the bid hold request."
                );
            }

            return new WalletBidHoldCallResult(WalletCallOutcomeType.UnknownFailure);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Wallet bid hold failed for listing {ListingId}, bid {BidId}.", request.ListingId, request.BidId);
            return new WalletBidHoldCallResult(WalletCallOutcomeType.UnknownFailure);
        }
    }

    public async Task<WalletBidHoldCallResult> AttachBidHoldToTradeAsync(Guid bidId, AttachBidHoldToTradeRequestDto request, CancellationToken ct)
    {
        try
        {
            using var response = await _http.PostAsJsonAsync($"/internal/v1/wallet/bids/{bidId:D}/attach-trade", request, JsonOptions, ct);

            if (response.IsSuccessStatusCode)
            {
                var data = await response.Content.ReadFromJsonAsync<BidHoldResponseDto>(JsonOptions, ct);
                return data is not null
                    ? new WalletBidHoldCallResult(WalletCallOutcomeType.Succeeded, Data: data)
                    : new WalletBidHoldCallResult(WalletCallOutcomeType.UnknownFailure);
            }

            if ((int)response.StatusCode is >= 400 and < 500)
            {
                var problem = await TryReadProblemAsync(response, ct);
                return new WalletBidHoldCallResult(
                    WalletCallOutcomeType.BusinessRejected,
                    StatusCode: (int)response.StatusCode,
                    ErrorCode: problem?.Code ?? MarketplaceErrorCodes.TradeFailed,
                    ErrorDetail: problem?.Detail ?? "Wallet rejected attaching bid hold to trade."
                );
            }

            return new WalletBidHoldCallResult(WalletCallOutcomeType.UnknownFailure);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Wallet attach bid hold failed for bid {BidId}, trade {TradeId}.", bidId, request.TradeId);
            return new WalletBidHoldCallResult(WalletCallOutcomeType.UnknownFailure);
        }
    }

    public async Task<WalletTradeTraceDto?> GetTradeTraceAsync(Guid tradeId, CancellationToken ct)
    {
        try
        {
            using var response = await _http.GetAsync($"/internal/v1/wallet/trades/{tradeId}/trace", ct);

            if (!response.IsSuccessStatusCode)
                return null;

            return await response.Content.ReadFromJsonAsync<WalletTradeTraceDto>(JsonOptions, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "WAL-I01 trade trace query failed for trade {TradeId}.", tradeId);
            return null;
        }
    }

    public async Task<WalletReceiptVerificationResponseDto?> VerifySettlementReceiptAsync(SettlementReceipt receipt, CancellationToken ct)
    {
        try
        {
            using var response = await _http.PostAsJsonAsync("/internal/v1/wallet/receipts/verify", receipt, JsonOptions, ct);

            if (!response.IsSuccessStatusCode)
                return null;

            return await response.Content.ReadFromJsonAsync<WalletReceiptVerificationResponseDto>(JsonOptions, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Wallet receipt verification failed for trade {TradeId}.", receipt.TradeId);
            return null;
        }
    }

    private static async Task<ApiProblemDetails?> TryReadProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<ApiProblemDetails>(JsonOptions, ct);
        }
        catch
        {
            return null;
        }
    }
}
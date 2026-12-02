using System.Security.Cryptography;
using System.Text;
using Marketplace.Contracts.V1;
using Microsoft.Extensions.Options;
using Wallet.API.Infrastructure.Options;

namespace Wallet.API.Infrastructure.Security;

public interface ISettlementReceiptSigner
{
    SettlementReceipt CreateSignedReceipt(
        Guid tradeId,
        Guid buyerId,
        Guid sellerId,
        long grossGem,
        long feeGem,
        long sellerNetGem,
        IReadOnlyList<Guid> ledgerEntryIds,
        DateTimeOffset settledAt);

    bool VerifySignature(SettlementReceipt receipt);
}

public sealed class SettlementReceiptSigner : ISettlementReceiptSigner
{
    private readonly byte[] _secretBytes;

    public SettlementReceiptSigner(IOptions<ReceiptSigningOptions> options)
    {
        var secret = options.Value.Secret;
        if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 16)
        {
            throw new InvalidOperationException("ReceiptSigning:Secret must be configured with at least 16 bytes.");
        }

        _secretBytes = Encoding.UTF8.GetBytes(secret);
    }

    public SettlementReceipt CreateSignedReceipt(
        Guid tradeId,
        Guid buyerId,
        Guid sellerId,
        long grossGem,
        long feeGem,
        long sellerNetGem,
        IReadOnlyList<Guid> ledgerEntryIds,
        DateTimeOffset settledAt)
    {
        var utcSettledAt = settledAt.ToUniversalTime();
        var ids = ledgerEntryIds.ToArray();
        var signature = ComputeSignature(
            tradeId,
            buyerId,
            sellerId,
            grossGem,
            feeGem,
            sellerNetGem,
            ids,
            utcSettledAt);

        return new SettlementReceipt(
            tradeId,
            buyerId,
            sellerId,
            grossGem,
            feeGem,
            sellerNetGem,
            ids,
            utcSettledAt,
            signature);
    }

    public bool VerifySignature(SettlementReceipt receipt)
    {
        if (receipt.LedgerEntryIds is null || receipt.LedgerEntryIds.Count == 0 || string.IsNullOrWhiteSpace(receipt.Signature))
        {
            return false;
        }

        var expected = ComputeSignature(
            receipt.TradeId,
            receipt.BuyerId,
            receipt.SellerId,
            receipt.GrossGem,
            receipt.FeeGem,
            receipt.SellerNetGem,
            receipt.LedgerEntryIds,
            receipt.SettledAt.ToUniversalTime());

        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var actualBytes = Encoding.UTF8.GetBytes(receipt.Signature.Trim().ToLowerInvariant());

        return expectedBytes.Length == actualBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }

    private string ComputeSignature(
        Guid tradeId,
        Guid buyerId,
        Guid sellerId,
        long grossGem,
        long feeGem,
        long sellerNetGem,
        IReadOnlyList<Guid> ledgerEntryIds,
        DateTimeOffset utcSettledAt)
    {
        var entries = string.Join(",", ledgerEntryIds.Select(id => id.ToString("D")));
        var canonical = $"v1|settlement|{tradeId:D}|{buyerId:D}|{sellerId:D}|{grossGem}|{feeGem}|{sellerNetGem}|{entries}|{utcSettledAt.ToUnixTimeMilliseconds()}";
        using var hmac = new HMACSHA256(_secretBytes);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
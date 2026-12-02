using System.Security.Cryptography;
using System.Text;
using Inventory.API.Infrastructure.Options;
using Marketplace.Contracts.V1;
using Microsoft.Extensions.Options;

namespace Inventory.API.Infrastructure.Security;

public interface ITransferReceiptSigner
{
    TransferReceipt CreateSignedReceipt(
        Guid transferId,
        Guid tradeId,
        Guid gameId,
        Guid itemId,
        Guid sellerId,
        Guid buyerId,
        int quantity,
        DateTimeOffset deliveredAt);

    bool VerifySignature(TransferReceipt receipt);
}

public sealed class TransferReceiptSigner : ITransferReceiptSigner
{
    private readonly byte[] _secretBytes;

    public TransferReceiptSigner(IOptions<ReceiptSigningOptions> options)
    {
        var secret = options.Value.Secret;
        if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 16)
        {
            throw new InvalidOperationException("ReceiptSigning:Secret must be configured with at least 16 bytes.");
        }

        _secretBytes = Encoding.UTF8.GetBytes(secret);
    }

    public TransferReceipt CreateSignedReceipt(
        Guid transferId,
        Guid tradeId,
        Guid gameId,
        Guid itemId,
        Guid sellerId,
        Guid buyerId,
        int quantity,
        DateTimeOffset deliveredAt)
    {
        var utcDeliveredAt = deliveredAt.ToUniversalTime();
        var signature = ComputeSignature(
            transferId,
            tradeId,
            gameId,
            itemId,
            sellerId,
            buyerId,
            quantity,
            utcDeliveredAt);

        return new TransferReceipt(
            transferId,
            tradeId,
            gameId,
            itemId,
            sellerId,
            buyerId,
            quantity,
            utcDeliveredAt,
            signature);
    }

    public bool VerifySignature(TransferReceipt receipt)
    {
        if (string.IsNullOrWhiteSpace(receipt.Signature))
        {
            return false;
        }

        var expected = ComputeSignature(
            receipt.TransferId,
            receipt.TradeId,
            receipt.GameId,
            receipt.ItemId,
            receipt.SellerId,
            receipt.BuyerId,
            receipt.Quantity,
            receipt.DeliveredAt.ToUniversalTime());

        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var actualBytes = Encoding.UTF8.GetBytes(receipt.Signature.Trim().ToLowerInvariant());

        return expectedBytes.Length == actualBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }

    private string ComputeSignature(
        Guid transferId,
        Guid tradeId,
        Guid gameId,
        Guid itemId,
        Guid sellerId,
        Guid buyerId,
        int quantity,
        DateTimeOffset utcDeliveredAt)
    {
        var canonical = $"v1|transfer|{transferId:D}|{tradeId:D}|{gameId:D}|{itemId:D}|{sellerId:D}|{buyerId:D}|{quantity}|{utcDeliveredAt.ToUnixTimeMilliseconds()}";
        using var hmac = new HMACSHA256(_secretBytes);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
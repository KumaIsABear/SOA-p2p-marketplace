SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;

BEGIN TRAN;

DECLARE @Seeds TABLE (
    EntryId UNIQUEIDENTIFIER NOT NULL,
    UserId UNIQUEIDENTIFIER NOT NULL,
    OperationKey NVARCHAR(128) NOT NULL,
    Amount BIGINT NOT NULL
);

INSERT INTO @Seeds (EntryId, UserId, OperationKey, Amount)
VALUES
    ('20000000-0000-4000-8000-000000000003', '10000000-0000-4000-8000-000000000003', N'seed-wallet-seller-2500', 2500),
    ('20000000-0000-4000-8000-000000000004', '10000000-0000-4000-8000-000000000004', N'seed-wallet-buyer-2500', 2500),
    ('20000000-0000-4000-8000-000000000005', '10000000-0000-4000-8000-000000000005', N'seed-wallet-buyerfull-2500', 2500);

-- 1. Tạo ví nếu chưa tồn tại
INSERT INTO dbo.Wallets (UserId, TotalBalance, HoldBalance, Version)
SELECT s.UserId, 0, 0, 1
FROM @Seeds s
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.Wallets w WHERE w.UserId = s.UserId
);

-- 2. Cộng 2.500 Gem cho các tài khoản chưa được seed (Idempotent theo OperationKey)
UPDATE w
SET w.TotalBalance = w.TotalBalance + s.Amount,
    w.Version = w.Version + 1
FROM dbo.Wallets w
INNER JOIN @Seeds s ON s.UserId = w.UserId
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.WalletTransactions t WHERE t.OperationKey = s.OperationKey
);

-- 3. Ghi bút toán TopUp tương ứng vào sổ cái để khớp số dư và tổng cung GM
INSERT INTO dbo.WalletTransactions (
    EntryId, UserId, OperationKey, TradeId, TopUpId,
    TotalDelta, HoldDelta, FeeGem, Type, CreatedAt
)
SELECT
    s.EntryId, s.UserId, s.OperationKey, NULL, NULL,
    s.Amount, 0, NULL, N'TopUp', SYSDATETIMEOFFSET()
FROM @Seeds s
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.WalletTransactions t WHERE t.OperationKey = s.OperationKey
);

COMMIT TRAN;

SELECT UserId, TotalBalance, HoldBalance, (TotalBalance - HoldBalance) AS AvailableBalance, Version
FROM dbo.Wallets
ORDER BY UserId;
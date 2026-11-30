# Wallet, Inventory, Live SQL Indexes & DP-02 Execution Summary

> Redacted evidence report aligned 1:1 with `docs/05-Testing/Test-Execution-Register.csv`. No raw JWTs, passwords, service keys, ZaloPay keys, or payment URLs are recorded.

## 1. Run Metadata

| Field | Value |
|---|---|
| Date (UTC) | `2026-11-30 08:04:28 UTC` |
| Executor | Ha Du Tuan (TV 2: Wallet / ZaloPay / Inventory) |
| Git Commit | `e562c1d` |
| Gateway Target | `http://127.0.0.1:8081` |
| ngrok Public Audit | Verified via redacted HTTPS tunnel |
| Summary Counts | Pass: **11** / Fail: **0** / Skipped: **0** |

## 2. Scenario Results (Aligned 1:1 with `Test-Execution-Register.csv`)

| Scenario | Title | Status | Notes |
|---|---|---|---|
| `SQL-IDX` | Live SQL Server Index Audit (WalletDb & InventoryDb) | **Pass** | 18/18 expected indexes checked on live sqlserver container |
| `IN-01` | Inventory View, Seeder Grant, Template/Capacity & Idempotency | **Pass** | Verified INV-01, INV-I01 201+Location, replay/conflict, 404 TEMPLATE_NOT_FOUND, 409 INVENTORY_FULL, caller RBAC |
| `IN-02` | Inventory Lock, Non-Tradable Guard, Unlock Tombstone & Trace | **Pass** | Verified INV-I02..I06 including non-tradable rejection, mismatch guard, and released lock tombstone |
| `WA-01` | Wallet Balance, Ledger, Packages, 404 Package & Internal Supply/Trace | **Pass** | Verified WAL-01..03, 404 PACKAGE_NOT_FOUND, and WAL-I01..I02 |
| `WA-02` | Create Top-Up Order (201 Pending), Idempotency Replay/Conflict & Ownership | **Pass** | Verified 201 Pending + URL/Location, replay/conflict 409, cross-user 404, zero premature credit |
| `WA-04` | ZaloPay Callback MAC Verification, Type & Discrepancy Guard | **Pass** | Verified Key2 MAC (-1), type guard (-1), signed discrepancy (0), malformed JSON (400) |
| `WA-03` | ZaloPay Live Sandbox Payment & Callback Settlement | **Pass** | Paid via real Sandbox + callback; balance delta +100 Gem |
| `WA-05` | Callback Idempotency & Duplicate/Conflict Protection | **Pass** | Verified return_code=2 on exact replay, return_code=0 on conflicting zp_trans_id, zero double-credit |
| `DP-02` | Public ngrok Boundary Audit (Gateway TechnicalEndpointGuard) | **Pass** | 7 blocked paths returned 404 ROUTE_NOT_FOUND; public APIs & anonymous ZaloPay callback reachable |
| `WA-07` | Callback Transient Fault & Retry Atomicity (P1) | **Pass** | SQL outage -> callback returned 200 return_code=0 with zero partial commit; recovery retry committed once (+100 Gem, Paid) |
| `WA-06` | ZaloPay Missed-Callback Reconciliation (/v2/query) | **Pass** | Settled by PaymentReconciliationWorker; delta=+100 Gem |

## 3. Live SQL Index Verification (`WalletDb` & `InventoryDb`)

| Database | Table | Index | Unique | Key Columns | Filter | Result |
|---|---|---|---|---|---|---|
| `WalletDb` | `FundHolds` | `IX_FundHolds_BuyerId` | False | `BuyerId ASC` | - | **Pass** |
| `WalletDb` | `HttpIdempotencyRecords` | `UX_HttpIdempotencyRecords_ScopeKey` | True | `ActorId ASC, Operation ASC, ResourceScope ASC, IdempotencyKey ASC` | - | **Pass** |
| `WalletDb` | `TopUpOrders` | `UX_TopUpOrders_AppTransId` | True | `AppTransId ASC` | - | **Pass** |
| `WalletDb` | `TopUpOrders` | `UX_TopUpOrders_ProviderTxnId` | True | `ProviderTxnId ASC` | `([ProviderTxnId] IS NOT NULL)` | **Pass** |
| `WalletDb` | `TopUpOrders` | `IX_TopUpOrders_UserId_CreatedAt` | False | `UserId ASC, CreatedAt DESC` | - | **Pass** |
| `WalletDb` | `TopUpOrders` | `IX_TopUpOrders_Status_CreatedAt` | False | `Status ASC, CreatedAt ASC` | - | **Pass** |
| `WalletDb` | `WalletTransactions` | `UX_WalletTransactions_OperationKey` | True | `OperationKey ASC` | - | **Pass** |
| `WalletDb` | `WalletTransactions` | `IX_WalletTransactions_UserId_CreatedAt_EntryId` | False | `UserId ASC, CreatedAt DESC, EntryId DESC` | - | **Pass** |
| `WalletDb` | `WalletTransactions` | `IX_WalletTransactions_TradeId` | False | `TradeId ASC` | - | **Pass** |
| `WalletDb` | `WalletTransactions` | `IX_WalletTransactions_TopUpId` | False | `TopUpId ASC` | - | **Pass** |
| `WalletDb` | `WalletOperationRejections` | `IX_WalletOperationRejections_TradeId` | False | `TradeId ASC` | - | **Pass** |
| `InventoryDb` | `HttpIdempotencyRecords` | `UX_HttpIdempotencyRecords_ScopeKey` | True | `ActorId ASC, Operation ASC, ResourceScope ASC, IdempotencyKey ASC` | - | **Pass** |
| `InventoryDb` | `InventoryItems` | `IX_InventoryItems_OwnerId` | False | `OwnerId ASC` | - | **Pass** |
| `InventoryDb` | `InventoryItems` | `IX_InventoryItems_ListingId` | False | `ListingId ASC` | - | **Pass** |
| `InventoryDb` | `InventoryItems` | `IX_InventoryItems_TradeId` | False | `TradeId ASC` | - | **Pass** |
| `InventoryDb` | `ItemLocks` | `IX_ItemLocks_ItemId` | False | `ItemId ASC` | - | **Pass** |
| `InventoryDb` | `ItemTransfers` | `IX_ItemTransfers_ItemId` | False | `ItemId ASC` | - | **Pass** |
| `InventoryDb` | `InventoryOperationRejections` | `IX_InventoryOperationRejections_TradeId` | False | `TradeId ASC` | - | **Pass** |

## 4. Detailed Check Log (Redacted)

| Scenario | Check | Result | Observed |
|---|---|---|---|
| `SQL-IDX` | WalletDb.FundHolds.IX_FundHolds_BuyerId | **PASS** | Unique=False, Cols=(BuyerId ASC), Filter= |
| `SQL-IDX` | WalletDb.HttpIdempotencyRecords.UX_HttpIdempotencyRecords_ScopeKey | **PASS** | Unique=True, Cols=(ActorId ASC, Operation ASC, ResourceScope ASC, IdempotencyKey ASC), Filter= |
| `SQL-IDX` | WalletDb.TopUpOrders.UX_TopUpOrders_AppTransId | **PASS** | Unique=True, Cols=(AppTransId ASC), Filter= |
| `SQL-IDX` | WalletDb.TopUpOrders.UX_TopUpOrders_ProviderTxnId | **PASS** | Unique=True, Cols=(ProviderTxnId ASC), Filter=([ProviderTxnId] IS NOT NULL) |
| `SQL-IDX` | WalletDb.TopUpOrders.IX_TopUpOrders_UserId_CreatedAt | **PASS** | Unique=False, Cols=(UserId ASC, CreatedAt DESC), Filter= |
| `SQL-IDX` | WalletDb.TopUpOrders.IX_TopUpOrders_Status_CreatedAt | **PASS** | Unique=False, Cols=(Status ASC, CreatedAt ASC), Filter= |
| `SQL-IDX` | WalletDb.WalletTransactions.UX_WalletTransactions_OperationKey | **PASS** | Unique=True, Cols=(OperationKey ASC), Filter= |
| `SQL-IDX` | WalletDb.WalletTransactions.IX_WalletTransactions_UserId_CreatedAt_EntryId | **PASS** | Unique=False, Cols=(UserId ASC, CreatedAt DESC, EntryId DESC), Filter= |
| `SQL-IDX` | WalletDb.WalletTransactions.IX_WalletTransactions_TradeId | **PASS** | Unique=False, Cols=(TradeId ASC), Filter= |
| `SQL-IDX` | WalletDb.WalletTransactions.IX_WalletTransactions_TopUpId | **PASS** | Unique=False, Cols=(TopUpId ASC), Filter= |
| `SQL-IDX` | WalletDb.WalletOperationRejections.IX_WalletOperationRejections_TradeId | **PASS** | Unique=False, Cols=(TradeId ASC), Filter= |
| `SQL-IDX` | InventoryDb.HttpIdempotencyRecords.UX_HttpIdempotencyRecords_ScopeKey | **PASS** | Unique=True, Cols=(ActorId ASC, Operation ASC, ResourceScope ASC, IdempotencyKey ASC), Filter= |
| `SQL-IDX` | InventoryDb.InventoryItems.IX_InventoryItems_OwnerId | **PASS** | Unique=False, Cols=(OwnerId ASC), Filter= |
| `SQL-IDX` | InventoryDb.InventoryItems.IX_InventoryItems_ListingId | **PASS** | Unique=False, Cols=(ListingId ASC), Filter= |
| `SQL-IDX` | InventoryDb.InventoryItems.IX_InventoryItems_TradeId | **PASS** | Unique=False, Cols=(TradeId ASC), Filter= |
| `SQL-IDX` | InventoryDb.ItemLocks.IX_ItemLocks_ItemId | **PASS** | Unique=False, Cols=(ItemId ASC), Filter= |
| `SQL-IDX` | InventoryDb.ItemTransfers.IX_ItemTransfers_ItemId | **PASS** | Unique=False, Cols=(ItemId ASC), Filter= |
| `SQL-IDX` | InventoryDb.InventoryOperationRejections.IX_InventoryOperationRejections_TradeId | **PASS** | Unique=False, Cols=(TradeId ASC), Filter= |
| `IN-01` | INV-01 GET own inventory | **PASS** | HTTP 200, usedSlots=8/20 |
| `IN-01` | INV-I01 Grant tradable item (201 + Location) | **PASS** | HTTP 201, itemId=48a52fe8...e237 |
| `IN-01` | INV-I01 Exact idempotency replay | **PASS** | HTTP 201, sameItemId=True |
| `IN-01` | INV-I01 Idempotency conflict (409) | **PASS** | HTTP 409, code=IDEMPOTENCY_CONFLICT |
| `IN-01` | INV-I01 Unknown templateId rejected (404 TEMPLATE_NOT_FOUND) | **PASS** | HTTP 404, code=TEMPLATE_NOT_FOUND |
| `IN-01` | INV-I01 Full inventory reject (409 INVENTORY_FULL) | **PASS** | HTTP 409, code=INVENTORY_FULL |
| `IN-01` | INV-I01 Non-seeder caller rejected (403) | **PASS** | HTTP 403, code=FORBIDDEN |
| `IN-02` | INV-I02 Get item metadata | **PASS** | HTTP 200, status=Available, tradable=True |
| `IN-02` | INV-I03 Reject non-tradable item (409) | **PASS** | HTTP 409, code=ITEM_NOT_TRADABLE |
| `IN-02` | INV-I03 Lock item (200 Locked) | **PASS** | HTTP 200, item.status=Locked |
| `IN-02` | INV-I03 Idempotent lock replay (200) | **PASS** | HTTP 200 |
| `IN-02` | INV-I03 Reject already-locked item (409 ITEM_LOCKED) | **PASS** | HTTP 409, code=ITEM_LOCKED |
| `IN-02` | INV-I05 Lock status is Locked | **PASS** | HTTP 200, status=Locked |
| `IN-02` | INV-I04 Wrong seller unlock rejected (409 ITEM_LOCK_MISMATCH) | **PASS** | HTTP 409, code=ITEM_LOCK_MISMATCH |
| `IN-02` | INV-I04 Unlock returns Released | **PASS** | HTTP 200, status=Released |
| `IN-02` | INV-I03/I04 Tombstone blocks re-lock with released listingId (409) | **PASS** | HTTP 409, code=IDEMPOTENCY_CONFLICT |
| `IN-02` | INV-I06 Unknown trade trace returns 404 TRANSFER_NOT_FOUND | **PASS** | HTTP 404, code=TRANSFER_NOT_FOUND |
| `WA-01` | WAL-01 Balance & invariant | **PASS** | HTTP 200, total=700, hold=0, avail=700 |
| `WA-01` | WAL-02 Transactions pagination | **PASS** | HTTP 200, totalCount=7 |
| `WA-01` | WAL-03 Server top-up packages | **PASS** | HTTP 200, packages=4 |
| `WA-01` | WAL-04 Unknown packageId (404 PACKAGE_NOT_FOUND) | **PASS** | HTTP 404, code=PACKAGE_NOT_FOUND |
| `WA-01` | WAL-I02 Internal gem supply | **PASS** | HTTP 200, totalGem=700, heldGem=0 |
| `WA-01` | WAL-I01 Empty trade trace (NotSettled) | **PASS** | HTTP 200, settlementStatus=NotSettled |
| `WA-02` | WAL-04 Missing Idempotency-Key (400) | **PASS** | HTTP 400, code=VALIDATION_ERROR |
| `WA-02` | WAL-04 Create ZaloPay Sandbox order (201 Pending + paymentUrl + Location) | **PASS** | HTTP 201, topUpId=c30d5bc8...89c3, appTransId=261130_c...89c3, status=Pending, Location=present |
| `WA-02` | WAL-04 Exact replay returns same topUpId | **PASS** | HTTP 201, sameTopUpId=True |
| `WA-02` | WAL-04 Conflict replay (409 IDEMPOTENCY_CONFLICT) | **PASS** | HTTP 409, code=IDEMPOTENCY_CONFLICT |
| `WA-02` | WAL-05 Owner reads Pending order | **PASS** | HTTP 200, status=Pending |
| `WA-02` | WAL-05 Cross-user order read blocked (404 TOPUP_NOT_FOUND) | **PASS** | HTTP 404, code=TOPUP_NOT_FOUND |
| `WA-02` | Zero Gem credited before payment settlement | **PASS** | balBefore=700, balAfter=700 |
| `WA-04` | WAL-06 Invalid MAC returns HTTP 200 return_code=-1 | **PASS** | HTTP 200, return_code=-1 |
| `WA-04` | WAL-06 Unsupported type=2 returns HTTP 200 return_code=-1 | **PASS** | HTTP 200, return_code=-1 |
| `WA-04` | WAL-06 Unparseable body returns 400 VALIDATION_ERROR | **PASS** | HTTP 400, code=VALIDATION_ERROR |
| `WA-04` | WAL-06 Signed amount mismatch returns return_code=0 (no credit) | **PASS** | HTTP 200, return_code=0 |
| `WA-03` | WAL-05 Status Paid & Balance credited exactly +100 Gem | **PASS** | status=Paid, balBefore=700, balAfter=800, hold=0 |
| `WA-05` | Exact duplicate callback returns return_code=2 | **PASS** | HTTP 200, return_code=2 |
| `WA-05` | Conflicting zp_trans_id returns return_code=0 | **PASS** | HTTP 200, return_code=0 |
| `WA-05` | Zero double-credit after duplicate & conflicting replays | **PASS** | balBefore=800, balAfter=800 |
| `DP-02` | Public blocked: GET /health/live -> 404 | **PASS** | HTTP 404, code=ROUTE_NOT_FOUND |
| `DP-02` | Public blocked: GET /health/ready -> 404 | **PASS** | HTTP 404, code=ROUTE_NOT_FOUND |
| `DP-02` | Public blocked: GET /metrics -> 404 | **PASS** | HTTP 404, code=ROUTE_NOT_FOUND |
| `DP-02` | Public blocked: GET /swagger/index.html -> 404 | **PASS** | HTTP 404, code=ROUTE_NOT_FOUND |
| `DP-02` | Public blocked: GET /internal/v1/auth/users/10000000-0000-4000-8000-000000000003/status -> 404 | **PASS** | HTTP 404, code=ROUTE_NOT_FOUND |
| `DP-02` | Public blocked: GET /internal/v1/wallet/supply -> 404 | **PASS** | HTTP 404, code=ROUTE_NOT_FOUND |
| `DP-02` | Public blocked: GET /internal/v1/inventory/items/11111111-1111-4111-8111-000000000001 -> 404 | **PASS** | HTTP 404, code=ROUTE_NOT_FOUND |
| `DP-02` | Public allowed: GET /demo-config -> 200 | **PASS** | HTTP 200 |
| `DP-02` | Public allowed: GET /api/v1/wallet/balance -> 200 | **PASS** | HTTP 200 |
| `DP-02` | Public allowed (anon): POST /api/v1/wallet/zalopay/callback -> 200 (return_code=-1) | **PASS** | HTTP 200, return_code=-1 |
| `WA-07` | Create fresh Pending order for transient fault test | **PASS** | HTTP 201, topUpId=5657a8c0...f729 |
| `WA-07` | WAL-06 during SQL outage returns HTTP 200 return_code=0 (transient retry) | **PASS** | HTTP 200, return_code=0, msg=temporary error, please retry |
| `WA-07` | SQL Server and Wallet.API recovered after outage | **PASS** | Ready=True |
| `WA-07` | No partial Paid/credit after transient failure | **PASS** | status=Pending, balBefore=800, balMid=800 |
| `WA-07` | Retry of same callback after recovery commits (return_code=1) | **PASS** | HTTP 200, return_code=1 |
| `WA-07` | Order Paid & exact +100 Gem credited once | **PASS** | status=Paid, balBefore=800, balAfter=900 |
| `WA-07` | Second retry returns return_code=2 with zero extra credit | **PASS** | HTTP 200, return_code=2, bal=900 |
| `WA-06` | Reconciliation worker settled order via /v2/query | **PASS** | status=Paid, delta=+100 Gem |

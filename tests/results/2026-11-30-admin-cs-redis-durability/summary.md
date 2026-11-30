# Redacted Execution Summary — Admin Daily Summary (`GM-03`), CS Cross-Service Trace (`CS-01`), and Redis Durability (`RL-03`)

- **Run ID:** `2026-11-30-admin-cs-redis-durability`
- **Executor:** Ly Tin Hoa (TV 3 — Auth, Gateway, Admin & Infra)
- **Date (UTC):** `2026-11-30`
- **Environment:** Windows 11 (i7-1255U / 16 GB RAM), Docker Desktop, 12-container Compose stack + `inventory-seed` (`Exited 0`)
- **Redaction Policy:** No raw credentials, JWTs, `X-Service-Key` values, PII, or DB dumps included.

---

## 1. `GM-03` — Daily Summary (`Asia/Ho_Chi_Minh`), Late Fact & `ADM-02` History (`3/3` Passed)

- **Midnight boundary & late fact upsert:** Published two `TradeCompletedEvent` messages on an isolated synthetic template for yesterday's `Asia/Ho_Chi_Minh` (`+07`) business day (`00:30+07` = `17:30Z` prior UTC date, `q=1 gross=1000 fee=50`; late fact at `23:30+07`, `q=2 gross=2200 fee=110`) plus a duplicate redelivery.
  - Verified `Market_Daily_Summaries` stored **1 row/day/template** with `tradeCount=2, volume=3, totalGrossGem=3200, totalFeeGem=160, minUnitPrice=1000, maxUnitPrice=1100, referencePrice=1066`.
- **Rerun / restart preservation:** Restarted `admin-api` to trigger reconciliation rerun; verified totals remained `1|2|3|3200|160|1000|1100|1066` with zero reset or duplication.
- **Half-open `[from, to)` history (`ADM-02`):**
  - `[yesterday, today)` -> `200`, `totalCount=1`, `totalGrossGem=3200`, `referencePrice=1066`
  - `[dayBefore, yesterday)` (exclusive `to`) -> `200`, `totalCount=0`
  - `from == to` -> `400 VALIDATION_ERROR`
- **Cleanup:** Synthetic `GM-03` rows in `Market_Daily_Summaries` / `Trade_Facts` and Redis key `analytics:{yesterday}:{tpl}` removed after verification.

## 2. `CS-01` — Cross-Service Trace (`ADM-05` / `ADM-06`), Partial vs. Missing & Scoped Internals (`6/6` Passed)

- **Missing trade (`ADM-05`):** `GET /api/v1/admin/trades/{randomGuid}/trace` -> `404 TRADE_NOT_FOUND`
- **User trade search (`ADM-06`):** `GET /api/v1/admin/trades?userId={buyerId}` -> `200` (`totalCount=2`, both `Completed` and `Failed` trades returned); invalid `status=BogusStatus` -> `400 VALIDATION_ERROR`
- **Full `Completed` trace (`ADM-05`):** `200`, `partial=false`, `unavailableSources=[]`, Marketplace saga steps (`>=4`), Wallet hold/ledger (`>=3`), and Inventory transfer populated
- **Missing record vs. outage (`ADM-05`):** `Failed` (`INSUFFICIENT_FUNDS`) trade without an inventory transfer returned `200`, `inventory=null`, `partial=false`, `unavailableSources=[]`
- **Direct scoped internal endpoints:** `MKT-I01` (`/internal/v1/marketplace/trades/{id}/trace`), `MKT-I02` (`/internal/v1/marketplace/trades`), `WAL-I01` (`/internal/v1/wallet/trades/{id}/trace`), and `INV-I06` (`/internal/v1/inventory/trades/{id}/trace`) all returned `200` with `SERVICE_KEY_ADMIN` and `401` with an invalid key
- **Degraded dependency (`ADM-05`):** Stopping `inventory-api` caused `ADM-05` to return `200`, `partial=true`, `unavailableSources=["inventory"]`, `inventory=null`; restarting `inventory-api` restored healthy status

## 3. `RL-03` — Redis Key Eviction, Outage & Rebuild (`4/4` Passed)

- **Targeted eviction (no `FLUSHALL`):** Deleted only `price:policy:{tpl}` and `analytics:{today}:{tpl}` (`EXISTS=0`). Calling `MKT-01` with `unitPrice=1` fell back to `Admin.API` (`ADM-I01`), rejected with `422 PRICE_OUT_OF_BOUNDS` (never falling back to price `0`), and repopulated `price:policy:{tpl}` (`EXISTS=1`).
- **Redis outage:** With `redis` stopped, `ADM-01` returned `200` aggregating directly from SQL `Trade_Facts` (identical `totalGrossGem`), and `MKT-01` still validated against `Admin.API` (`422 PRICE_OUT_OF_BOUNDS`).
- **Dual Redis + Admin outage:** With both `redis` and `admin-api` stopped, `MKT-01` failed closed with `503 PRICE_POLICY_UNAVAILABLE` and the seller's item remained `Available` (no orphan lock).
- **Recovery & rebuild:** Restarting `redis` and `admin-api` preserved SQL `Trade_Facts` (`3/3`) and `Price_Policies` counts intact, returned identical `ADM-01` totals, and rebuilt `price:policy:{tpl}` (`EXISTS=1`).

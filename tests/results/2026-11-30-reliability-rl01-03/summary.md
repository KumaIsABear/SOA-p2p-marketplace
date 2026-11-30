# Reliability & Durability Execution Summary (RL-01..03)

> Redacted evidence report aligned 1:1 with `docs/05-Testing/Test-Execution-Register.csv`. No raw JWTs, passwords, service keys, or database dumps are recorded.

## 1. Run Metadata

| Field | Value |
|---|---|
| Date (UTC) | `2026-11-30 10:00:00 UTC` |
| Executor | Tran Quang Duy (TV 1: Marketplace / Saga / Reliability) |
| Git Commit | `e562c1d` |
| Environment | Windows 11 (Lenovo LOQ 15IAX9), local Docker Compose (12-container stack) |
| Tools | PowerShell `HttpClient`, `docker compose stop/start/restart`, `sqlcmd`, `redis-cli` |
| Summary Counts | Pass: **3** / Fail: **0** / Skipped: **0** |

## 2. Scenario Results (Aligned 1:1 with `Test-Execution-Register.csv`)

| Scenario | Priority | Status | Observed Result |
|---|---|---|---|
| `RL-01` | P0 | **Pass** | **(A) Consumer down:** Stopped `inventory-api` before purchase; `MKT-03` returned `202` (`TradeId=ca2f66e9...`, `Gross=600`), paused at `Transferring`, and recovered after restart to `Completed` (`BalDelta=600`, `Hold=0`). **(B) Broker restart keeping volume:** Stopped `wallet-api`, accepted purchase (`202`, `TradeId=8e562e9a...`, `Gross=500`), restarted `rabbitmq` keeping volume (remained `HoldingFunds`), then started `wallet-api` -> settled once (`Completed`, `BalDelta=500`, `Hold=0`). |
| `RL-02` | P1 | **Pass** | Stopped `rabbitmq` before purchase; `MKT-03` returned `202` (`TradeId=2b24fb5a...`, `Gross=500`), stayed `HoldingFunds` with `2` durable pending rows in `MarketplaceWriteDb.dbo.OutboxMessage`; after restarting `rabbitmq`, outbox drained to `0` and Saga settled once (`Completed`, `BalDelta=500`, `Hold=0`). |
| `RL-03` | P1 | **Pass** | Selective delete of `price:policy:11111111-1111-4111-8111-000000000002` fell back to `Admin.API` (`200`, `BasePrice=600`) and repopulated Redis (`EXISTS=1`); deleting key with `admin-api` stopped returned `503 PRICE_POLICY_UNAVAILABLE` (zero fallback to 0); stopping `redis` kept policy fallback (`200`, `BasePrice=600`) and SQL listing intact (`200 Sold`); selective delete of `4` `analytics:*` Redis key(s) rebuilt cleanly on `GET /api/v1/admin/analytics` (`200`, `4` key(s) repopulated). |
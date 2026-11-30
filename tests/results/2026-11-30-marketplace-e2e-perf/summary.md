# Marketplace E2E, Concurrency, CQRS & Performance Execution Summary

> Redacted evidence report aligned 1:1 with `docs/05-Testing/Test-Execution-Register.csv`. No raw JWTs, passwords, service keys, or database dumps are recorded.

## 1. Run Metadata

| Field | Value |
|---|---|
| Date (UTC) | `2026-11-30 08:30:00 UTC` |
| Executor | Tran Quang Duy (TV 1: Marketplace / Saga / CQRS / Perf) |
| Git Commit | `e562c1d` |
| Environment | Windows 11 (Lenovo LOQ 15IAX9), local Docker Compose (12-container stack, healthy cold boot) |
| Tools | PowerShell `HttpClient` E2E runners, `sqlcmd`, `redis-cli`, `redis-benchmark`, Web UI (`http://localhost:8080/`) |
| Summary Counts | Pass: **10** / Fail: **0** / Skipped: **0** |

## 2. Scenario Results (Aligned 1:1 with `Test-Execution-Register.csv`)

| Scenario | Priority | Status | Observed Result |
|---|---|---|---|
| `MK-01` | P0 | **Pass** | `POST /api/v1/marketplace/listings` returned `201 Active` (`v2`, `Location` header), projected to Mongo in `167ms`; Inventory item locked with matching `listingId`; exact idempotent replay returned `201` with same `listingId`; `MKT-05` SQL detail returned `200`. |
| `MK-02` | P0 | **Pass** | Rejected not-owned (`409`), non-tradable soulbound (`409`), already-locked (`409`), quantity mismatch (`409`), price below min (`479` -> `422 PRICE_OUT_OF_BOUNDS`), price above max (`721` -> `422 PRICE_OUT_OF_BOUNDS`); after deleting `price:policy:...0002` and stopping `admin-api`, returned `503 PRICE_POLICY_UNAVAILABLE` with zero leaked lock (`Status=Available`). |
| `MK-04` | P0 | **Pass** | `DELETE /api/v1/marketplace/listings/{id}` returned `200 Cancelled`; idempotent replay returned `200` with no side effects; hidden from MongoDB catalog in `16ms`; Inventory item eventually unlocked back to `Available`. |
| `MK-05` | P0 | **Pass** | Seller self-purchase rejected (`409`); missing `Idempotency-Key` rejected (`400`); extra client body `{"unitPrice":1,"quantity":999}` ignored on purchase (`grossGem=1000`, `quantity=1` preserved from SQL snapshot). |
| `CC-02` | P0 | **Pass** | Single buyer funded with `1500 Gem` fired concurrent purchases against two `1000 Gem` listings with distinct keys: exactly one trade settled (`Completed`, `gross=1000`), competing trade rejected (`Failed`, `INSUFFICIENT_FUNDS`); final buyer wallet `Total=500`, `Hold=0`, `Available=500` (no negative balance or overspend). |
| `CC-03` | P0 | **Pass** | Stopped `wallet-api` after SQL claim so listing stayed in `Processing` for `21s` (>20s lock TTL); listing did not self-revert to `Active`, competing purchase rejected (`409 LISTING_BUSY`), and after restarting `wallet-api` single trade settled (`Completed`, `Listing=Sold`, buyer wallet `1400/0`). Redis Lua compare-and-delete verified `CompareDelTokenA=0`, `ValueAfterTokenA=tokenB`, `CompareDelTokenB=1`. |
| `CQ-01` | P0 | **Pass** | Fresh listing projected to Mongo in `50ms`. While `rabbitmq` was stopped, cancel returned `200`, Mongo remained stale (`StaleInMongo=True`), SQL read `Cancelled`, and stale purchase was blocked by SQL guard (`409 LISTING_NOT_ACTIVE`). After restarting `rabbitmq`, Mongo converged in `2170ms`. |
| `CQ-03` | P0 | **Pass** | Catalog search (`q=Dragon&rarity=Legendary&sort=priceDesc` -> `200`, `totalCount=1`), `sort=priceAsc` (`600,1000`), `my-listings` (`200`, `Active`, `count=2`), `history` (`side=buy` `1`, `side=sell` `1`); invalid `pageSize=101`, `minPrice>maxPrice`, and invalid `status` all returned `400`. |
| `PF-02` | P1 | **Pass** | Redis direct `GET` benchmark on seeded key `price:policy:11111111-1111-4111-8111-000000000001` (`CacheHit=True`, `500` sequential ops, `c=1`, 69B payload): **mean `0.090ms`**, `min=0.032ms`, `p50=0.063ms`, **`p95=0.215ms`**, `p99=0.367ms`, `max=0.999ms`, `0` errors (`<5ms` target met). |
| `PF-03` | P1 | **Pass** | Measured SQL commit to MongoDB catalog projection lag across 5 live listing create events (`167, 25, 15, 15, 24 ms`): **mean `49.2ms`**, `median=24.0ms`, `p95=138.6ms`, `max=167ms`, `0` stale records after convergence (`1-2s` target met). |

## 3. Additional Verification
- **Web UI Marketplace Smoke Test (`http://localhost:8080/`):** Verified login hydration, Inventory -> Create Listing (`MKT-01`), Catalog browse/filter/sort (`MKT-04`), SQL Authoritative vs. MongoDB Catalog modal (`MKT-05`), My Listings & Cancel (`MKT-06`/`MKT-02`), insufficient-funds failure vs. funded purchase with Live Saga Tracker (`MKT-03`/`MKT-08`, `gross=1000`, `fee=50`, `sellerNet=950`), and Trade History (`MKT-07`).
- **Live Index Audit (`MarketplaceWriteDb` & `MarketplaceReadDb`):** Previously verified zero missing hot-path indexes on SQL Server and MongoDB.
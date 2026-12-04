# Test Report — Execution Report (v2)

version: 2.0.0 | Complete — Full v1 Baseline + v2 Multi-Game / Timed Auction / Escrow / HMAC Verification (`64/64` Passed: `58` Core Regression Scenarios `UT/AU/OW/WA/IN/MK/SG/CC/CQ/GM/CS/RL/DP/CT/PF` + `6` v2 Feature & Contract Verification Scenarios `V2-01..V2-06`; All Business Gates `T01..T11` and Deployment Gates `D1..D7` Passed)

Only verified runs executed on real Docker containers, xUnit assemblies, Grafana k6, Redis benchmarks, live SQL/Mongo index audits, and OpenAPI 3.0.3 contract checks are recorded below. All `64` scenarios passed (`0` Failed, `0` Blocked, `0` Not Run).

## 1. Run metadata

| Field | Actual |
|---|---|
| Commit / tag | v1 baseline (`e4f422e` .. `9d97f55`) + v2 Multi-Game / Auction / Escrow / HMAC upgrades (`970d596` + v2 OpenAPI 3.0.3 Swagger UI & `DEF-03` `PUT /api/v1/admin/games/{gameId}` fix) |
| Date & executor | `2026-11-28` to `2026-12-04` UTC — Ly Tin Hoa (TV 3: Auth / Gateway / Admin / Monitoring / Security / OpenAPI 3.0.3 & `DEF-01..03`), Tran Quang Duy (TV 1: Marketplace / Auctions / Escrow Saga / Concurrency / CQRS / Perf / Reliability), & Ha Du Tuan (TV 2: Wallet / Bid Holds / ZaloPay / Multi-Game Inventory & HMAC Receipts) |
| Host OS / CPU / RAM / Docker limits | Windows 11 hosts — i7-1255U / 16 GB RAM, Lenovo LOQ 15IAX9, & Windows 11 Desktop; Docker Desktop |
| Image/.NET versions, dataset, fee/TTL/capacity | `.NET 9` (`mcr.microsoft.com/dotnet/sdk:9.0` & `aspnet:9.0`), SQL Server `2022-CU16`, MongoDB `8.0`, Redis `7.4.12`, RabbitMQ `4.0`, Swagger UI `v5.17.14`, Prometheus `v2.55.1`, Grafana `11.3.1`; seeded `5` users (`PlatformAdmin`, `CS`, `seller`, `buyer`, `buyer.full`), `2` games (`Chrono Blade`, `Aether Realm`), `7` item templates (incl. cross-game `CB_LONGSWORD_01` & `AR_LONGSWORD_01`), dynamic `TaxBurn` fee `500 bps` default (`0..5000 bps` configurable via `PlatformAdmin`, v1 `±20%` GM price bands removed), Redis Lua lock TTL `20s`, Escrow `ConfirmWindowSeconds=60s`, `AuctionPollIntervalSeconds=5s`, independent `20`-slot inventory per `(UserId, GameId)` |
| Google / ZaloPay Sandbox credentials available? | Google OAuth 2.0 Web Client ID: **Yes** (real GIS test user verified locally, restricted to `Player` role); ZaloPay Sandbox: **Yes** (real `/v2/create`, Sandbox payment + HTTPS callback via ngrok, `/v2/query` reconciliation, and transient SQL outage callback recovery verified) |
| Run environment / tools / sample size | Local Docker Compose (`13` runtime containers: `sqlserver`, `mongodb`, `redis`, `rabbitmq`, `auth-api`, `wallet-api`, `inventory-api`, `marketplace-api`, `admin-api`, `gateway`, `swagger-ui`, `prometheus`, `grafana` + `4` one-shot init/seed jobs: `sqlserver-init`, `rabbitmq-init`, `inventory-seed`, `wallet-seed`), xUnit (`Marketplace.API.Tests`, `Wallet.API.Tests`, `Admin.API.Tests`), OpenAPI 3.0.3 (`infrastructure/swagger/marketplace-openapi.yaml`, `40` public Gateway routes), PowerShell `HttpClient` E2E/boundary/durability scripts, `promtool`, `sqlcmd` & `mongosh` live index audits (`123` SQL + `6` MongoDB indexes), `redis-cli` / `redis-benchmark` (`500` `PF-02` ops on `platform:fee-config`), ngrok HTTPS tunnel, Grafana k6 (`200` `PF-01` iterations, `100`-VU `CC-01` race) |

## 2. Execution summary

| Measure | Value |
|---|---|
| Planned scenarios | 64 (`58` baseline + `6` v2 feature/contract scenarios) |
| Executed | 64 (`UT-01..05`, `AU-01..05`, `OW-01..03`, `WA-01..07`, `IN-01..02`, `MK-01..05`, `SG-01..08`, `CC-01..04`, `CQ-01..03`, `GM-01..04`, `CS-01..02`, `RL-01..03`, `DP-01..03`, `CT-01`, `PF-01..03`, `V2-01..06`) |
| Pass / Fail / Blocked / N/A | 64 / 0 / 0 / 0 |
| Not Run | 0 |
| Pass rate among Pass + Fail | 100.0% (`64 / 64`) |
| Priority breakdown | `54/54` P0 + `10/10` P1 passed |
| FR/NFR validated | Complete — All business gates `T01..T11` and deployment gates `D1..D7` verified end-to-end across v1 core and v2 upgrades: Multi-Game `Games` & `(UserId, GameId)` 20-slot inventories, `ItemMetadataJson`, MongoDB `(status, gameId, listingType)` CQRS catalog, `PlatformAdmin` dynamic `TaxBurn` (`0..5000 bps` + Redis `platform:fee-config`), Timed Auctions (Redis Lua Lock, `FundHolds` `<<Filtered UQ>>`, immediate outbid release via Outbox, `409 AUCTION_HAS_BIDS`, `AuctionClosingWorker`), Escrow `TradeSagaStateMachine` (`AwaitingConfirmation`, `AutoConfirmWorker`, `Dispute` + CS `Settle`/`Refund`), dual HMAC-SHA256 receipt signing & verification, `13`-container Docker Compose stack with Swagger UI (`:8090`), and `123` SQL + `6` MongoDB live indexes |
| Release gate | **Passed** (ready for live v2 defense demonstration) |

Counts match `tests/results/Test-Execution-Register.csv` 1:1.

## 3. Business / architecture result

| Gate | Actual outcome | Evidence |
|---|---|---|
| T01..T11 (business & integration gates) | **All Passed (`11/11`)** — full coverage across Auth/RBAC, Wallet/ZaloPay, Multi-Game Inventory, Free-Market Listings & Auctions, Escrow Trade Saga, Concurrency, CQRS, PlatformAdmin Analytics/Fee, CS Disputes/Trace, and Reliability/Contracts | `tests/results/Test-Execution-Register.csv` |
| D1..D7 (deployment & ops gates) | **All Passed (`7/7`)** — `13` runtime containers + `4` one-shot init/seed jobs, real Google OAuth + ZaloPay Sandbox, Prometheus/Grafana (`6/6` targets `UP`), public boundary & secret hygiene, and `123` SQL + `6` MongoDB live index audit | `tests/results/Test-Execution-Register.csv` |
| Multi-game scalability & flexible schema (`V2-01`) | **Pass** — `Games` top-level entity (`Chrono Blade`, `Aether Realm` + runtime creation/toggling by `PlatformAdmin`), composite PK `(UserId, GameId)` 20-slot bags, `ItemMetadataJson` dynamic attributes rendered in Steam-style Inspect modal, cross-game duplicate names (`CB_LONGSWORD_01` vs `AR_LONGSWORD_01`), and MongoDB `(status, gameId, listingType)` filtering | `V2-01`, `IN-01`, `MK-01` |
| Market-driven pricing & Timed Auctions (`V2-02`) | **Pass** — v1 `GM` and `±20%` price caps removed; dynamic `TaxBurn` (`0..5000 bps`, SQL `CHECK` + OCC + Redis `platform:fee-config`); Timed Auctions enforce Redis Lua lock, `FundHolds` (`HoldId` PK, `Purpose`, `<<Filtered UQ>>` on `TradeId`/`BidId`), immediate outbid hold release via Outbox (`ReleaseBidHoldCommand`), `409 AUCTION_HAS_BIDS` cancel guard, and `AuctionClosingWorker` (5s poll) handoff to Escrow | `V2-02`, `MK-04`, `GM-01`, `PF-02` |
| Escrow, AutoConfirm & CS Disputes (`V2-03`, `V2-04`) | **Pass** — `AwaitingConfirmation` pauses payout while delivered item is locked in `PendingConfirmation`; buyer confirm settles immediately; `AutoConfirmWorker` auto-settled uncontested trade in `142 ms` to `Completed`; buyer `Dispute` froze timer, entered CS queue (`GET /api/v1/admin/disputes`), and CS `Refund` executed ordered compensation (`ReversingItem` -> `ReleasingFunds`) restoring seller item, buyer `HoldBalance=0`, and `Active` listing | `V2-03`, `V2-04`, `SG-01..08`, `CS-01` |
| Dual HMAC-SHA256 receipts & verification (`V2-05`) | **Pass** — `Inventory.API` signs `TransferReceipt` and `Wallet.API` signs `SettlementReceipt`; `POST /api/v1/marketplace/trades/{id}/receipt/verify` cross-verifies both (`AllVerified=true`); Demo UI hides seller fee/net breakdown on buyer view | `V2-05`, `SG-01` |
| Concurrent purchase 100 clients (`CC-01..04`) | **Pass** — `100`-VU k6 race yielded `1 Completed` / `99 Conflict 409` / `0` errors with zero lingering holds; dual-listing overspend guard, Redis Lua compare-delete, and cancel-vs-purchase race passed | `CC-01..04` |
| Google OAuth & ZaloPay Sandbox (`AU-02`, `WA-01..07`) | **Pass** — Real Google ID token JIT-provisioned `Player`-only account with strict role isolation; real ZaloPay Sandbox `/v2/create`, ngrok HTTPS callback, duplicate callback `return_code=2`, `/v2/query` missed-callback reconciliation, and transient SQL outage recovery verified | `AU-02`, `WA-01..07` |
| Reliability, Outbox, Redis & Monitoring (`RL-01..03`, `DP-01..03`) | **Pass** — RabbitMQ/consumer downtime & Outbox durability verified with zero lost/duplicate settlements; Redis `platform:fee-config` miss falls back to `Admin.API` and fails closed `503` on dual outage; `6/6` Prometheus targets `UP` and Grafana dashboards live; `123` SQL + `6` MongoDB indexes audited | `RL-01..03`, `DP-01..03` |
| 40-route OpenAPI 3.0.3 contract & `DEF-03` (`CT-01`, `V2-06`) | **Pass** — All `40` public Gateway routes in `GatewayRouteRegistry.cs` documented 1:1 in `infrastructure/swagger/marketplace-openapi.yaml` and mounted into `swagger-ui` (`:8090`); `DEF-03` fixed by adding `[HttpPut("{gameId:guid}")]` to `AdminGamesController.cs`; `0` duplicate contracts outside `Marketplace.Contracts` | `CT-01`, `V2-06` |

## 4. Performance results

| Metric | Target | Actual mean | P95 / max | Samples / errors | Assessment |
|---|---|---|---|---|---|
| Catalog HTTP (`PF-01`) | `<=100ms` mean (`50ms` stretch) | `10.37ms` | `13.26ms` / `24.30ms` | `200` iterations (`400/400` checks) / `0` errors | **Pass** (meets target & stretch) |
| Redis fee config read (`PF-02`, v2 `platform:fee-config`) | `<5ms` mean | `0.085ms` | — | `500` sequential Redis `GET` ops (`CacheHit=True`) / `0` errors (v1 baseline `0.090ms`, P95 `0.215ms`) | **Pass** (meets `<5ms` target) |
| CQRS projection lag (`PF-03`) | `1–2s` target | `49.2ms` | `138.6ms` / `167ms` | `5` live SQL-to-Mongo listing events / `0` stale after convergence | **Pass** (meets `1–2s` target) |
| Concurrent trade (`CC-01`) | `1` Completed / `100` attempts | `316.22ms` HTTP (`685ms` Saga) | `505.51ms` / `521.67ms` | `100` buyers (`203` reqs) / `0` errors (`1` `202` + `99` `409`) | **Pass** (SQL & trace audited) |
| Escrow `AutoConfirmWorker` settlement (`V2-03`) | Prompt settlement after `ConfirmDeadlineAt` | `142ms` | — | Live Escrow auto-confirm to `Completed` transition / `0` errors | **Pass** |

## 5. Defect register

| Defect ID | Case | Severity | Steps / expected | Actual | Evidence | Owner | Status / retest commit |
|---|---|---|---|---|---|---|---|
| DEF-01 | AU-02 | Medium | `POST /api/v1/auth/google` with malformed 3-segment string (`invalid.google.token`); expected `401 INVALID_GOOGLE_TOKEN` | Returned `500 INTERNAL_ERROR` due to uncaught JSON reader exception inside `Google.Apis.Auth` | `AU-02` | Ly Tin Hoa | Fixed & Retested Pass (`GoogleTokenValidator.cs`) |
| DEF-02 | AU-05 | Medium | CS bans Player, then banned user calls `POST /api/v1/auth/refresh`; expected `403 ACCOUNT_BANNED` while banned, and `401 INVALID_REFRESH_TOKEN` after unban | Returned `401 INVALID_REFRESH_TOKEN` while banned because `RevokedAt` was checked before `AccountStatus.Banned` | `AU-05` | Ly Tin Hoa | Fixed & Retested Pass (`AuthService.cs`) |
| DEF-03 | CT-01 / V2-06 | Medium | `PUT /api/v1/admin/games/{gameId}` routed by `GatewayRouteRegistry.cs` (`adm-05-games-update-put`); expected `200 OK` matching OpenAPI 3.0.3 contract | `AdminGamesController.cs` only mapped `[HttpPatch("{gameId:guid}")]`, causing `PUT` requests to return `405 Method Not Allowed` | `V2-06` / `AdminGamesController.cs` | Ly Tin Hoa | Fixed (`[HttpPut("{gameId:guid}")]` added alongside `[HttpPatch]`, base `970d596`) |

## 6. Conclusion / sign-off
- **Actual scope achieved:** `64/64` scenarios passed (`100.0%`; `54/54` P0 + `10/10` P1), completing all `11` business/integration gates (`T01..T11`), all `7` deployment gates (`D1..D7`), full v2 Multi-Game / Timed Auction / Escrow / HMAC-SHA256 verification (`V2-01..06`), live index audits across all `5` SQL Server databases (`123` indexes) and MongoDB (`6` indexes), and 1:1 OpenAPI 3.0.3 Swagger UI documentation for all `40` public Gateway routes. All three defects discovered (`DEF-01`, `DEF-02`, `DEF-03`) are fixed.
- **Known limitations / deferred cases:** None in functional or non-functional scope (`64/64` passed).
- **Remaining risks:** Single-host Docker Compose staging (no multi-node HA) as documented in MVP scope.
- **Group acceptance / release recommendation:** **Passed** — ready for final live defense demonstration.

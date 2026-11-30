# Test Report — Execution Report

version: 1.5.0 | In Progress — Partial Execution (Unit Tests, Auth/Gateway/Admin E2E, full Wallet/ZaloPay `WA-01..07`, full Inventory `IN-01..02`, full Marketplace/Saga/Concurrency/CQRS/Perf `MK-01..05`, `SG-01..08`, `CC-01..04`, `CQ-01..03`, `PF-01..03`, 12-Container Staging, Monitoring, Security/ngrok Boundary & Full Live SQL/Mongo Index Audits `DP-01..03` completed; remaining Admin `GM-03`/`CS-01` and durability/contract gates `RL-01..03`, `CT-01` pending)

Only verified runs executed on real containers, Grafana k6, Redis benchmark, and xUnit assemblies are recorded below. Remaining Admin sub-cases (`GM-03`, `CS-01`), broker/outbox/Redis durability checks (`RL-01..03`), and the 41-operation contract sweep (`CT-01`) remain `Not Run` until their evidence is merged.

## 1. Run metadata

| Field | Actual |
|---|---|
| Commit / tag | `e4f422e` (Auth/GW/Admin + `DEF-02` fix), `5d89d89` (Marketplace Saga/k6), `d4e5a5b` (Monitoring `DP-03`), `c9f490c` + SQL cold-boot & Gateway cleanup (`DP-01`, `DP-02`), & `e562c1d` (Wallet/ZaloPay `WA-01..07`, Inventory `IN-01..02`, live ngrok `DP-02`, & Marketplace E2E/Concurrency/CQRS/Perf `MK/CC/CQ/PF` run) |
| Date & executor | `2026-11-28` to `2026-11-30` UTC — Ly Tin Hoa (TV 3: Auth / Gateway / Admin / Monitoring / Staging & Security), Tran Quang Duy (TV 1: Marketplace / Saga / Concurrency / CQRS / Perf), & Ha Du Tuan (TV 2: Wallet / ZaloPay / Inventory & live ngrok `DP-02`) |
| Host OS / CPU / RAM / Docker limits | Windows 11 hosts — i7-1255U / 16 GB RAM (Auth/GW/Admin/Infra runs), Lenovo LOQ 15IAX9 (Marketplace Saga/k6 & E2E/Perf runs), & Windows 11 Desktop (Wallet/Inventory/ngrok run), Docker Desktop (default engine limits) |
| Image/.NET versions, dataset, fee/band/TTL/capacity | `.NET 9` (`mcr.microsoft.com/dotnet/sdk:9.0` & `aspnet:9.0`), SQL Server `2022-CU16`, MongoDB `8.0`, Redis `7.4.12`, RabbitMQ `4.0`, Prometheus `v2.55.1`, Grafana `11.3.1`; seeded 5 users + 5 templates (4 tradable + 1 soulbound) + 4 price policies (+ 100 transient `CC-01` buyers); fee `500 bps` (5%), band `2000 bps` (±20%), lock TTL `20s`, inventory capacity `20` |
| Google / ZaloPay Sandbox credentials available? | Google OAuth 2.0 Web Client ID: **Yes** (real GIS test user verified locally); ZaloPay Sandbox: **Yes** (real `/v2/create`, Sandbox payment + HTTPS callback via ngrok, `/v2/query` reconciliation, and transient SQL outage callback recovery verified on `2026-11-30`) |
| Run environment / tools / sample size | Local Docker Compose (12 runtime containers + 3 one-shot init jobs: `sqlserver-init`, `rabbitmq-init`, `inventory-seed`), xUnit (`28` tests across `Marketplace.API.Tests` + `Wallet.API.Tests` + `Admin.API.Tests`), PowerShell `HttpClient` E2E & boundary scripts, `promtool`, `sqlcmd` & `mongosh` live index audits across all 5 SQL DBs + MongoDB, `redis-cli` / `redis-benchmark` (`500` `PF-02` ops), ngrok HTTPS tunnel, `tools/google-login-demo/index.html`, Grafana k6 (`200` `PF-01` iterations, `100`-VU `CC-01` barrier race) |

## 2. Execution summary

| Measure | Value |
|---|---|
| Planned scenarios | 58 |
| Executed | 52 (`UT-01..05`, `AU-01..05`, `OW-01..03`, `WA-01..07`, `IN-01..02`, `MK-01..05`, `SG-01..08`, `CC-01..04`, `CQ-01..03`, `GM-01`, `GM-02`, `GM-04`, `CS-02`, `DP-01..03`, `PF-01..03`) |
| Pass / Fail / Blocked / N/A | 52 / 0 / 0 / 0 |
| Not Run | 6 |
| Pass rate among Pass + Fail | 100.0% (`52 / 52`) |
| FR/NFR validated | Partial — Auth, Gateway RBAC/fail-closed status, Object Ownership, full Wallet & ZaloPay Sandbox (`WA-01..07`), full Inventory (`IN-01..02`), full Marketplace listings/validation/cancel/purchase (`MK-01..05`), full Distributed Trade Saga & fault recovery (`SG-01..08`), full Concurrency (`CC-01..04`), full CQRS projection & queries (`CQ-01..03`), full Performance benchmarks (`PF-01..03`), full 12-container clean staging, live ngrok + forwarded public boundary/secret hygiene/SQL+Mongo index audits, and Prometheus/Grafana monitoring (`DP-01..03`), Admin GM Policy/Analytics, CS Moderation, and core domain unit invariants (`45/48` P0 + `7/10` P1 passed) |
| Release gate | **In Progress** (pending `GM-03`, `CS-01`, `RL-01..03`, `CT-01`) |

Counts match `docs/05-Testing/Test-Execution-Register.csv` 1:1.

## 3. Business / architecture result

| Gate | Actual outcome | Evidence |
|---|---|---|
| T01..T11 (each individually in RTM/register) | Partial (`T01..T08` passed; `T09..T11` partial pending `GM-03`, `CS-01`, `RL-01..03`, `CT-01`) | `docs/05-Testing/Test-Execution-Register.csv` |
| D1..D7 (each individually in RTM/register) | `D1`, `D2`, `D3`, `D5` (real Google + ZaloPay Sandbox), `D6` (Prometheus/Grafana), and `D7` (live ngrok + forwarded boundary/ports/secrets) **Passed**; `D4` live Saga happy/compensation passed with `RL-01` pending | `tests/results/2026-11-28-auth-gw-admin/summary.md`, `tests/results/2026-11-28-marketplace-saga-k6/summary.md`, `tests/results/2026-11-30-wallet-inventory/summary.md`, `tests/results/2026-11-30-marketplace-e2e-perf/summary.md`, & `tests/results/2026-11-30-infra-monitoring-security/summary.md` |
| Successful purchase and fee audit | **Pass** (`SG-01` live E2E: `Completed`, `gross=1000`, `fee=50`, `sellerNet=950`, `Listing=Sold`, `Seller=950`, `Buyer=500 (Hold=0)`, `BuyerItems=1`; `ADM-05` trace verified `TaxBurn=50` and 4 ledger entries) | `tests/results/2026-11-28-marketplace-saga-k6/summary.md` |
| Full inventory compensation | **Pass** (`SG-03` live E2E: `20/20` full-bag buyer held then rejected `INVENTORY_FULL`, refunded to `5000 (Hold=0)`, listing reactivated to `Active`; `IN-01` also verified `409 INVENTORY_FULL` & `404 TEMPLATE_NOT_FOUND` on `INV-I01`) | `tests/results/2026-11-28-marketplace-saga-k6/summary.md` & `tests/results/2026-11-30-wallet-inventory/summary.md` |
| Concurrent purchase 100 clients | **Pass** (`CC-01` k6 race: `1 Completed` (`buyer #88`) / `99 Conflict 409` / `0` errors; SQL audit confirmed `99` non-winners untouched with `0` lingering holds, single `Available` owner, and `ADM-05` trace `partial=false`; `CC-02` dual-listing overspend guard & `CC-03` >20s SQL `Processing` + Redis Lua compare-delete passed) | `tests/results/2026-11-28-marketplace-saga-k6/summary.md` & `tests/results/2026-11-30-marketplace-e2e-perf/summary.md` |
| Object ownership isolation | **Pass** (`OW-01` 9/9, `OW-02` 7/7, `OW-03` 18/18 — zero cross-user leakage or RBAC bypass) | `tests/results/2026-11-28-auth-gw-admin/summary.md` |
| Google real integration | **Pass** (`AU-02`: real Google ID token -> JIT `Player`, repeat same `userId`, `401` on invalid/forged/internal tokens, `409` no email auto-link, `403` banned) | `tests/results/2026-11-28-auth-gw-admin/summary.md` |
| ZaloPay Sandbox actual payment & callback/query | **Pass** (`WA-01..07`: real `/v2/create` `201 Pending` + `paymentUrl` + `Location`, real Sandbox payment + ngrok callback -> `Paid` `+100 Gem` (`700 -> 800`), invalid MAC/type `-1` & discrepancy `0` & malformed body `400`, exact duplicate callback `2` with zero double-credit, missed-callback `/v2/query` reconciliation -> `Paid` `+100 Gem`, and transient SQL outage -> `200 return_code=0` with zero partial commit followed by clean single-effect retry commit `return_code=1` (`800 -> 900`)) | `tests/results/2026-11-30-wallet-inventory/summary.md` |
| Clean staging, security boundary & monitoring (`DP-01..03`) | **Pass** (`12/12` healthy + `3/3` init `Exited(0)` on Run 1; live ngrok + `10/10` forwarded boundary paths `404 ROUTE_NOT_FOUND`; `0` leaked secrets; `6/6` Prometheus targets `UP` + Grafana live panels + `X-Correlation-ID` echo; all 5 SQL DBs & MongoDB catalog live indexes verified) | `tests/results/2026-11-30-wallet-inventory/summary.md`, `tests/results/2026-11-30-marketplace-e2e-perf/summary.md`, & `tests/results/2026-11-30-infra-monitoring-security/summary.md` |

## 4. Performance results

| Metric | Target | Actual mean | P95 / max | Samples / errors | Assessment |
|---|---|---|---|---|---|
| Catalog HTTP (`PF-01`) | <=100ms mean (50ms stretch) | `10.37ms` | `13.26ms` / `24.30ms` | `200` iterations (`400/400` checks) / `0` errors | **Pass** (meets target & stretch) |
| Redis price read (`PF-02`) | <5ms mean | `0.090ms` | `0.215ms` / `0.999ms` | `500` sequential Redis `GET` ops (`price:policy:...0001`, `CacheHit=True`) / `0` errors | **Pass** (meets `<5ms` target) |
| CQRS lag (`PF-03`) | 1–2s target | `49.2ms` | `138.6ms` / `167ms` | `5` live SQL-to-Mongo listing events (`167, 25, 15, 15, 24 ms`) / `0` stale after convergence | **Pass** (meets `1–2s` target) |
| Concurrent trade (`CC-01`) | 1 Completed / 100 attempts | `316.22ms` HTTP (`685ms` Saga) | `505.51ms` / `521.67ms` | `100` buyers (`203` reqs) / `0` errors (`1` `202` + `99` `409`) | **Pass** (SQL & `ADM-05` audited) |

## 5. Defect register

| Defect ID | Case | Severity | Steps / expected | Actual | Evidence | Owner | Status / retest commit |
|---|---|---|---|---|---|---|---|
| DEF-01 | AU-02 | Medium | `POST /api/v1/auth/google` with malformed 3-segment string (`invalid.google.token`); expected `401 INVALID_GOOGLE_TOKEN` | Returned `500 INTERNAL_ERROR` due to uncaught JSON reader exception inside `Google.Apis.Auth` | `tests/results/2026-11-28-auth-gw-admin/summary.md` | Ly Tin Hoa | Fixed & Retested Pass (`GoogleTokenValidator.cs`) |
| DEF-02 | AU-05 | Medium | CS bans Player via `ADM-07`, then banned user calls `POST /api/v1/auth/refresh`; expected `403 ACCOUNT_BANNED` while banned, and `401 INVALID_REFRESH_TOKEN` after unban | Returned `401 INVALID_REFRESH_TOKEN` while banned because `RevokedAt` was checked before `AccountStatus.Banned` | `tests/results/2026-11-28-auth-gw-admin/summary.md` | Ly Tin Hoa | Fixed & Retested Pass (`AuthService.cs`, verified on `2026-11-28`) |

## 6. Evidence folder
- `tests/results/2026-11-28-auth-gw-admin/summary.md` stores redacted execution summaries for xUnit (`UT-01..05`), real Google Sign-In (`AU-02`), and live Gateway/Auth/Admin E2E checks (`AU-01`, `AU-03..05`, `OW-01..03`, `GM-01..02`, `GM-04`, `CS-02`).
- `tests/results/2026-11-28-marketplace-saga-k6/summary.md` stores redacted execution summaries for `Marketplace.API.Tests` (`28/28`, covering `MK-03`, `SG-04..08`, `CC-04`, `CQ-02`), live Saga E2E (`SG-01..03`), `CC-01` 100-buyer race + SQL audit + `ADM-05` trace, and `PF-01` catalog benchmark.
- `tests/results/2026-11-30-wallet-inventory/summary.md` stores redacted execution summaries for live SQL Server index verification (`11/11` on `WalletDb` including filtered `UX_TopUpOrders_ProviderTxnId`, `7/7` on `InventoryDb`), full Wallet & real ZaloPay Sandbox E2E including transient SQL outage recovery (`WA-01..07`), Inventory E2E (`IN-01..02`), and live ngrok HTTPS public boundary audit (`DP-02`).
- `tests/results/2026-11-30-marketplace-e2e-perf/summary.md` stores redacted execution summaries for Marketplace listings/validation/cancel/purchase (`MK-01`, `MK-02`, `MK-04`, `MK-05`), Concurrency (`CC-02`, `CC-03` incl. Redis Lua compare-delete), CQRS pause/recovery & query validation (`CQ-01`, `CQ-03`), live SQL/Mongo index verification, and Performance benchmarks (`PF-02`, `PF-03`), plus the Web UI Marketplace smoke test.
- `tests/results/2026-11-30-infra-monitoring-security/summary.md` stores redacted execution summaries for clean-slate 12-container staging (`DP-01`), forwarded public boundary/port exposure/Git secret hygiene/`AuthDb` (10) & `AdminAnalyticsDb` (13) SQL index audit (`DP-02`), and Prometheus/Grafana monitoring (`DP-03`).
- No raw credentials, JWTs, callback keys, PII, or database dumps are committed.

## 7. Conclusion / sign-off
- **Actual scope achieved (so far):** `52/58` planned scenarios executed and passed (`100.0%` of executed; `45/48` P0 + `7/10` P1), completing all business gates `T01..T08`, deployment gates `D1`, `D2`, `D3`, `D5`, `D6`, `D7`, all 5 core xUnit suites (`UT-01..05`), full Identity & Access (`AU-01..05`), full Object Ownership & RBAC (`OW-01..03`), full Wallet & real ZaloPay Sandbox (`WA-01..07`), full Inventory (`IN-01..02`), full Marketplace (`MK-01..05`), full Distributed Trade Saga (`SG-01..08`), full Concurrency (`CC-01..04`), full CQRS (`CQ-01..03`), full Performance (`PF-01..03`), full 12-container staging/security/monitoring (`DP-01..03`), full live SQL/Mongo index audits across all 6 data stores, and Admin GM/CS policy, analytics, and moderation (`GM-01`, `GM-02`, `GM-04`, `CS-02`). Both defects discovered during execution (`DEF-01`, `DEF-02`) were fixed and re-verified.
- **Known limitations / deferred cases:** Remaining Admin sub-cases (`GM-03`, `CS-01`) remain `Not Run` pending final sweep.
- **Remaining risks:** Broker/outbox/Redis durability (`RL-01..03`) and full 41-API contract manifest sweep (`CT-01`) remain pending ahead of final Demo Dry-run.
- **Group acceptance / release recommendation:** Not evaluated — awaiting remaining 6 scenarios (`GM-03`, `CS-01`, `RL-01..03`, `CT-01`) and final Demo Dry-run.

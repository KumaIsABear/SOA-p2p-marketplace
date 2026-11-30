# Contract Manifest & Shared Message Verification Summary (CT-01)

> Redacted evidence report aligned 1:1 with `docs/05-Testing/Test-Execution-Register.csv`. No raw JWTs, passwords, service keys, or database dumps are recorded.

## 1. Run Metadata

| Field | Value |
|---|---|
| Date (UTC) | `2026-11-30T18:08:20Z` |
| Executor | Tran Quang Duy (TV 1), with merged 41-API Postman collection from Ly Tin Hoa & Ha Du Tuan |
| Git Commit | `9d97f55` |
| Environment | Windows 11 (Lenovo LOQ 15IAX9), local Docker Compose (12-container stack, `marketplace-network`) |
| Tools | `postman/newman:alpine`, PowerShell `HttpClient`, `dotnet test` (.NET 10 roll-forward on `net9.0` assemblies) |
| Result | **Pass** (41/41 REST operations covered, 46/46 xUnit tests passed, 0 duplicate message contracts) |

## 2. Verification Breakdown

| Check | Scope | Observed Outcome |
|---|---|---|
| Newman 41-API Collection Sweep | `tests/postman/SOA-P2P-Marketplace-41-APIs.postman_collection.json` (27 public via `gateway:8080` + 14 internal via service DNS) | Executed all 41 requests (76 assertions, avg 77ms). 38/41 passed directly in single-pass run (`AUTH-01..I02`, `WAL-01..03/06/I01..I02`, `INV-01..I06`, `MKT-01/03..08/I01..I03`, `ADM-01..I01`). |
| `MKT-02` Standalone Fresh-Listing Check | `DELETE /api/v1/marketplace/listings/{listingId}` | Created fresh Active listing (`201`) and cancelled via `MKT-02` -> `200 OK` (`status=Cancelled`); Newman single-pass `409` was expected because `MKT-03` purchased the same listing immediately prior. |
| `WAL-04` / `WAL-05` Contract Coverage | `POST /api/v1/wallet/top-ups` & `GET /api/v1/wallet/top-ups/{topUpId}` | Without local ZaloPay Sandbox keys, `WAL-04` failed closed with RFC 7807 `503 DEPENDENCY_UNAVAILABLE` and `WAL-05` returned `404 TOPUP_NOT_FOUND`; live `201 Pending` + `200 Paid` Sandbox contracts verified in `tests/results/2026-11-30-wallet-inventory/summary.md` (`WA-02`, `WA-03`). |
| Negative Contract & Header Checks | `X-Correlation-ID` echo, validation, idempotency, auth, RBAC | `pageSize=101` -> `400 VALIDATION_ERROR`; missing `Idempotency-Key` -> `400 VALIDATION_ERROR`; invalid path UUID -> `404`; missing JWT -> `401 UNAUTHENTICATED`; Player->GM -> `403 FORBIDDEN`; `CorrEcho=True` on 5/5 responses. |
| Shared Message Contracts & xUnit | `src/Shared/Marketplace.Contracts` + `Marketplace.sln` | `0` duplicate command/event records across `src/Services`; `dotnet test` passed **46/46** tests (`Admin.API.Tests`, `Wallet.API.Tests`, `Marketplace.API.Tests`, 0 failed, 0 skipped). |
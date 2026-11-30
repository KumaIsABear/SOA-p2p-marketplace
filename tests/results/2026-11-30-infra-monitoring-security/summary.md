# Redacted Execution Summary — Monitoring, Staging (`DP-01`), and Security & DB Indexing (`DP-02`)

- **Run ID:** `2026-11-30-infra-monitoring-security`
- **Executor:** Ly Tin Hoa (TV 3 — Auth, Gateway, Admin & Infra)
- **Dates (UTC):** `2026-11-28` (`DP-03`) & `2026-11-30` (`DP-01`, `DP-02`, DB index & secret hygiene audit)
- **Commits:** `d4e5a5b` (`DP-03`), `c9f490c` + SQL cold-boot & Gateway cleanup (`DP-01`, `DP-02`)
- **Environment:** Windows 11 (i7-1255U / 16 GB RAM), Docker Desktop, 12-container Compose baseline + 3 one-shot init jobs (`sqlserver-init`, `rabbitmq-init`, `inventory-seed`)
- **Redaction Policy:** No raw passwords, JWTs, `X-Service-Key` values, callback keys, PII, or DB dumps included.

---

## 1. `DP-03` — Monitoring & Observability (Gate `D6`)

- **Config validation:** `promtool check config /etc/prometheus/prometheus.yml` -> `SUCCESS`
- **Prometheus targets:** `6/6` targets `up` (`gateway`, `auth-api`, `wallet-api`, `inventory-api`, `marketplace-api`, `admin-api`)
- **Metrics & cardinality:** `6/6` live RPS series and `6/6` P95 latency series populated from `http_requests_received_total` / `http_request_duration_seconds_bucket`; **`0` UUIDs** present in metric labels
- **Grafana dashboard:** Provisioned `Marketplace — Service Health & Transactions` loaded automatically with live `UP`, RPS, P95 latency, and 5xx panels
- **Correlation ID tracing:** Valid UUID sent in `X-Correlation-ID` echoed identically in response header and RFC 7807 `traceId` (`Match: True`)
- **Controlled outage recovery:** `docker compose stop admin-api` -> target transitioned `down`; `docker compose start admin-api` -> recovered `up`

## 2. `DP-01` — Clean-Slate 12-Container Staging & DB Isolation (Gates `D1`, `D2`)

- **Isolated cold-boot runs (`marketplace-dp01`, `marketplace-dp01-verify`):**
  - `6/6` multi-stage `.NET 9` images built cleanly (non-root `USER app`, `.dockerignore` excludes `.env`, `docs/`, `tests/`, `tools/`)
  - `12/12` runtime containers reached `(healthy)` and `3/3` init jobs (`sqlserver-init`, `rabbitmq-init`, `inventory-seed`) exited `0` on Run 1 (~42s cold boot with system-DB `database_id <= 4` readiness check and `sqlserver-init` retry loop)
- **Health probes:** All 6 `.NET` containers returned `HTTP/1.1 200 OK` on both `/health/live` and `/health/ready`
- **Public bootstrap:** Gateway served Demo UI (`/` -> `200`) and seeded GM login (`/api/v1/auth/login` -> `200`); Redis warmed seeded price policy (`EXISTS = 1`)
- **Idempotent seeding across restart:** Counts unchanged before/after restarting `auth-api`, `inventory-api`, and `admin-api` (`Users = 5`, `ItemTemplates = 5`, `Price_Policies = 4`)
- **Least-privilege DB isolation:** Cross-DB SQL logins denied (`auth_runtime` -> `WalletDb` / `AdminAnalyticsDb`, `wallet_runtime` -> `AuthDb`, `admin_runtime` -> `AuthDb`)

## 3. `DP-02` — Public Boundary, Secret Hygiene & DB Indexing (Gate `D7`)

- **Public forwarded boundary (`X-Forwarded-For` / `X-Forwarded-Proto` / `X-Forwarded-Host`):**
  - `10/10` restricted paths blocked with `404 ROUTE_NOT_FOUND` and `Sensitive = False`: `/internal/v1/auth/users/{id}/status`, `/internal/v1/wallet/supply`, `/internal/v1/inventory/items`, `/internal/v1/marketplace/listings/active-count`, `/internal/v1/admin/price-policies/{id}`, `/metrics`, `/health/live`, `/health/ready`, `/swagger`, `/swagger/v1/swagger.json`
  - Public allowlist (`/`, `/demo-config`, `/api/v1/auth/login`) returned `200`
  - *Note:* Live `ngrok` HTTPS boundary check to be repeated alongside full Demo Dry-run.
- **Network & port exposure:** Committed `docker-compose.yml` publishes exactly `4` loopback-only (`127.0.0.1`) ports (`gateway`, `rabbitmq` UI, `prometheus`, `grafana`); zero DB/cache/internal API ports exposed
- **Internal `X-Service-Key` caller isolation:**
  - `Auth.API` (`AUTH-I01`): missing key -> `401`, wrong key -> `401`, unauthorized caller (`seeder`) -> `401`, authorized (`gateway`) -> `200`
  - `Admin.API` (`ADM-I01`): missing key -> `401`, unauthorized caller (`gateway`) -> `401`, authorized (`marketplace`) -> `200`
- **Git & static UI secret hygiene:**
  - `0` forbidden files (`.env*`, `docker-compose.override.yml`, certs/keys) tracked in Git
  - `0` live `.env` secret values matched in `git grep`
  - `0` internal key references found in `src/Gateway/Gateway.API/wwwroot/js/*.js`
  - Removed duplicate post-`app.Run()` `GoogleOptions` registration in `src/Gateway/Gateway.API/Program.cs`
- **Live SQL index verification (`AuthDb` & `AdminAnalyticsDb`):**
  - `AuthDb`: **10 indexes** verified (`Users.IX_Users_NormalizedEmail` UQ, `ExternalIdentities.IX_ExternalIdentities_Provider_ProviderSubject` UQ, `ExternalIdentities.IX_ExternalIdentities_UserId`, `RefreshTokens.IX_RefreshTokens_TokenHash` UQ, `RefreshTokens.IX_RefreshTokens_UserId_RevokedAt`, `ModerationOperations.IX_ModerationOperations_TargetUserId`, plus 4 PKs)
  - `AdminAnalyticsDb`: **13 indexes** verified (`HttpIdempotencyRecords.UX_HttpIdempotencyRecords_ScopeKey` UQ, `Market_Daily_Summaries.IX_Market_Daily_Summaries_TemplateId_Day`, `Moderation_Actions.IX_Moderation_Actions_OperationId` UQ, `Moderation_Actions.IX_Moderation_Actions_TargetUserId`, `Price_Policy_Audits.IX_Price_Policy_Audits_TemplateId_CreatedAt`, `Trade_Facts.IX_Trade_Facts_CompletedAt`, `Trade_Facts.IX_Trade_Facts_TemplateId_CompletedAt`, plus 6 PKs)

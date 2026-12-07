# SOA P2P Multi-Game Item Marketplace

A microservices-based Peer-to-Peer (P2P) multi-game virtual item marketplace built on **.NET 9**, **YARP API Gateway**, **MassTransit + RabbitMQ**, **SQL Server 2022**, **MongoDB**, **Redis**, **Prometheus**, and **Grafana**.

Core capabilities:
- **6 .NET 9 Services:** `Gateway.API`, `Auth.API`, `Wallet.API`, `Inventory.API`, `Marketplace.API`, and `Admin.API` (40 public Gateway routes, strict database-per-service ownership).
- **Custodial Escrow Vault:** Listed (`Locked`) and in-Escrow (`PendingConfirmation`) items transfer `InventoryItems.OwnerId` to a neutral system custodian (`MARKETPLACE_ESCROW_VAULT`, `00000000-0000-0000-0000-000000000099`), while `Inventories.ReservedSlots` enforces per-game capacity limits on both Seller and Buyer.
- **Multi-Game Trading & Timed Auctions:** FixedPrice listings, Timed Auctions with automated outbid hold release, 60-second Escrow confirmation window (`AwaitingConfirmation`), Customer Support dispute resolution (`Refund` / `Settle`), and cross-service **HMAC-SHA256** transfer & settlement receipt verification.

---

## 1. Prerequisites

- **Docker Desktop** (Docker Compose v2) with at least **6 GB RAM** allocated.
- **macOS (Apple Silicon M1/M2/M3/M4):** In Docker Desktop -> *Settings -> General*, enable **Use Rosetta for x86_64/amd64 emulation on Apple Silicon** so SQL Server 2022 (`platform: linux/amd64`) starts smoothly.
- *(Optional, only for running xUnit tests locally)* **.NET 9 SDK** (or .NET 10 SDK with `DOTNET_ROLL_FORWARD=Major`).

---

## 2. Quick Start (macOS, Linux & Windows)

### macOS / Linux
```bash
./run.sh
```
*(Or non-interactively: `./run.sh --rebuild` for a clean build + fresh seeded data.)*

### Windows (PowerShell / Command Prompt)
```bat
run.bat
```
*(Select `[3]` on first launch to build images and seed fresh demo data.)*

### Manual Docker Compose (Any OS)
```bash
cp .env.example .env
docker compose up -d --build
```

> **Environment & Secrets Hygiene:** Real `.env` files are excluded from Git. Running `./run.sh` or `run.bat` automatically copies `.env.example` -> `.env` with safe **local-only development defaults** so every core feature (Auth, Wallet, Multi-Game Inventory, Custodial Vault, FixedPrice, Auctions, Escrow, Disputes, HMAC Verification, Swagger, Grafana) runs immediately offline.
> To test live **Google OAuth** or **ZaloPay Sandbox**, replace `.env` with the separately provided grading `.env` file and restart with `docker compose up -d`.

---

## 3. Endpoints & Seeded Demo Accounts

Once `http://localhost:8080/health/ready` returns `200 OK`:

| Service | URL | Notes |
| :--- | :--- | :--- |
| **Demo Web UI & Gateway** | http://localhost:8080 | Single-page UI covering all 3 roles |
| **Swagger UI (OpenAPI 3.0.3)** | http://127.0.0.1:8090 | All 40 public Gateway routes |
| **Grafana Dashboard** | http://127.0.0.1:3000 | User: `admin` / Password: `GRAFANA_ADMIN_PASSWORD` in `.env` |
| **Prometheus** | http://127.0.0.1:9090 | Scrapes all 6 .NET services |
| **RabbitMQ Management** | http://127.0.0.1:15672 | User: `bootstrap` / Password: `RABBITMQ_BOOTSTRAP_PASSWORD` in `.env` |

### Seeded Accounts
All seeded accounts share `AUTH_SEED_PASSWORD` from `.env` (default in `.env.example`: `DemoPass123!`):

| Role | Email | Initial Demo State |
| :--- | :--- | :--- |
| **Player (Seller)** | `seller@marketplace.local` | Tradable & soulbound items across *Chrono Blade* and *Aether Realm* |
| **Player (Buyer)** | `buyer@marketplace.local` | Pre-funded Gem wallet for FixedPrice, Auction & Escrow testing |
| **Player (Full Bag)** | `buyer.full@marketplace.local` | 20/20 *Chrono Blade* slots (verifies `INVENTORY_FULL` Saga compensation) |
| **Customer Support** | `cs@marketplace.local` | Dispute resolution (`Refund` / `Settle`), trade trace, user moderation |
| **Platform Admin** | `admin@marketplace.local` | Multi-game management, dynamic platform fee config, GMV analytics |

---

## 4. Verifying Custodial Escrow Vault (One-Command Tools)

Both scripts automatically read `AUTH_SEED_PASSWORD` from `.env` and query live `InventoryDb` tables inside SQL Server.

| Verification Mode | macOS / Linux | Windows (PowerShell) | What It Proves |
| :--- | :--- | :--- | :--- |
| **Live SQL Snapshot** *(read-only)* | `./tools/verify-vault-custody.sh` | `.\tools\verify-vault-custody.ps1` | Shows current `InventoryItems` held by `MARKETPLACE_ESCROW_VAULT` (`...0099`) & active `ReservedSlots` |
| **Non-Destructive E2E** | `./tools/verify-vault-custody.sh --e2e` | `.\tools\verify-vault-custody.ps1 -RunE2E` | List -> `OwnerId = VAULT` (`Locked`) -> re-list blocked (`409 ITEM_LOCKED`) -> Cancel -> restored to Seller (`ReservedSlots = 0`) |
| **Full Escrow + HMAC** | `./tools/verify-vault-custody.sh --full-escrow` | `.\tools\verify-vault-custody.ps1 -FullEscrow` | List -> Vault -> `409` -> Buy -> `AwaitingConfirmation` (Vault holds item, zero Seller/Buyer overlap) -> Confirm -> Buyer owns + `AllVerified = true` |

---

## 5. Running Automated Unit Tests (47 xUnit Tests)

Run all unit & in-memory integration suites across `Admin.API.Tests`, `Wallet.API.Tests`, and `Marketplace.API.Tests`:

**macOS / Linux:**
```bash
DOTNET_ROLL_FORWARD=Major dotnet test
```

**Windows (PowerShell):**
```powershell
$env:DOTNET_ROLL_FORWARD="Major"
dotnet test
```

---

## 6. Repository Layout

```text
SOA-p2p-marketplace/
|-- src/
|   |-- Gateway/Gateway.API/          # YARP reverse proxy (40 routes) + Demo Web UI (wwwroot)
|   |-- Services/
|   |   |-- Auth.API/                 # JWT + Google OAuth + RBAC + AccountStatus
|   |   |-- Wallet.API/               # Double-entry Gem ledger, FundHolds, TaxBurn, ZaloPay, HMAC
|   |   |-- Inventory.API/            # Per-game bags, MARKETPLACE_ESCROW_VAULT custody, HMAC
|   |   |-- Marketplace.API/          # Listings, Auctions, MassTransit Saga, MongoDB CQRS read model
|   |   `-- Admin.API/                # Multi-game config, dynamic fee, CS disputes & analytics
|   `-- Shared/Marketplace.Contracts/ # Shared V1 commands, events & receipt contracts
|-- infrastructure/                   # SQL/Mongo/RabbitMQ init, Swagger YAML, Prometheus, Grafana
|-- tests/                            # 47 xUnit tests + k6 summaries + Test Execution Register
|-- tools/                            # Cross-platform Custodial Vault verification scripts (.sh / .ps1)
|-- run.sh / run.bat                  # One-command stack launchers (macOS/Linux & Windows)
`-- docker-compose.yml                # Full 13-container runtime + 4 one-shot init/seed jobs
```
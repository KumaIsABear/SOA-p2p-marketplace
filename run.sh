#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")"

if [[ ! -f ".env" ]]; then
  if [[ -f ".env.example" ]]; then
    echo "[*] .env not found - creating .env from .env.example (local demo defaults)..."
    cp .env.example .env
  else
    echo "[ERROR] Neither .env nor .env.example found in repository root." >&2
    exit 1
  fi
fi

read_env() {
  local key="$1"
  local fallback="$2"
  local line
  line="$(grep -E "^[[:space:]]*${key}=" .env | tail -n 1 || true)"
  if [[ -n "$line" ]]; then
    local val="${line#*=}"
    val="${val%$'\r'}"
    val="${val#\"}" ; val="${val%\"}"
    val="${val#\'}" ; val="${val%\'}"
    echo "${val:-$fallback}"
  else
    echo "$fallback"
  fi
}

GATEWAY_PORT="$(read_env GATEWAY_PORT 8080)"
SWAGGER_PORT="$(read_env SWAGGER_PORT 8090)"
GRAFANA_PORT="$(read_env GRAFANA_PORT 3000)"
PROMETHEUS_PORT="$(read_env PROMETHEUS_PORT 9090)"
RABBITMQ_MGMT_PORT="$(read_env RABBITMQ_MGMT_PORT 15672)"

if ! docker info >/dev/null 2>&1; then
  echo "[ERROR] Docker daemon is not running. Please start Docker Desktop and retry." >&2
  exit 1
fi

CHOICE="${1:-}"
if [[ -z "$CHOICE" ]]; then
  echo "============================================================"
  echo "      SOA P2P MARKETPLACE - DEMO LAUNCHER (macOS / Linux)"
  echo "============================================================"
  echo "  [1] Start stack (keep existing volumes/data)"
  echo "  [2] Reset volumes & start clean demo data"
  echo "  [3] Rebuild images (--build) + Reset volumes & start"
  echo "  [0] Exit"
  echo "============================================================"
  read -r -p "Select option (1 / 2 / 3 / 0): " CHOICE
fi

case "$CHOICE" in
  1|--up)
    echo "[*] Starting services..."
    docker compose up -d || { echo "[WARN] Slow cold-start detected, retrying docker compose up -d in 5s..."; sleep 5; docker compose up -d; }
    ;;
  2|--reset)
    echo "[*] Resetting database volumes and seeding fresh demo data..."
    docker compose down -v --remove-orphans
    docker compose up -d || { echo "[WARN] Slow cold-start detected, retrying docker compose up -d in 5s..."; sleep 5; docker compose up -d; }
    ;;
  3|--rebuild)
    echo "[*] Rebuilding images, resetting volumes, and starting stack..."
    docker compose down -v --remove-orphans
    docker compose up -d --build || { echo "[WARN] Slow cold-start detected, retrying docker compose up -d in 5s..."; sleep 5; docker compose up -d; }
    ;;
  0)
    exit 0
    ;;
  *)
    echo "[ERROR] Invalid option: $CHOICE" >&2
    exit 1
    ;;
esac

echo "[*] Waiting for Gateway readiness at http://localhost:${GATEWAY_PORT}/health/ready ..."
READY=0
for _ in $(seq 1 90); do
  CODE="$(curl -s -o /dev/null -w "%{http_code}" "http://localhost:${GATEWAY_PORT}/health/ready" || echo "000")"
  if [[ "$CODE" == "200" ]]; then
    READY=1
    break
  fi
  sleep 2
done

if [[ "$READY" -ne 1 ]]; then
  echo "[WARN] Gateway did not return 200 within 3 minutes. Inspect with: docker compose ps"
else
  echo "[OK] Gateway is ready. Waiting for seed jobs (inventory-seed / wallet-seed)..."
  for _ in $(seq 1 30); do
    RUNNING="$(docker compose ps --status running --services 2>/dev/null | grep -E '^(inventory-seed|wallet-seed)$' || true)"
    if [[ -z "$RUNNING" ]]; then
      break
    fi
    sleep 2
  done
  echo "[OK] System and demo seed data are ready!"
fi

echo ""
echo "============================================================"
echo "  Web Demo UI   : http://localhost:${GATEWAY_PORT}"
echo "  Swagger UI    : http://127.0.0.1:${SWAGGER_PORT}"
echo "  Grafana       : http://127.0.0.1:${GRAFANA_PORT}"
echo "  Prometheus    : http://127.0.0.1:${PROMETHEUS_PORT}"
echo "  RabbitMQ UI   : http://127.0.0.1:${RABBITMQ_MGMT_PORT}"
echo "============================================================"
echo "  Demo Admin    : admin@marketplace.local (PlatformAdmin)"
echo "  Demo CS       : cs@marketplace.local (CS)"
echo "  Demo Players  : seller / buyer / buyer.full @marketplace.local"
echo "  Seed Password : see AUTH_SEED_PASSWORD in .env"
echo "============================================================"
echo ""
echo "Custodial Vault verification:"
echo "  ./tools/verify-vault-custody.sh                (live SQL snapshot)"
echo "  ./tools/verify-vault-custody.sh --e2e          (non-destructive E2E + 409 check)"
echo "  ./tools/verify-vault-custody.sh --full-escrow  (full Escrow + HMAC proof)"
echo ""

if command -v open >/dev/null 2>&1; then
  open "http://localhost:${GATEWAY_PORT}" || true
elif command -v xdg-open >/dev/null 2>&1; then
  xdg-open "http://localhost:${GATEWAY_PORT}" >/dev/null 2>&1 || true
fi
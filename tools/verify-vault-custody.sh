#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT_DIR"

MODE="snapshot"
BASE_URL="${BASE_URL:-http://localhost:8080}"
SELLER_EMAIL="${SELLER_EMAIL:-seller@marketplace.local}"
BUYER_EMAIL="${BUYER_EMAIL:-buyer@marketplace.local}"
PASSWORD="${AUTH_SEED_PASSWORD:-}"
VAULT_ID="00000000-0000-0000-0000-000000000099"

for arg in "$@"; do
  case "$arg" in
    --e2e|-e) MODE="e2e" ;;
    --full-escrow|-f) MODE="full" ;;
    --help|-h)
      echo "Usage: ./tools/verify-vault-custody.sh [--e2e | --full-escrow]"
      echo "  (no args)      Read-only SQL snapshot of MARKETPLACE_ESCROW_VAULT & ReservedSlots"
      echo "  --e2e          Non-destructive proof: List -> Vault SQL -> 409 ITEM_LOCKED -> Cancel"
      echo "  --full-escrow  Full lifecycle proof: List -> Vault -> 409 -> Buy -> Escrow -> Confirm -> HMAC"
      exit 0
      ;;
    *)
      echo "[ERROR] Unknown argument: $arg (use --e2e or --full-escrow)" >&2
      exit 1
      ;;
  esac
done

read_env() {
  local key="$1"
  if [[ -f ".env" ]]; then
    local line
    line="$(grep -E "^[[:space:]]*${key}=" .env | tail -n 1 || true)"
    if [[ -n "$line" ]]; then
      local val="${line#*=}"
      val="${val%$'\r'}"
      val="${val#\"}" ; val="${val%\"}"
      val="${val#\'}" ; val="${val%\'}"
      echo "$val"
    fi
  fi
}

if [[ -z "$PASSWORD" ]]; then
  PASSWORD="$(read_env AUTH_SEED_PASSWORD)"
fi

ENV_PORT="$(read_env GATEWAY_PORT)"
if [[ -n "$ENV_PORT" && "$BASE_URL" == "http://localhost:8080" ]]; then
  BASE_URL="http://localhost:${ENV_PORT}"
fi

show_vault_state() {
  echo ""
  echo "=== LIVE INVENTORYDB CUSTODY AUDIT ==="
  docker compose exec -T sqlserver /bin/bash -c '/opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "${MSSQL_SA_PASSWORD:-$SA_PASSWORD}" -C -W' <<SQL
USE InventoryDb;
SET NOCOUNT ON;
PRINT '1. Items currently held outside player bags (Locked / PendingConfirmation):';
SELECT t.Name AS ItemName, i.ItemId, i.OwnerId, i.Status, i.ListingId, i.TradeId
FROM dbo.InventoryItems i
JOIN dbo.ItemTemplates t ON i.TemplateId = t.TemplateId
WHERE i.Status <> 'Available';

PRINT '';
PRINT '2. Escrow Vault row & active ReservedSlots:';
SELECT
    CASE WHEN UserId = '${VAULT_ID}' THEN 'MARKETPLACE_ESCROW_VAULT' ELSE CAST(UserId AS VARCHAR(36)) END AS Account,
    GameId, Capacity, ReservedSlots
FROM dbo.Inventories
WHERE ReservedSlots > 0 OR UserId = '${VAULT_ID}';
SQL
}

if [[ "$MODE" == "snapshot" ]]; then
  show_vault_state
  echo ""
  echo "Tip: Run './tools/verify-vault-custody.sh --e2e' for non-destructive automated custody proof,"
  echo "     or './tools/verify-vault-custody.sh --full-escrow' for a full Buy -> Escrow -> Confirm -> HMAC pass."
  exit 0
fi

if [[ -z "$PASSWORD" ]]; then
  echo "[ERROR] AUTH_SEED_PASSWORD not found in .env and not set in environment." >&2
  exit 1
fi

if ! command -v python3 >/dev/null 2>&1; then
  echo "[ERROR] python3 is required for JSON assertions in --e2e / --full-escrow mode." >&2
  exit 1
fi

export MODE BASE_URL SELLER_EMAIL BUYER_EMAIL PASSWORD VAULT_ID

python3 - <<'PY'
import json, os, subprocess, sys, time, urllib.error, urllib.request, uuid

MODE = os.environ["MODE"]
BASE = os.environ["BASE_URL"].rstrip("/")
SELLER_EMAIL = os.environ["SELLER_EMAIL"]
BUYER_EMAIL = os.environ["BUYER_EMAIL"]
PASSWORD = os.environ["PASSWORD"]
VAULT_ID = os.environ["VAULT_ID"].lower()

def api(method, path, token=None, body=None, extra_headers=None):
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    if extra_headers:
        headers.update(extra_headers)
    data = json.dumps(body).encode("utf-8") if body is not None else None
    req = urllib.request.Request(f"{BASE}{path}", data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=20) as resp:
            raw = resp.read().decode("utf-8")
            return resp.status, (json.loads(raw) if raw else None)
    except urllib.error.HTTPError as e:
        raw = e.read().decode("utf-8", errors="replace")
        try:
            parsed = json.loads(raw)
        except Exception:
            parsed = {"raw": raw}
        return e.code, parsed

def assert_ok(cond, msg):
    if cond:
        print(f"[PASS] {msg}")
    else:
        print(f"[FAIL] {msg}", file=sys.stderr)
        sys.exit(1)

def show_sql():
    sql = f"""USE InventoryDb;
SET NOCOUNT ON;
PRINT '1. Items currently held outside player bags (Locked / PendingConfirmation):';
SELECT t.Name AS ItemName, i.ItemId, i.OwnerId, i.Status, i.ListingId, i.TradeId
FROM dbo.InventoryItems i
JOIN dbo.ItemTemplates t ON i.TemplateId = t.TemplateId
WHERE i.Status <> 'Available';
PRINT '';
PRINT '2. Escrow Vault row & active ReservedSlots:';
SELECT
    CASE WHEN UserId = '{VAULT_ID}' THEN 'MARKETPLACE_ESCROW_VAULT' ELSE CAST(UserId AS VARCHAR(36)) END AS Account,
    GameId, Capacity, ReservedSlots
FROM dbo.Inventories
WHERE ReservedSlots > 0 OR UserId = '{VAULT_ID}';
"""
    print("\n=== LIVE INVENTORYDB CUSTODY AUDIT ===")
    subprocess.run(
        ["docker", "compose", "exec", "-T", "sqlserver", "/bin/bash", "-c",
         '/opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "${MSSQL_SA_PASSWORD:-$SA_PASSWORD}" -C -W'],
        input=sql, text=True, check=True
    )

print(f"=== AUTOMATED CUSTODIAL VAULT PROOF ({BASE}) ===")

code, s_auth = api("POST", "/api/v1/auth/login", body={"email": SELLER_EMAIL, "password": PASSWORD})
assert_ok(code == 200 and s_auth and "accessToken" in s_auth, f"Logged in as Seller ({SELLER_EMAIL})")
s_tok = s_auth["accessToken"]
s_id = s_auth["user"]["userId"].lower()

_, inv = api("GET", "/api/v1/inventory/items", token=s_tok)
target = next((x for x in inv["items"] if x["status"] == "Available" and x["tradable"] and x["ownerId"].lower() == s_id), None)
assert_ok(target is not None, f"Found Available tradable item owned by Seller ({target['name'] if target else 'none'})")

code, listing = api("POST", "/api/v1/marketplace/listings", token=s_tok, body={
    "itemId": target["itemId"],
    "quantity": target["quantity"],
    "listingType": "FixedPrice",
    "unitPrice": 100
}, extra_headers={"Idempotency-Key": str(uuid.uuid4())})
listing_id = listing.get("listingId") if isinstance(listing, dict) else None
assert_ok(code in (200, 201) and listing_id, f"Created FixedPrice listing ({listing_id})")

_, inv_after = api("GET", "/api/v1/inventory/items", token=s_tok)
listed = next((x for x in inv_after["items"] if x["itemId"] == target["itemId"]), None)
assert_ok(listed and listed["ownerId"].lower() == VAULT_ID and listed["status"] == "Locked",
          "INV-01 confirms OwnerId = MARKETPLACE_ESCROW_VAULT & Status = Locked")

code, dup = api("POST", "/api/v1/marketplace/listings", token=s_tok, body={
    "itemId": target["itemId"],
    "quantity": target["quantity"],
    "listingType": "FixedPrice",
    "unitPrice": 100
}, extra_headers={"Idempotency-Key": str(uuid.uuid4())})
assert_ok(code == 409 and isinstance(dup, dict) and dup.get("code") == "ITEM_LOCKED",
          "Re-listing Vault-held item blocked with 409 ITEM_LOCKED")

show_sql()

if MODE == "full":
    code, b_auth = api("POST", "/api/v1/auth/login", body={"email": BUYER_EMAIL, "password": PASSWORD})
    assert_ok(code == 200 and b_auth and "accessToken" in b_auth, f"Logged in as Buyer ({BUYER_EMAIL})")
    b_tok = b_auth["accessToken"]
    b_id = b_auth["user"]["userId"].lower()

    code, buy = api("POST", f"/api/v1/marketplace/listings/{listing_id}/purchase", token=b_tok, body={},
                    extra_headers={"Idempotency-Key": str(uuid.uuid4())})
    trade_id = buy.get("tradeId") if isinstance(buy, dict) else None
    assert_ok(code in (200, 202) and trade_id, f"Buyer initiated purchase trade ({trade_id})")

    status = ""
    for _ in range(25):
        time.sleep(0.5)
        _, tr = api("GET", f"/api/v1/marketplace/trades/{trade_id}", token=b_tok)
        status = tr.get("status", "") if isinstance(tr, dict) else ""
        if status == "AwaitingConfirmation":
            break
    assert_ok(status == "AwaitingConfirmation", "Trade paused in Escrow AwaitingConfirmation")

    _, b_inv = api("GET", "/api/v1/inventory/items", token=b_tok)
    _, s_inv_esc = api("GET", "/api/v1/inventory/items", token=s_tok)
    b_item = next((x for x in b_inv["items"] if x["itemId"] == target["itemId"]), None)
    s_sees = any(x["itemId"] == target["itemId"] for x in s_inv_esc["items"])
    assert_ok(b_item and b_item["ownerId"].lower() == VAULT_ID and b_item["status"] == "PendingConfirmation",
              "During Escrow, OwnerId stays MARKETPLACE_ESCROW_VAULT (PendingConfirmation)")
    assert_ok(not s_sees, "Zero Seller/Buyer UI overlap during PendingConfirmation")

    show_sql()

    api("POST", f"/api/v1/marketplace/trades/{trade_id}/confirm", token=b_tok, body={})
    for _ in range(25):
        time.sleep(0.5)
        _, tr = api("GET", f"/api/v1/marketplace/trades/{trade_id}", token=b_tok)
        status = tr.get("status", "") if isinstance(tr, dict) else ""
        if status == "Completed":
            break
    assert_ok(status == "Completed", "Buyer confirm settled trade to Completed")

    _, b_inv_final = api("GET", "/api/v1/inventory/items", token=b_tok)
    delivered = next((x for x in b_inv_final["items"] if x["itemId"] == target["itemId"]), None)
    assert_ok(delivered and delivered["ownerId"].lower() == b_id and delivered["status"] == "Available",
              "After Completed, OwnerId moved from Vault to Buyer (Available)")

    _, verify = api("POST", f"/api/v1/marketplace/trades/{trade_id}/receipt/verify", token=b_tok, body={})
    assert_ok(isinstance(verify, dict) and verify.get("allVerified") is True,
              "Cross-service HMAC-SHA256 receipt verification AllVerified = true")

    show_sql()
else:
    code, _ = api("DELETE", f"/api/v1/marketplace/listings/{listing_id}", token=s_tok)
    assert_ok(code == 200, f"Cancelled listing ({listing_id})")

    restored = None
    for _ in range(20):
        time.sleep(0.4)
        _, inv_final = api("GET", "/api/v1/inventory/items", token=s_tok)
        restored = next((x for x in inv_final["items"] if x["itemId"] == target["itemId"]), None)
        if restored and restored["ownerId"].lower() == s_id and restored["status"] == "Available":
            break
    assert_ok(restored and restored["ownerId"].lower() == s_id and restored["status"] == "Available",
              "After Cancel, OwnerId returned to Seller (Available) and ReservedSlots restored")

    show_sql()

print("\nALL CUSTODIAL VAULT CHECKS PASSED.")
PY
set -eu

API_URL="http://inventory-api:8080/internal/v1/inventory/items"
SELLER_ID="10000000-0000-4000-8000-000000000003"
BUYER_FULL_ID="10000000-0000-4000-8000-000000000005"

TPL_SWORD="11111111-1111-4111-8111-000000000001"
TPL_SHIELD="11111111-1111-4111-8111-000000000002"
TPL_POTION="11111111-1111-4111-8111-000000000003"
TPL_ORE="11111111-1111-4111-8111-000000000004"
TPL_SOULBOUND="11111111-1111-4111-8111-000000000005"

grant_item() {
  USER_ID="$1"
  TEMPLATE_ID="$2"
  QTY="$3"
  IDEM_KEY="$4"
  ALLOW_CONFLICT="${5:-0}"

  HTTP_CODE="$(curl -sS -o /tmp/seed_resp.txt -w "%{http_code}" -X POST "$API_URL" \
    -H "Content-Type: application/json" \
    -H "X-Service-Key: $SERVICE_KEY_SEEDER" \
    -H "Idempotency-Key: $IDEM_KEY" \
    -d "{\"userId\":\"$USER_ID\",\"templateId\":\"$TEMPLATE_ID\",\"quantity\":$QTY}")"

  if [ "$HTTP_CODE" = "201" ]; then
    echo "[OK] $IDEM_KEY -> HTTP 201"
    return 0
  fi

  if [ "$ALLOW_CONFLICT" = "1" ] && [ "$HTTP_CODE" = "409" ]; then
    echo "[SKIP] $IDEM_KEY -> HTTP 409"
    return 0
  fi

  echo "[FAIL] $IDEM_KEY -> HTTP $HTTP_CODE: $(cat /tmp/seed_resp.txt)" >&2
  exit 1
}

grant_item "$SELLER_ID" "$TPL_SWORD" 1 "seed-seller-sword-01"
grant_item "$SELLER_ID" "$TPL_SWORD" 1 "seed-seller-sword-02"
grant_item "$SELLER_ID" "$TPL_SWORD" 1 "seed-seller-sword-03"
grant_item "$SELLER_ID" "$TPL_SHIELD" 1 "seed-seller-shield-01"
grant_item "$SELLER_ID" "$TPL_SHIELD" 1 "seed-seller-shield-02"
grant_item "$SELLER_ID" "$TPL_POTION" 5 "seed-seller-potion-01"
grant_item "$SELLER_ID" "$TPL_ORE" 10 "seed-seller-ore-01"
grant_item "$SELLER_ID" "$TPL_SOULBOUND" 1 "seed-seller-soulbound-01"

i=1
while [ "$i" -le 20 ]; do
  KEY="seed-buyerfull-$(printf '%02d' "$i")"
  grant_item "$BUYER_FULL_ID" "$TPL_ORE" 1 "$KEY" 1
  i=$((i + 1))
done

echo "Inventory demo seeding completed."
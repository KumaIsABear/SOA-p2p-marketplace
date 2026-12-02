#!/bin/sh
set -eu

API_URL="${API_URL:-http://inventory-api:8080/internal/v1/inventory/items}"

# Seeded user IDs (from AuthDbSeeder.cs)
SELLER_ID="10000000-0000-4000-8000-000000000003"       # seller@marketplace.local
BUYER_FULL_ID="10000000-0000-4000-8000-000000000005"   # buyer.full@marketplace.local

# Game A: Chrono Blade (20000000-0000-4000-8000-000000000001) templates (from ItemTemplateSeeder.cs)
TPL_CHRONO_LONGSWORD="11111111-1111-4111-8111-000000000001"  # CB_LONGSWORD_01 | Longsword (Tradable: true)
TPL_AEGIS_SHIELD="11111111-1111-4111-8111-000000000002"      # CB_SHIELD_01    | Aegis Knight Shield (Tradable: true)
TPL_HEALING_POTION="11111111-1111-4111-8111-000000000003"    # CB_POTION_01    | Greater Healing Potion (Tradable: true)
TPL_STARLIGHT_ORE="11111111-1111-4111-8111-000000000004"     # CB_ORE_01       | Starlight Ore (Tradable: true)
TPL_SOULBOUND_BLADE="11111111-1111-4111-8111-000000000005"   # CB_SOULBOUND_01 | Soulbound Starter Blade (Tradable: false)

# Game B: Aether Realm (20000000-0000-4000-8000-000000000002) templates (from ItemTemplateSeeder.cs)
TPL_AETHER_LONGSWORD="11111111-1111-4111-8111-000000000006"  # AR_LONGSWORD_01 | Longsword (Tradable: true)
TPL_FROST_STAFF="11111111-1111-4111-8111-000000000007"       # AR_STAFF_01     | Frost Crystal Staff (Tradable: true)

json_escape() {
  printf '%s' "$1" | sed 's/\\/\\\\/g; s/"/\\"/g'
}

grant_item() {
  USER_ID="$1"
  TEMPLATE_ID="$2"
  QTY="$3"
  IDEM_KEY="$4"
  METADATA_JSON="${5:-}"
  ALLOW_CONFLICT="${6:-0}"

  if [ -n "$METADATA_JSON" ]; then
    ESCAPED_META="$(json_escape "$METADATA_JSON")"
    PAYLOAD="{\"userId\":\"$USER_ID\",\"templateId\":\"$TEMPLATE_ID\",\"quantity\":$QTY,\"itemMetadataJson\":\"$ESCAPED_META\"}"
  else
    PAYLOAD="{\"userId\":\"$USER_ID\",\"templateId\":\"$TEMPLATE_ID\",\"quantity\":$QTY}"
  fi

  HTTP_CODE="$(curl -sS -o /tmp/seed_resp.txt -w "%{http_code}" -X POST "$API_URL" \
    -H "Content-Type: application/json" \
    -H "X-Service-Key: $SERVICE_KEY_SEEDER" \
    -H "Idempotency-Key: $IDEM_KEY" \
    -d "$PAYLOAD")"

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

# ==============================================================================
# Scenario 1 & 2: Demo Seller (seller@marketplace.local) — Multi-Game Inventory
# ==============================================================================

# --- Game A: Chrono Blade (7/20 slots) ---
# Two Chrono Blade Longswords (distinct metadata vs Aether Realm Longswords)
grant_item "$SELLER_ID" "$TPL_CHRONO_LONGSWORD" 1 "seed-v2-seller-cb-longsword-01" \
  '{"displayName":"Chrono Edge Longsword +9","weaponType":"Longsword","rarity":"Epic","element":"Chrono","attack":245,"critRate":18.5,"enchantLevel":9,"durability":"100/100","origin":"Clocktower Raid Drop","socketGems":["Temporal Ruby","Haste Opal"]}'

grant_item "$SELLER_ID" "$TPL_CHRONO_LONGSWORD" 1 "seed-v2-seller-cb-longsword-02" \
  '{"displayName":"Tempered Chrono Longsword +5","weaponType":"Longsword","rarity":"Rare","element":"Steel","attack":172,"critRate":9.0,"enchantLevel":5,"durability":"94/100","origin":"Ironforge Smithy","socketGems":["Quartz Shard"]}'

# Shields, Potions, Ores for FixedPrice & Auction demos
grant_item "$SELLER_ID" "$TPL_AEGIS_SHIELD" 1 "seed-v2-seller-cb-shield-01" \
  '{"displayName":"Aegis Bulwark Shield +7","armorType":"Heavy Shield","rarity":"Epic","element":"Light","defense":190,"blockRate":32.0,"enchantLevel":7,"durability":"110/110","origin":"Citadel Guardian Drop"}'

grant_item "$SELLER_ID" "$TPL_AEGIS_SHIELD" 1 "seed-v2-seller-cb-shield-02" \
  '{"displayName":"Vanguard Aegis Shield +3","armorType":"Heavy Shield","rarity":"Rare","element":"Iron","defense":135,"blockRate":22.5,"enchantLevel":3,"durability":"88/100","origin":"Royal Armory"}'

grant_item "$SELLER_ID" "$TPL_HEALING_POTION" 5 "seed-v2-seller-cb-potion-01" \
  '{"displayName":"Greater Healing Potion","itemType":"Consumable","rarity":"Uncommon","restoreHp":1200,"cooldownSeconds":15,"tier":3,"origin":"Alchemist Guild"}'

grant_item "$SELLER_ID" "$TPL_STARLIGHT_ORE" 10 "seed-v2-seller-cb-ore-01" \
  '{"displayName":"Refined Starlight Ore","itemType":"Crafting Material","rarity":"Rare","purity":96,"grade":"A+","mineZone":"Astral Crater","usage":"Weapon Enchanting"}'

# Scenario 2: Non-tradable item (Tradable = false) to verify lock/listing rejection
grant_item "$SELLER_ID" "$TPL_SOULBOUND_BLADE" 1 "seed-v2-seller-cb-soulbound-01" \
  '{"displayName":"Soulbound Starter Blade","weaponType":"Sword","rarity":"Common","element":"None","attack":35,"critRate":2.0,"enchantLevel":0,"durability":"50/50","soulbound":true,"binding":"Bind on Pickup","origin":"Newbie Tutorial Quest"}'

# --- Game B: Aether Realm (4/20 slots) ---
# Two Aether Realm Longswords (same template name "Longsword" but totally different game & RPG stats)
grant_item "$SELLER_ID" "$TPL_AETHER_LONGSWORD" 1 "seed-v2-seller-ar-longsword-01" \
  '{"displayName":"Aetherflame Longsword +12","weaponType":"Longsword","rarity":"Legendary","element":"Aether Fire","attack":410,"magicPower":185,"critRate":27.0,"enchantLevel":12,"durability":"120/120","origin":"Celestial Rift World Boss","passiveEffect":"Aether Burn +15%"}'

grant_item "$SELLER_ID" "$TPL_AETHER_LONGSWORD" 1 "seed-v2-seller-ar-longsword-02" \
  '{"displayName":"Skyforge Aether Longsword +6","weaponType":"Longsword","rarity":"Rare","element":"Wind","attack":230,"magicPower":80,"critRate":14.0,"enchantLevel":6,"durability":"98/100","origin":"Skyforge Sanctuary","passiveEffect":"Gale Slash +8%"}'

# Frost Crystal Staves for Aether Realm FixedPrice & Auction demos
grant_item "$SELLER_ID" "$TPL_FROST_STAFF" 1 "seed-v2-seller-ar-staff-01" \
  '{"displayName":"Glacial Spire Staff +10","weaponType":"Staff","rarity":"Epic","element":"Frost","magicPower":365,"frostPenetration":24.0,"manaRegen":18,"enchantLevel":10,"durability":"105/105","origin":"Frozen Citadel Boss"}'

grant_item "$SELLER_ID" "$TPL_FROST_STAFF" 1 "seed-v2-seller-ar-staff-02" \
  '{"displayName":"Rimefrost Apprentice Staff +4","weaponType":"Staff","rarity":"Rare","element":"Frost","magicPower":195,"frostPenetration":11.5,"manaRegen":9,"enchantLevel":4,"durability":"90/100","origin":"Winter Academy Vault"}'

# ==============================================================================
# Scenario 3: Full-Inventory Buyer (buyer.full@marketplace.local)
#   - Chrono Blade: 20/20 slots FULL (tests INVENTORY_FULL saga rollback)
#   - Aether Realm:  0/20 slots EMPTY (proves (UserId, GameId) isolation)
# ==============================================================================
i=1
while [ "$i" -le 20 ]; do
  SLOT_LABEL="$(printf '%02d' "$i")"
  KEY="seed-v2-buyerfull-cb-$SLOT_LABEL"
  META="{\"displayName\":\"Starlight Ore Chunk #$SLOT_LABEL\",\"itemType\":\"Crafting Material\",\"rarity\":\"Uncommon\",\"purity\":85,\"slotIndex\":$i,\"origin\":\"Chrono Cavern\"}"
  grant_item "$BUYER_FULL_ID" "$TPL_STARLIGHT_ORE" 1 "$KEY" "$META" 1
  i=$((i + 1))
done

echo "Multi-game inventory demo seeding completed."

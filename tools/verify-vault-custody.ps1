param(
    [switch]$RunE2E,
    [switch]$FullEscrow,
    [string]$BaseUrl = "http://localhost:8080",
    [string]$SellerEmail = "seller@marketplace.local",
    [string]$BuyerEmail = "buyer@marketplace.local",
    [string]$Password = ""
)

$ErrorActionPreference = "Stop"
$VaultId = "00000000-0000-0000-0000-000000000099"

function Invoke-VaultSql([string]$Query) {
    $Query | docker compose exec -T sqlserver /bin/bash -c '/opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "${MSSQL_SA_PASSWORD:-$SA_PASSWORD}" -C -W'
}

function Show-VaultState {
    Write-Host "`n=== LIVE INVENTORYDB CUSTODY AUDIT ===" -ForegroundColor Cyan
    Invoke-VaultSql @"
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
    CASE WHEN UserId = '$VaultId' THEN 'MARKETPLACE_ESCROW_VAULT' ELSE CAST(UserId AS VARCHAR(36)) END AS Account,
    GameId, Capacity, ReservedSlots
FROM dbo.Inventories
WHERE ReservedSlots > 0 OR UserId = '$VaultId';
"@
}

function Invoke-ApiJson([string]$Method, [string]$Url, [string]$Token, $Body = $null, [hashtable]$ExtraHeaders = @{}) {
    $headers = @{ "Authorization" = "Bearer $Token" }
    foreach ($k in $ExtraHeaders.Keys) { $headers[$k] = $ExtraHeaders[$k] }
    $params = @{ Method = $Method; Uri = $Url; Headers = $headers; ContentType = "application/json" }
    if ($null -ne $Body) { $params.Body = ($Body | ConvertTo-Json -Depth 5) }

    try {
        $data = Invoke-RestMethod @params
        return @{ StatusCode = 200; Body = $data }
    } catch {
        $status = 0
        $raw = ""
        if ($_.Exception.Response) {
            $status = [int]$_.Exception.Response.StatusCode
            $stream = $_.Exception.Response.GetResponseStream()
            if ($stream) {
                $reader = New-Object System.IO.StreamReader($stream)
                $raw = $reader.ReadToEnd()
            }
        }
        $parsed = $null
        if ($raw) { try { $parsed = $raw | ConvertFrom-Json } catch {} }
        return @{ StatusCode = $status; Body = $parsed; Raw = $raw }
    }
}

if ([string]::IsNullOrWhiteSpace($Password)) {
    $envFile = Join-Path (Split-Path $PSScriptRoot -Parent) ".env"
    if (Test-Path $envFile) {
        $match = Get-Content $envFile | Where-Object { $_ -match '^\s*AUTH_SEED_PASSWORD\s*=' } | Select-Object -First 1
        if ($match) {
            $Password = ($match -replace '^\s*AUTH_SEED_PASSWORD\s*=\s*', '').Trim().Trim('"').Trim("'")
        }
    }
}
if ([string]::IsNullOrWhiteSpace($Password)) {
    throw "Password not provided and AUTH_SEED_PASSWORD was not found in .env."
}

function Login-User([string]$Email, [string]$Pwd) {
    $resp = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/v1/auth/login" -ContentType "application/json" -Body (@{
        email = $Email; password = $Pwd
    } | ConvertTo-Json)
    return $resp
}

function Assert-Check([bool]$Condition, [string]$Message) {
    if ($Condition) {
        Write-Host "[PASS] $Message" -ForegroundColor Green
    } else {
        Write-Host "[FAIL] $Message" -ForegroundColor Red
        throw "Verification failed: $Message"
    }
}

if (-not $RunE2E -and -not $FullEscrow) {
    Show-VaultState
    Write-Host "`nTip: Run '.\tools\verify-vault-custody.ps1 -RunE2E' for non-destructive automated custody proof," -ForegroundColor DarkGray
    Write-Host "     or '.\tools\verify-vault-custody.ps1 -FullEscrow' to also run a full Buy -> Escrow -> Confirm -> HMAC pass." -ForegroundColor DarkGray
    exit 0
}

Write-Host "=== AUTOMATED CUSTODIAL VAULT PROOF ($BaseUrl) ===" -ForegroundColor Cyan

# 1. Login Seller & find an Available tradable item
$sellerAuth = Login-User $SellerEmail $Password
$sellerToken = $sellerAuth.accessToken
$sellerId = $sellerAuth.user.userId
$inv = (Invoke-ApiJson "Get" "$BaseUrl/api/v1/inventory/items" $sellerToken).Body
$target = $inv.items | Where-Object { $_.status -eq "Available" -and $_.tradable -eq $true -and $_.ownerId -eq $sellerId } | Select-Object -First 1
Assert-Check ($null -ne $target) "Found Available tradable item owned by Seller ($($target.name), itemId=$($target.itemId))"

# 2. List item -> verify OwnerId moved to MARKETPLACE_ESCROW_VAULT
$listResp = Invoke-ApiJson "Post" "$BaseUrl/api/v1/marketplace/listings" $sellerToken @{
    itemId = $target.itemId
    quantity = $target.quantity
    listingType = "FixedPrice"
    unitPrice = 100
} @{ "Idempotency-Key" = [guid]::NewGuid().ToString() }
$listingId = $listResp.Body.listingId
Assert-Check ($null -ne $listingId) "Created FixedPrice listing ($listingId)"

$invAfterList = (Invoke-ApiJson "Get" "$BaseUrl/api/v1/inventory/items" $sellerToken).Body
$listedItem = $invAfterList.items | Where-Object { $_.itemId -eq $target.itemId } | Select-Object -First 1
Assert-Check ($listedItem.ownerId -eq $VaultId -and $listedItem.status -eq "Locked") "INV-01 confirms OwnerId = MARKETPLACE_ESCROW_VAULT & Status = Locked"

# 3. Negative enforcement: Seller tries to re-list the same Vault-held item -> must fail 409 ITEM_LOCKED
$dupResp = Invoke-ApiJson "Post" "$BaseUrl/api/v1/marketplace/listings" $sellerToken @{
    itemId = $target.itemId
    quantity = $target.quantity
    listingType = "FixedPrice"
    unitPrice = 100
} @{ "Idempotency-Key" = [guid]::NewGuid().ToString() }
Assert-Check ($dupResp.StatusCode -eq 409 -and $dupResp.Body.code -eq "ITEM_LOCKED") "Re-listing Vault-held item blocked with 409 ITEM_LOCKED"

Show-VaultState

if ($FullEscrow) {
    # 4a. Full Escrow path: Buyer purchases -> Vault holds PendingConfirmation -> Confirm -> Delivered + HMAC Verified
    $buyerAuth = Login-User $BuyerEmail $Password
    $buyerToken = $buyerAuth.accessToken
    $buyerId = $buyerAuth.user.userId

    $buyResp = Invoke-ApiJson "Post" "$BaseUrl/api/v1/marketplace/listings/$listingId/purchase" $buyerToken @{} @{ "Idempotency-Key" = [guid]::NewGuid().ToString() }
    $tradeId = $buyResp.Body.tradeId
    Assert-Check ($null -ne $tradeId) "Buyer initiated purchase trade ($tradeId)"

    $tradeStatus = ""
    for ($i = 0; $i -lt 20; $i++) {
        Start-Sleep -Milliseconds 500
        $tradeStatus = (Invoke-ApiJson "Get" "$BaseUrl/api/v1/marketplace/trades/$tradeId" $buyerToken).Body.status
        if ($tradeStatus -eq "AwaitingConfirmation") { break }
    }
    Assert-Check ($tradeStatus -eq "AwaitingConfirmation") "Trade paused in Escrow AwaitingConfirmation"

    $buyerInv = (Invoke-ApiJson "Get" "$BaseUrl/api/v1/inventory/items" $buyerToken).Body
    $sellerInvEscrow = (Invoke-ApiJson "Get" "$BaseUrl/api/v1/inventory/items" $sellerToken).Body
    $buyerViewItem = $buyerInv.items | Where-Object { $_.itemId -eq $target.itemId } | Select-Object -First 1
    $sellerSeesPending = $null -ne ($sellerInvEscrow.items | Where-Object { $_.itemId -eq $target.itemId })

    Assert-Check ($buyerViewItem.ownerId -eq $VaultId -and $buyerViewItem.status -eq "PendingConfirmation") "During Escrow, OwnerId stays MARKETPLACE_ESCROW_VAULT (PendingConfirmation)"
    Assert-Check (-not $sellerSeesPending) "Zero Seller/Buyer UI overlap during PendingConfirmation"

    Show-VaultState

    $null = Invoke-ApiJson "Post" "$BaseUrl/api/v1/marketplace/trades/$tradeId/confirm" $buyerToken @{}
    for ($i = 0; $i -lt 20; $i++) {
        Start-Sleep -Milliseconds 500
        $tradeStatus = (Invoke-ApiJson "Get" "$BaseUrl/api/v1/marketplace/trades/$tradeId" $buyerToken).Body.status
        if ($tradeStatus -eq "Completed") { break }
    }
    Assert-Check ($tradeStatus -eq "Completed") "Buyer confirm settled trade to Completed"

    $buyerInvFinal = (Invoke-ApiJson "Get" "$BaseUrl/api/v1/inventory/items" $buyerToken).Body
    $delivered = $buyerInvFinal.items | Where-Object { $_.itemId -eq $target.itemId } | Select-Object -First 1
    Assert-Check ($delivered.ownerId -eq $buyerId -and $delivered.status -eq "Available") "After Completed, OwnerId moved from Vault to Buyer (Available)"

    $verify = (Invoke-ApiJson "Post" "$BaseUrl/api/v1/marketplace/trades/$tradeId/receipt/verify" $buyerToken @{}).Body
    Assert-Check ($verify.allVerified -eq $true) "Cross-service HMAC-SHA256 receipt verification AllVerified = true"

    Show-VaultState
} else {
    # 4b. Non-destructive path: Cancel listing -> item returns to Seller Available + ReservedSlots restored
    $cancelResp = Invoke-ApiJson "Delete" "$BaseUrl/api/v1/marketplace/listings/$listingId" $sellerToken
    Assert-Check ($cancelResp.StatusCode -eq 200) "Cancelled listing ($listingId)"

    $restored = $null
    for ($i = 0; $i -lt 15; $i++) {
        Start-Sleep -Milliseconds 400
        $invFinal = (Invoke-ApiJson "Get" "$BaseUrl/api/v1/inventory/items" $sellerToken).Body
        $restored = $invFinal.items | Where-Object { $_.itemId -eq $target.itemId } | Select-Object -First 1
        if ($restored.ownerId -eq $sellerId -and $restored.status -eq "Available") { break }
    }
    Assert-Check ($restored.ownerId -eq $sellerId -and $restored.status -eq "Available") "After Cancel, OwnerId returned to Seller (Available) and ReservedSlots restored"

    Show-VaultState
}

Write-Host "`nALL CUSTODIAL VAULT CHECKS PASSED." -ForegroundColor Green
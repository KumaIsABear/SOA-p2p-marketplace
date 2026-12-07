import {
  DTO_MAPPERS,
  ENDPOINTS,
  apiRequest,
  closeModal,
  escapeHtml,
  fetchGamesCatalog,
  formatCountdown,
  formatDateTime,
  formatGem,
  gameBadge,
  getCachedGames,
  getGameName,
  getSession,
  getTemplateInfo,
  getTemplateName,
  getUserLabel,
  listingTypeBadge,
  newUuid,
  openInspectModal,
  openModal,
  openReceiptModal,
  problemMessage,
  renderIdChip,
  renderProblemAlert,
  showToast,
  statusBadge,
} from "./api.js";

const SAGA_MAIN_STEPS = [
  { key: "HoldingFunds", label: "1. HoldingFunds" },
  { key: "Transferring", label: "2. Transferring" },
  { key: "AwaitingConfirmation", label: "3. Awaiting Confirmation" },
  { key: "Settling", label: "4. Settling" },
  { key: "Finalizing", label: "5. Finalizing" },
  { key: "Completed", label: "6. Completed" },
];

const SAGA_COMP_STEPS = [
  { key: "ReversingItem", label: "Bồi hoàn: ReversingItem" },
  { key: "ReleasingFunds", label: "Bồi hoàn: ReleasingFunds" },
  { key: "Failed", label: "Kết thúc: Failed" },
];

const LISTING_STATUSES = ["Active", "PendingLock", "Processing", "Sold", "Cancelled", "Expired", "CreateFailed"];
const TRADE_STATUSES = [
  "AwaitingConfirmation",
  "Disputed",
  "HoldingFunds",
  "Transferring",
  "Settling",
  "Finalizing",
  "ReversingItem",
  "ReleasingFunds",
  "Completed",
  "Failed",
];

function computeFeeBigInt(gross) {
  try {
    const g = BigInt(String(gross ?? 0));
    if (g <= 0n) return 0n;
    const raw = (g * 500n) / 10000n;
    return raw < 5n ? (g < 5n ? g : 5n) : raw;
  } catch {
    return 0n;
  }
}

function getMetadataDisplayName(item) {
  try {
    if (!item?.itemMetadataJson) return "";
    const parsed = JSON.parse(item.itemMetadataJson);
    return typeof parsed?.displayName === "string" ? parsed.displayName : "";
  } catch {
    return "";
  }
}

function getMinRequiredBid(listing) {
  if (!listing) return 1;
  if (Number(listing.bidCount || 0) === 0) {
    return Math.max(1, Number(listing.startingPrice || listing.grossGem || 1));
  }
  const current = Number(listing.currentHighestBid ?? listing.startingPrice ?? 0);
  const inc = Math.max(1, Number(listing.minBidIncrement || 1));
  return current + inc;
}

function getDualCustodyState(status) {
  switch (String(status || "")) {
    case "HoldingFunds":
      return {
        moneyBadge: "badge-warning",
        moneyLabel: "HoldingFunds (Wallet.API)",
        moneyDesc: "Wallet.API is locking Buyer Gems in FundHolds.",
        itemBadge: "badge-warning",
        itemLabel: "Vault Custody (Locked)",
        itemDesc: "OwnerId = MARKETPLACE_ESCROW_VAULT (ItemLocks = Locked); awaiting transfer.",
      };
    case "Transferring":
      return {
        moneyBadge: "badge-warning",
        moneyLabel: "Held (FundHolds)",
        moneyDesc: "Buyer funds are locked in HoldBalance; Seller has not been paid.",
        itemBadge: "badge-info",
        itemLabel: "Vault Transferring",
        itemDesc: "Inventory.API is validating ItemLock in MARKETPLACE_ESCROW_VAULT and signing TransferReceipt HMAC.",
      };
    case "AwaitingConfirmation":
      return {
        moneyBadge: "badge-warning",
        moneyLabel: "Escrow Held (Wallet.API)",
        moneyDesc: "Wallet.API holds Buyer Gems in FundHolds; Seller has not received payout.",
        itemBadge: "badge-purple",
        itemLabel: "Vault Escrow (PendingConfirmation)",
        itemDesc: "OwnerId stays MARKETPLACE_ESCROW_VAULT; Buyer can Inspect item while ReservedSlots guards both bags.",
      };
    case "Disputed":
      return {
        moneyBadge: "badge-danger",
        moneyLabel: "Frozen (Disputed)",
        moneyDesc: "AutoConfirm paused; Buyer funds remain frozen pending CS Refund/Settle.",
        itemBadge: "badge-danger",
        itemLabel: "Vault Frozen (PendingConfirmation)",
        itemDesc: "OwnerId stays MARKETPLACE_ESCROW_VAULT pending CS HMAC receipt review.",
      };
    case "Settling":
      return {
        moneyBadge: "badge-info",
        moneyLabel: "Settling (TaxBurn)",
        moneyDesc: "Wallet.API is burning TaxBurn fee and crediting SellerNetGem.",
        itemBadge: "badge-purple",
        itemLabel: "Vault Awaiting Settlement",
        itemDesc: "OwnerId stays MARKETPLACE_ESCROW_VAULT until SettlementReceipt HMAC commits.",
      };
    case "Finalizing":
      return {
        moneyBadge: "badge-success",
        moneyLabel: "Settled (HMAC Signed)",
        moneyDesc: "SettlementReceipt signed and recorded in WalletDb.",
        itemBadge: "badge-info",
        itemLabel: "Releasing From Vault",
        itemDesc: "Inventory.API is transferring OwnerId from MARKETPLACE_ESCROW_VAULT to Buyer.",
      };
    case "Completed":
      return {
        moneyBadge: "badge-success",
        moneyLabel: "Settled (Completed)",
        moneyDesc: "Seller credited SellerNetGem; TaxBurn permanently burned.",
        itemBadge: "badge-success",
        itemLabel: "Delivered (OwnerId = Buyer)",
        itemDesc: "OwnerId moved from MARKETPLACE_ESCROW_VAULT to Buyer (Available); ReservedSlots released.",
      };
    case "ReversingItem":
      return {
        moneyBadge: "badge-warning",
        moneyLabel: "Held (Pending Reverse)",
        moneyDesc: "Buyer hold waits for Inventory.API reversal before refund.",
        itemBadge: "badge-warning",
        itemLabel: "Reversing Escrow",
        itemDesc: "Inventory.API is reverting item to Locked in MARKETPLACE_ESCROW_VAULT and freeing Buyer ReservedSlot.",
      };
    case "ReleasingFunds":
      return {
        moneyBadge: "badge-warning",
        moneyLabel: "Releasing Hold",
        moneyDesc: "Wallet.API is releasing HoldBalance back to Buyer AvailableBalance.",
        itemBadge: "badge-info",
        itemLabel: "Escrow Reversed",
        itemDesc: "Item reverted safely to Vault (FixedPrice Active) or unlocked back to Seller (Auction Expired).",
      };
    default:
      return {
        moneyBadge: "badge-muted",
        moneyLabel: "Released (Hold = 0)",
        moneyDesc: "Buyer HoldBalance returned to 0.",
        itemBadge: "badge-muted",
        itemLabel: "Custody Restored",
        itemDesc: "Item remains in Vault for active FixedPrice listings or returned to Seller Available for expired Auctions.",
      };
  }
}
export function createMarketplaceModule(appCtx) {
  const panel = document.getElementById("panel-marketplace");

  const state = {
    subTab: "catalog", // catalog | mine | history
    filters: { q: "", gameId: "", listingType: "", minPrice: "", maxPrice: "", sort: "newest" },
    catalog: { items: [], page: 1, pageSize: 12, totalCount: 0 },
    mine: { items: [], status: "Active", page: 1, pageSize: 15, totalCount: 0 },
    history: { items: [], side: "all", status: "all", page: 1, pageSize: 15, totalCount: 0 },
    buyIdemKey: newUuid(),
    countdownTimer: null,
    autoRefreshTriggered: new Set(),
  };

  function startCountdownTicker() {
    if (state.countdownTimer) return;
    state.countdownTimer = setInterval(updateVisibleCountdowns, 1000);
  }

  function updateVisibleCountdowns() {
    const nodes = document.querySelectorAll("[data-countdown-iso]");
    if (nodes.length === 0) return;

    const nowMs = Date.now();
    let shouldTriggerRefresh = false;

    nodes.forEach((el) => {
      const iso = el.dataset.countdownIso;
      const mode = el.dataset.countdownMode || "auction"; // auction | confirm
      const key = `${mode}:${el.dataset.countdownKey || iso}`;
      const cd = formatCountdown(iso, nowMs);

      el.classList.remove("urgent", "expired");
      if (cd.expired) {
        el.classList.add("expired");
        el.textContent = mode === "confirm" ? "⏳ Đang tự động xác nhận..." : "⏳ Đang chốt phiên...";
        if (!state.autoRefreshTriggered.has(key)) {
          state.autoRefreshTriggered.add(key);
          shouldTriggerRefresh = true;
        }
      } else {
        if (cd.urgent) el.classList.add("urgent");
        el.textContent = mode === "confirm" ? `⏱ Auto-confirm: ${cd.text}` : `⏱ ${cd.text}`;
      }
    });

    if (shouldTriggerRefresh && appCtx.getActiveTab() === "marketplace") {
      setTimeout(() => {
        if (appCtx.getActiveTab() === "marketplace") {
          loadCurrentSubTab();
        }
      }, 2200);
    }
  }

  async function loadCurrentSubTab() {
    if (!getSession().isAuthenticated) {
      state.catalog.items = [];
      state.mine.items = [];
      state.history.items = [];
      render();
      return;
    }

    await fetchGamesCatalog();

    if (state.subTab === "catalog") {
      const res = await apiRequest(ENDPOINTS.listings, {
        query: {
          q: state.filters.q,
          gameId: state.filters.gameId,
          listingType: state.filters.listingType,
          minPrice: state.filters.minPrice,
          maxPrice: state.filters.maxPrice,
          sort: state.filters.sort,
          page: state.catalog.page,
          pageSize: state.catalog.pageSize,
        },
      });
      if (res.ok && res.data) {
        const d = res.data;
        state.catalog.items = Array.isArray(d.items) ? d.items.map(DTO_MAPPERS.fromListingDto) : [];
        state.catalog.totalCount = d.totalCount ?? state.catalog.items.length;
      } else if (!res.ok) {
        showToast("Lỗi tải Chợ P2P (MKT-04)", problemMessage(res), "danger");
      }
    } else if (state.subTab === "mine") {
      const res = await apiRequest(ENDPOINTS.listingsMine, {
        query: {
          status: state.mine.status === "all" ? "" : state.mine.status,
          page: state.mine.page,
          pageSize: state.mine.pageSize,
        },
      });
      if (res.ok && res.data) {
        const d = res.data;
        state.mine.items = Array.isArray(d.items) ? d.items.map(DTO_MAPPERS.fromListingDto) : [];
        state.mine.totalCount = d.totalCount ?? state.mine.items.length;
      } else if (!res.ok) {
        showToast("Lỗi tải Tin của tôi (MKT-06)", problemMessage(res), "danger");
      }
    } else if (state.subTab === "history") {
      const res = await apiRequest(ENDPOINTS.tradesMine, {
        query: {
          side: state.history.side,
          status: state.history.status === "all" ? "" : state.history.status,
          page: state.history.page,
          pageSize: state.history.pageSize,
        },
      });
      if (res.ok && res.data) {
        const d = res.data;
        state.history.items = Array.isArray(d.items) ? d.items.map(DTO_MAPPERS.fromTradeDto) : [];
        state.history.totalCount = d.totalCount ?? state.history.items.length;
      } else if (!res.ok) {
        showToast("Lỗi tải Giao dịch của tôi (MKT-07)", problemMessage(res), "danger");
      }
    }
    render();
  }

  // MKT-05 & MKT-10: Modal Chi tiết Listing SQL authoritative + Bid History
  async function openListingDetailModal(listingId, catalogSnapshot = null) {
    const body = openModal(
      "Chi tiết Listing SQL Authoritative (MKT-05)",
      `<div class="empty-placeholder"><span class="spinner"></span> Đang tải snapshot SQL...</div>`,
      { large: true }
    );
    if (!body) return;

    const [res, bidsRes] = await Promise.all([
      apiRequest(ENDPOINTS.listingDetail(listingId)),
      apiRequest(ENDPOINTS.listingBids(listingId), { retryOn401: false }),
    ]);

    if (!res.ok) {
      body.innerHTML = `${renderProblemAlert(res) || `<div class="alert alert-danger">${escapeHtml(problemMessage(res))}</div>`}`;
      return;
    }

    const sql = DTO_MAPPERS.fromListingDto(res.data || {});
    const bids = bidsRes.ok && Array.isArray(bidsRes.data) ? bidsRes.data.map(DTO_MAPPERS.fromBidDto) : [];
    const feeEst = computeFeeBigInt(sql.grossGem);
    const isAuction = sql.listingType === "Auction";
    const cd = isAuction && sql.endsAt ? formatCountdown(sql.endsAt) : null;

    body.innerHTML = `
      <div class="grid-2">
        <div class="card mb-0">
          <div class="card-header">
            <h4 class="card-title">SQL Authoritative Snapshot</h4>
            <div style="display:flex;gap:4px;">
              ${listingTypeBadge(sql.listingType)}
              ${statusBadge(sql.status)}
            </div>
          </div>
          ${
            ["Active", "Processing"].includes(sql.status)
              ? `<div class="custody-strip ${isAuction ? "custody-strip-auction" : "custody-strip-fixed"}" style="margin-bottom:10px;">
                  <span>🔒</span>
                  <span><strong>Ký gửi vật phẩm (Inventory.API):</strong> Vật phẩm đang bị khóa trong <code>MARKETPLACE_ESCROW_VAULT (ItemLocks = Locked)</code> — trưng bày công khai trên sàn, Seller không thể sử dụng hay tẩu tán${isAuction ? " và bị chặn hủy phiên khi đã có bid" : ""}.</span>
                </div>`
              : sql.status === "Sold"
                ? `<div class="custody-strip custody-strip-released" style="margin-bottom:10px;">
                    <span>✓</span>
                    <span><strong>Ký gửi vật phẩm:</strong> Đã bàn giao hoàn tất (<code>Finalized</code>) và mở khóa cho Buyer.</span>
                  </div>`
                : `<div class="custody-strip custody-strip-escrow" style="margin-bottom:10px;">
                    <span>🔓</span>
                    <span><strong>Ký gửi vật phẩm:</strong> Đã mở khóa (<code>Released</code>) và trả về kho Seller.</span>
                  </div>`
          }
          <div class="item-kv-list">
            <div class="item-kv"><span class="text-muted">listingId</span>${renderIdChip(sql.listingId || listingId)}</div>
            <div class="item-kv"><span class="text-muted">Game</span>${gameBadge(sql.gameName, sql.gameCode)}</div>
            <div class="item-kv"><span class="text-muted">Vật phẩm</span><strong>${escapeHtml(sql.itemName)} (×${escapeHtml(sql.quantity)})</strong></div>
            <div class="item-kv"><span class="text-muted">ExternalItemCode</span><code>${escapeHtml(sql.externalItemCode || "—")}</code></div>
            ${
              isAuction
                ? `
              <div class="item-kv"><span class="text-muted">Giá khởi điểm</span><span class="mono">${formatGem(sql.startingPrice)} Gem</span></div>
              <div class="item-kv"><span class="text-muted">Bước giá tối thiểu</span><span class="mono">+${formatGem(sql.minBidIncrement)} Gem</span></div>
              <div class="item-kv"><span class="text-muted">Giá cao nhất hiện tại</span><strong class="mono text-warning">${sql.currentHighestBid ? `${formatGem(sql.currentHighestBid)} Gem` : "Chưa có lượt đặt"}</strong></div>
              <div class="item-kv"><span class="text-muted">Số lượt bid (bidCount)</span><span class="badge badge-purple">${escapeHtml(sql.bidCount)} lượt</span></div>
              <div class="item-kv"><span class="text-muted">Kết thúc lúc (endsAt)</span><span>${escapeHtml(formatDateTime(sql.endsAt))} ${cd ? `<span class="countdown-pill ${cd.expired ? "expired" : cd.urgent ? "urgent" : ""}" data-countdown-iso="${escapeHtml(sql.endsAt)}" data-countdown-mode="auction" data-countdown-key="detail-${escapeHtml(sql.listingId)}">${cd.expired ? "⏳ Đang chốt phiên..." : `⏱ ${cd.text}`}</span>` : ""}</span></div>
              ${sql.highestBidderId ? `<div class="item-kv"><span class="text-muted">Người dẫn đầu</span>${renderIdChip(sql.highestBidderId, getUserLabel(sql.highestBidderId))}</div>` : ""}
            `
                : `
              <div class="item-kv"><span class="text-muted">Đơn giá (unitPrice)</span><span class="mono">${formatGem(sql.unitPrice)} Gem</span></div>
              <div class="item-kv"><span class="text-muted">Tổng giá (grossGem)</span><span class="mono text-warning">${formatGem(sql.grossGem)} Gem</span></div>
            `
            }
            <div class="item-kv"><span class="text-muted">Phí dự kiến (5% mặc định)</span><span class="mono">${formatGem(feeEst)} Gem</span></div>
            <div class="item-kv"><span class="text-muted">sellerId</span>${renderIdChip(sql.sellerId, getUserLabel(sql.sellerId))}</div>
            <div class="item-kv"><span class="text-muted">itemId</span>${renderIdChip(sql.itemId)}</div>
            <div class="item-kv"><span class="text-muted">Version</span><span class="mono">v${escapeHtml(sql.version)}</span></div>
          </div>
        </div>

        <div class="card mb-0">
          <div class="card-header">
            <h4 class="card-title">${isAuction ? `Lịch sử đặt giá — MKT-10 (${bids.length})` : "MongoDB Catalog Snapshot"}</h4>
            <span class="badge badge-info">${isAuction ? "Auction Bids" : "Read Model"}</span>
          </div>
          ${
            isAuction
              ? bids.length === 0
                ? `<div class="empty-placeholder">Chưa có lượt đặt giá nào cho phiên đấu giá này.</div>`
                : `<div class="table-wrap">
                    <table>
                      <thead>
                        <tr>
                          <th>Người đặt</th>
                          <th>Số Gem</th>
                          <th>Trạng thái</th>
                          <th>Thời gian</th>
                        </tr>
                      </thead>
                      <tbody>
                        ${bids
                          .map((b) => {
                            const lbl = getUserLabel(b.bidderId);
                            const isOutbid = String(b.status).toLowerCase() === "outbid";
                            return `
                              <tr>
                                <td>${renderIdChip(b.bidderId, lbl)}</td>
                                <td class="mono text-warning" style="font-weight:700;">${formatGem(b.amount)}</td>
                                <td>
                                  ${statusBadge(b.status)}
                                  ${isOutbid ? `<div class="text-muted" style="font-size:10.5px;">Đã nhả tiền cọc</div>` : ""}
                                </td>
                                <td style="font-size:11.5px;">${escapeHtml(formatDateTime(b.createdAt))}</td>
                              </tr>`;
                          })
                          .join("")}
                      </tbody>
                    </table>
                  </div>`
              : catalogSnapshot
                ? `<pre class="json-box">${escapeHtml(JSON.stringify(catalogSnapshot, null, 2))}</pre>`
                : `<div class="text-muted">Mở từ danh sách SQL (không có MongoDB snapshot đi kèm).</div>`
          }
        </div>
      </div>
      <div class="modal-footer">
        <button type="button" class="btn btn-sm btn-secondary" id="btnInspectFromDetail">🔍 Inspect vật phẩm</button>
        <button type="button" class="btn btn-sm btn-primary" id="btnCloseDetailModal">Đóng</button>
      </div>
    `;
    body.querySelector("#btnInspectFromDetail")?.addEventListener("click", () => openInspectModal(sql));
    body.querySelector("#btnCloseDetailModal")?.addEventListener("click", closeModal);
  }

  // MKT-09: Đặt giá đấu giá (Place Bid)
  async function placeBid(listing, amountInputVal) {
    if (!getSession().isAuthenticated) {
      showToast("Cần đăng nhập", "Hãy đăng nhập tài khoản Player trước khi đặt giá.", "warning");
      return;
    }

    const amount = Number(amountInputVal);
    const minReq = getMinRequiredBid(listing);
    const startPrice = Number(listing.startingPrice || listing.grossGem || 1);
    const inc = Math.max(1, Number(listing.minBidIncrement || 1));
    if (!Number.isInteger(amount) || amount < minReq) {
      showToast("Giá đặt không hợp lệ", `Giá đặt tối thiểu là ${formatGem(minReq)} Gem.`, "warning");
      return;
    }

    const hadPreviousBidder = Boolean(listing.highestBidderId);
    const idemKey = newUuid();

    const res = await apiRequest(ENDPOINTS.listingBids(listing.listingId), {
      method: "POST",
      idempotencyKey: idemKey,
      body: DTO_MAPPERS.toPlaceBidRequest(amount),
    });

    if (!res.ok) {
      const code = res.problem?.code || "";
      const hint = code === "BID_TOO_LOW" ? ` (tối thiểu ${formatGem(minReq)} Gem)` : "";
      showToast(`Đặt giá thất bại (MKT-09)${hint}`, problemMessage(res), "danger");
      return;
    }

    const updatedListing = res.data?.listing ? DTO_MAPPERS.fromListingDto(res.data.listing) : null;
    const outbidNote = hadPreviousBidder
      ? " Người đặt giá trước đã chuyển sang Outbid và được nhả tiền cọc tự động."
      : " Tiền cọc đã được tạm giữ (Bid Hold) trong ví.";
    showToast(
      `Đặt giá thành công: ${formatGem(amount)} Gem!`,
      `Lượt bid #${updatedListing?.bidCount ?? listing.bidCount + 1}.${outbidNote}`,
      "success",
      5200
    );

    await loadCurrentSubTab();
    appCtx.refreshTab("wallet");
  }

  // MKT-03 & MKT-08: Mua hàng FixedPrice + Live Saga Tracker
  async function buyListing(listing) {
    if (!getSession().isAuthenticated) {
      showToast("Cần đăng nhập", "Hãy đăng nhập tài khoản Buyer trước khi mua.", "warning");
      return;
    }
    const listingId = listing.listingId;
    const keyInput = panel.querySelector("#mktBuyIdemKey");
    const idemKey = (keyInput?.value || state.buyIdemKey || newUuid()).trim();
    state.buyIdemKey = idemKey;

    const res = await apiRequest(ENDPOINTS.listingBuy(listingId), {
      method: "POST",
      idempotencyKey: idemKey,
    });

    if (!res.ok) {
      showToast("Mua vật phẩm thất bại (MKT-03)", problemMessage(res), "danger");
      return;
    }

    const tradeId =
      res.data?.tradeId ||
      (res.location ? res.location.split("/").filter(Boolean).pop() : null);

    showToast(
      "Đã tiếp nhận lệnh mua (202 Accepted)",
      `TradeId: ${tradeId || "N/A"} • Gross: ${formatGem(res.data?.grossGem)} Gem`,
      "info"
    );
    if (tradeId) {
      openSagaTrackerModal(tradeId, res.data);
    } else {
      await loadCurrentSubTab();
    }
  }

  // MKT-11: Buyer xác nhận nhận hàng (Escrow release to Seller)
  async function confirmTrade(tradeId, onSuccess = null) {
    const res = await apiRequest(ENDPOINTS.tradeConfirm(tradeId), { method: "POST" });
    if (!res.ok) {
      showToast("Xác nhận nhận hàng thất bại (MKT-11)", problemMessage(res), "danger");
      return null;
    }
    showToast(
      "Đã xác nhận nhận hàng (MKT-11)",
      "Escrow đã chuyển sang Settling để giải ngân Gem cho Seller và đốt thuế TaxBurn.",
      "success"
    );
    await loadCurrentSubTab();
    appCtx.refreshTab("wallet");
    if (typeof onSuccess === "function") onSuccess(DTO_MAPPERS.fromTradeDto(res.data));
    return res.data;
  }

  // MKT-12: Buyer mở khiếu nại (Dispute)
  function openDisputeModal(tradeId, onSuccess = null) {
    const body = openModal(
      "Khiếu nại giao dịch Escrow (MKT-12)",
      `
        <div class="alert alert-warning">
          <strong>Lưu ý Escrow:</strong> Khi gửi khiếu nại, giao dịch sẽ chuyển sang trạng thái <strong>Disputed</strong>,
          tạm dừng auto-confirm và <strong>đóng băng tiền Escrow</strong> để bộ phận CS đối soát biên lai &amp; quyết định Hoàn tiền (Refund) hoặc Giải ngân (Settle).
        </div>
        <div style="margin-bottom:10px;">${renderIdChip(tradeId, "tradeId")}</div>
        <form id="disputeTradeForm">
          <div class="form-row">
            <div class="form-group">
              <label for="disputeReasonInput">Lý do khiếu nại (disputeReason, bắt buộc, tối đa 500 ký tự)</label>
              <textarea id="disputeReasonInput" rows="3" maxlength="500" required placeholder="VD: Vật phẩm nhận được sai thuộc tính enchantLevel so với mô tả..."></textarea>
            </div>
          </div>
          <div id="disputeErrorSlot"></div>
          <div class="modal-footer">
            <button type="button" id="btnCancelDispute" class="btn btn-secondary">Hủy</button>
            <button type="submit" id="btnSubmitDispute" class="btn btn-danger">Gửi Khiếu nại (Đóng băng Escrow)</button>
          </div>
        </form>
      `
    );
    if (!body) return;

    body.querySelector("#btnCancelDispute")?.addEventListener("click", closeModal);
    body.querySelector("#disputeTradeForm")?.addEventListener("submit", async (e) => {
      e.preventDefault();
      const reason = body.querySelector("#disputeReasonInput").value.trim();
      if (!reason) {
        showToast("Thiếu lý do khiếu nại", "Vui lòng nhập lý do khiếu nại.", "warning");
        return;
      }
      const btn = body.querySelector("#btnSubmitDispute");
      btn.disabled = true;

      const res = await apiRequest(ENDPOINTS.tradeDispute(tradeId), {
        method: "POST",
        body: DTO_MAPPERS.toDisputeTradeRequest(reason),
      });

      if (!res.ok) {
        btn.disabled = false;
        body.querySelector("#disputeErrorSlot").innerHTML = renderProblemAlert(res);
        showToast("Gửi khiếu nại thất bại (MKT-12)", problemMessage(res), "danger");
        return;
      }

      showToast("Đã mở khiếu nại (Disputed)", "Escrow đang đóng băng chờ CS xử lý.", "warning", 5000);
      closeModal();
      await loadCurrentSubTab();
      if (typeof onSuccess === "function") onSuccess(DTO_MAPPERS.fromTradeDto(res.data));
    });
  }

  function renderSagaMarkup(tradeId, trade) {
    const status = String(trade?.status || "HoldingFunds");
    const userId = String(getSession().user?.userId || "").toLowerCase();
    const isBuyer = Boolean(userId && trade?.buyerId && String(trade.buyerId).toLowerCase() === userId);
    const isComp = ["ReversingItem", "ReleasingFunds", "Failed"].includes(status);
    const isDisputed = status === "Disputed";
    const isAwaiting = status === "AwaitingConfirmation";
    const mainIdx = SAGA_MAIN_STEPS.findIndex((s) => s.key === status);
    const compIdx = SAGA_COMP_STEPS.findIndex((s) => s.key === status);

    const confirmCd = isAwaiting && trade?.confirmDeadlineAt ? formatCountdown(trade.confirmDeadlineAt) : null;

    return `
      <div style="display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:8px;margin-bottom:10px;">
        <div style="display:flex;flex-wrap:wrap;gap:6px;align-items:center;">
          ${renderIdChip(tradeId, "TradeId")}
          ${trade?.gameId ? gameBadge(getGameName(trade.gameId)) : ""}
        </div>
        <div style="display:flex;gap:6px;align-items:center;">
          ${statusBadge(status)}
          ${
            confirmCd
              ? `<span class="countdown-pill ${confirmCd.expired ? "expired" : confirmCd.urgent ? "urgent" : ""}" data-countdown-iso="${escapeHtml(trade.confirmDeadlineAt)}" data-countdown-mode="confirm" data-countdown-key="saga-${escapeHtml(tradeId)}">${
                  confirmCd.expired ? "⏳ Đang tự động xác nhận..." : `⏱ Auto-confirm: ${confirmCd.text}`
                }</span>`
              : ""
          }
        </div>
      </div>

      <div class="saga-track">
        ${SAGA_MAIN_STEPS.map((step, i) => {
          let cls = "";
          if (isDisputed) {
            if (i < 2) cls = "done";
            else if (i === 2) cls = "disputed";
          } else if (!isComp) {
            if (mainIdx > i || status === "Completed") cls = "done";
            else if (mainIdx === i) cls = step.key === "AwaitingConfirmation" ? "awaiting" : "current";
          } else if (i === 0) {
            cls = "done";
          }
          const label = isDisputed && step.key === "AwaitingConfirmation" ? "3. Disputed (Đóng băng)" : step.label;
          return `<div class="saga-step ${cls}">${escapeHtml(label)}</div>`;
        }).join("")}
      </div>

      ${(() => {
        const custody = getDualCustodyState(status);
        return `
        <div class="custody-dual-grid">
          <div class="custody-dual-card">
            <div class="custody-dual-head">
              <span>1. Tiền Escrow (Wallet.API)</span>
              <span class="badge ${custody.moneyBadge}">${escapeHtml(custody.moneyLabel)}</span>
            </div>
            <div class="custody-dual-desc">${escapeHtml(custody.moneyDesc)}</div>
          </div>
          <div class="custody-dual-card">
            <div class="custody-dual-head">
              <span>2. Vật phẩm Escrow (Inventory.API)</span>
              <span class="badge ${custody.itemBadge}">${escapeHtml(custody.itemLabel)}</span>
            </div>
            <div class="custody-dual-desc">${escapeHtml(custody.itemDesc)}</div>
          </div>
        </div>`;
      })()}

      ${
        isAwaiting
          ? `
        <div class="alert alert-warning">
          <div style="display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:10px;">
            <div>
              <strong>⏳ Escrow đang chờ Buyer xác nhận (AwaitingConfirmation):</strong>
              Vật phẩm đã bàn giao sang Inventory của Buyer. Hệ thống sẽ tự động xác nhận &amp; giải ngân khi hết thời hạn <code>confirmDeadlineAt</code> (${escapeHtml(formatDateTime(trade.confirmDeadlineAt))}).
            </div>
            ${
              isBuyer
                ? `<div style="display:flex;flex-wrap:wrap;gap:6px;">
                    <button type="button" class="btn btn-sm btn-secondary" data-saga-inspect="${escapeHtml(trade?.itemId || "")}" data-saga-game="${escapeHtml(trade?.gameId || "")}">🔍 Kiểm tra hàng đã giao</button>
                    <button type="button" class="btn btn-sm btn-success" data-saga-confirm="${escapeHtml(tradeId)}">✓ Xác nhận nhận hàng</button>
                    <button type="button" class="btn btn-sm btn-danger" data-saga-dispute="${escapeHtml(tradeId)}">⚠ Khiếu nại</button>
                  </div>`
                : `<span class="badge badge-muted">Chờ Buyer thao tác</span>`
            }
          </div>
        </div>`
          : ""
      }

      ${
        isDisputed
          ? `
        <div class="alert alert-danger">
          <strong>🚨 Giao dịch đang Khiếu nại (Disputed) — Escrow đang đóng băng chờ CS xử lý!</strong>
          ${trade?.disputeReason ? `<div style="margin-top:4px;">Lý do Buyer báo cáo: <em>"${escapeHtml(trade.disputeReason)}"</em></div>` : ""}
          ${trade?.disputedAt ? `<div class="text-muted" style="font-size:11.5px;margin-top:2px;">Thời điểm khiếu nại: ${escapeHtml(formatDateTime(trade.disputedAt))}</div>` : ""}
        </div>`
          : ""
      }

      ${
        isComp
          ? `
        <div class="saga-track">
          ${SAGA_COMP_STEPS.map((step, i) => {
            let cls = "";
            if (status === "Failed" && step.key === "Failed") cls = "failed";
            else if (compIdx >= i) cls = "comp";
            return `<div class="saga-step ${cls}">${escapeHtml(step.label)}</div>`;
          }).join("")}
        </div>`
          : ""
      }

      ${
        trade?.grossGem !== undefined
          ? `
        <div class="kv-grid">
          <div class="kv-cell"><div class="kv-cell-label">${isBuyer ? "Tổng thanh toán (grossGem)" : "grossGem"}</div><strong class="mono text-warning">${formatGem(trade.grossGem)} Gem</strong></div>
          ${!isBuyer ? `<div class="kv-cell"><div class="kv-cell-label">feeGem (TaxBurn)</div><strong class="mono">${formatGem(trade.feeGem)} Gem</strong></div>
          <div class="kv-cell"><div class="kv-cell-label">sellerNetGem</div><strong class="mono text-success">${formatGem(trade.sellerNetGem)} Gem</strong></div>` : ""}
          <div class="kv-cell">
            <div class="kv-cell-label">Biên lai chữ ký HMAC</div>
            <div style="display:flex;flex-wrap:wrap;gap:4px;">
              <span class="badge ${trade.hasTransferReceipt ? "badge-success" : "badge-muted"}">Transfer: ${trade.hasTransferReceipt ? "Có" : "Chưa"}</span>
              <span class="badge ${trade.hasSettlementReceipt ? "badge-success" : "badge-muted"}">Settlement: ${trade.hasSettlementReceipt ? "Có" : "Chưa"}</span>
            </div>
          </div>
        </div>`
          : ""
      }

      ${
        trade?.failureCode
          ? `<div class="alert alert-danger">
              <strong>Lỗi Saga (failureCode):</strong> <code>${escapeHtml(trade.failureCode)}</code> — Giao dịch đã kích hoạt nhánh bồi hoàn.
            </div>`
          : ""
      }

      ${
        trade?.requiresReview && !isDisputed
          ? `<div class="alert alert-warning">
              <strong>Cảnh báo requiresReview = true:</strong> Trạng thái cần CS kiểm tra ở tab CS.
            </div>`
          : ""
      }

      <div style="display:flex;justify-content:flex-end;margin-bottom:8px;">
        <button type="button" class="btn btn-xs btn-secondary" data-saga-receipt="${escapeHtml(tradeId)}" ${!trade?.hasTransferReceipt && !trade?.hasSettlementReceipt && !["AwaitingConfirmation", "Disputed", "Completed"].includes(status) ? "disabled" : ""}>
          🧾 Xem biên lai &amp; Kiểm tra xác thực
        </button>
      </div>

      <pre class="json-box">${escapeHtml(JSON.stringify(isBuyer && trade ? (({ feeGem, sellerNetGem, ...rest }) => rest)(trade) : (trade || { tradeId, status }), null, 2))}</pre>
    `;
  }

  function openSagaTrackerModal(tradeId, initialData = null) {
    let timer = null;
    const body = openModal(
      "Live Escrow & Saga Tracker (MKT-03 / MKT-08 / MKT-11..14)",
      `
        <div id="sagaLiveContainer">${renderSagaMarkup(tradeId, initialData)}</div>
        <div class="modal-footer">
          <span id="sagaPollIndicator" class="text-muted" style="margin-right:auto;font-size:12px;">
            <span class="spinner"></span> Đang poll trạng thái Escrow/Saga mỗi 2s...
          </span>
          <button type="button" id="btnSagaRefreshNow" class="btn btn-sm btn-secondary">Poll ngay</button>
          <button type="button" id="btnSagaClose" class="btn btn-sm btn-primary">Đóng</button>
        </div>
      `,
      {
        large: true,
        onClose: () => {
          if (timer) {
            clearInterval(timer);
            timer = null;
          }
        },
      }
    );

    if (!body) return;

    const wireInnerActions = () => {
      body.querySelector("[data-saga-inspect]")?.addEventListener("click", async (e) => {
        const itemId = e.currentTarget.dataset.sagaInspect;
        const gameId = e.currentTarget.dataset.sagaGame;
        const url = gameId
          ? `/api/v1/inventory/items?gameId=${encodeURIComponent(gameId)}`
          : "/api/v1/inventory/items";
        const invRes = await apiRequest(url);
        if (!invRes.ok || !invRes.data) {
          showToast("Không thể đọc kho đồ", problemMessage(invRes), "danger");
          return;
        }
        const items = invRes.data.items || invRes.data.Items || [];
        const found = items.find(
          (it) => String(it.itemId || it.ItemId || "").toLowerCase() === String(itemId || "").toLowerCase()
        );
        if (!found) {
          showToast("Chưa thấy vật phẩm trong kho", "Vui lòng đợi 1-2 giây rồi bấm lại hoặc mở tab Kho đồ.", "warning");
          return;
        }
        showToast(
          "Vật phẩm đã có trong kho Buyer",
          `Trạng thái hiện tại: ${found.status || "PendingConfirmation"} (đang khóa chờ xác nhận).`,
          "info"
        );
        openInspectModal(found);
      });
      body.querySelector("[data-saga-confirm]")?.addEventListener("click", async () => {
        await confirmTrade(tradeId, () => pollOnce());
      });
      body.querySelector("[data-saga-dispute]")?.addEventListener("click", () => {
        openDisputeModal(tradeId);
      });
      body.querySelector("[data-saga-receipt]")?.addEventListener("click", () => {
        openReceiptModal(tradeId);
      });
    };

    const pollOnce = async () => {
      const res = await apiRequest(ENDPOINTS.tradeDetail(tradeId));
      if (!res.ok || !res.data) return;

      const trade = DTO_MAPPERS.fromTradeDto(res.data);
      const container = body.querySelector("#sagaLiveContainer");
      if (container) {
        container.innerHTML = renderSagaMarkup(tradeId, trade);
        wireInnerActions();
      }

      const st = String(trade.status || "");
      const indicator = body.querySelector("#sagaPollIndicator");
      if (st === "Completed" || st === "Failed") {
        if (timer) {
          clearInterval(timer);
          timer = null;
        }
        if (indicator) {
          indicator.textContent = st === "Completed" ? "✓ Escrow & Saga hoàn tất thành công." : "✕ Saga kết thúc với trạng thái Failed.";
        }
        appCtx.refreshAllActiveData();
      } else if (st === "Disputed") {
        if (indicator) {
          indicator.textContent = "🚨 Đang Disputed — Escrow đóng băng chờ CS xử lý (vẫn poll cập nhật).";
        }
      } else if (st === "AwaitingConfirmation") {
        if (indicator) {
          indicator.innerHTML = `<span class="spinner"></span> Đang chờ Buyer xác nhận hoặc tự động xác nhận...`;
        }
      }
    };

    wireInnerActions();
    pollOnce();
    timer = setInterval(pollOnce, 2000);

    body.querySelector("#btnSagaRefreshNow")?.addEventListener("click", pollOnce);
    body.querySelector("#btnSagaClose")?.addEventListener("click", closeModal);
  }

  async function cancelListing(listingId) {
    const res = await apiRequest(ENDPOINTS.listingCancel(listingId), { method: "DELETE" });
    if (!res.ok) {
      showToast("Hủy tin thất bại (MKT-02)", problemMessage(res), "danger");
      return;
    }
    const unlockStatus = res.data?.inventoryUnlockStatus || "Pending";
    showToast("Đã hủy tin đăng bán (MKT-02)", `inventoryUnlockStatus: ${unlockStatus} (mở khóa eventual qua RabbitMQ).`, "success");
    await loadCurrentSubTab();
    appCtx.refreshTab("inventory");
  }

  function renderCatalogSubTab() {
    if (!getSession().isAuthenticated) {
      return `<div class="card"><div class="alert alert-warning mb-0">Vui lòng đăng nhập tài khoản <strong>Player</strong> để duyệt Chợ P2P (MKT-04 yêu cầu JWT role Player).</div></div>`;
    }
    const userId = String(getSession().user?.userId || "").toLowerCase();
    const gamesList = getCachedGames();
    const totalPages = Math.max(1, Math.ceil(state.catalog.totalCount / state.catalog.pageSize));

    return `
      <div class="card">
        <div class="card-header">
          <div>
            <h3 class="card-title">Duyệt Chợ P2P đa Game — FixedPrice &amp; Auction (MKT-04)</h3>
            <p class="card-subtitle">Chỉ hiển thị tin <code>Active</code> • Mua ngay qua <code>MKT-03</code> hoặc Đấu giá thời gian thực qua <code>MKT-09</code></p>
          </div>
          <button id="btnRefreshCatalog" type="button" class="btn btn-sm btn-secondary">↻ Tải lại chợ</button>
        </div>

        <div class="idem-bar">
          <label for="mktBuyIdemKey">Buy Idempotency-Key:</label>
          <input id="mktBuyIdemKey" type="text" value="${escapeHtml(state.buyIdemKey)}" />
          <button id="btnGenBuyIdem" type="button" class="btn btn-xs btn-secondary">Tạo key mới</button>
        </div>

        <form id="catalogFilterForm" class="form-row">
          <div class="form-group">
            <label for="mktQ">Từ khóa (q)</label>
            <input id="mktQ" type="text" value="${escapeHtml(state.filters.q)}" placeholder="Tên vật phẩm..." />
          </div>
          <div class="form-group" style="max-width:180px;">
            <label for="mktGame">Game</label>
            <select id="mktGame">
              <option value="">Tất cả Game</option>
              ${gamesList
                .map(
                  (g) =>
                    `<option value="${escapeHtml(g.gameId)}" ${
                      state.filters.gameId.toLowerCase() === String(g.gameId).toLowerCase() ? "selected" : ""
                    }>${escapeHtml(g.name)}</option>`
                )
                .join("")}
            </select>
          </div>
          <div class="form-group" style="max-width:160px;">
            <label for="mktListingType">Loại tin</label>
            <select id="mktListingType">
              <option value="" ${state.filters.listingType === "" ? "selected" : ""}>Tất cả</option>
              <option value="FixedPrice" ${state.filters.listingType === "FixedPrice" ? "selected" : ""}>FixedPrice</option>
              <option value="Auction" ${state.filters.listingType === "Auction" ? "selected" : ""}>Auction</option>
            </select>
          </div>
          <div class="form-group" style="max-width:115px;">
            <label for="mktMinPrice">Min Price</label>
            <input id="mktMinPrice" type="number" min="0" value="${escapeHtml(state.filters.minPrice)}" />
          </div>
          <div class="form-group" style="max-width:115px;">
            <label for="mktMaxPrice">Max Price</label>
            <input id="mktMaxPrice" type="number" min="0" value="${escapeHtml(state.filters.maxPrice)}" />
          </div>
          <div class="form-group" style="max-width:165px;">
            <label for="mktSort">Sắp xếp (sort)</label>
            <select id="mktSort">
              <option value="newest" ${state.filters.sort === "newest" ? "selected" : ""}>Mới nhất (newest)</option>
              <option value="endingSoon" ${state.filters.sort === "endingSoon" ? "selected" : ""}>Sắp hết giờ (endingSoon)</option>
              <option value="priceAsc" ${state.filters.sort === "priceAsc" ? "selected" : ""}>Giá tăng (priceAsc)</option>
              <option value="priceDesc" ${state.filters.sort === "priceDesc" ? "selected" : ""}>Giá giảm (priceDesc)</option>
            </select>
          </div>
          <button type="submit" class="btn btn-primary">Lọc</button>
        </form>

        ${
          state.catalog.items.length === 0
            ? `<div class="empty-placeholder">Chưa có tin đăng bán nào khớp bộ lọc.</div>`
            : `<div class="items-grid">
                ${state.catalog.items
                  .map((item, idx) => {
                    const isMine = userId && String(item.sellerId || "").toLowerCase() === userId;
                    const isAuction = item.listingType === "Auction";
                    const isHighestBidder = Boolean(userId && item.highestBidderId && String(item.highestBidderId).toLowerCase() === userId);
                    const metaTitle = getMetadataDisplayName(item);
                    const cd = isAuction && item.endsAt ? formatCountdown(item.endsAt) : null;
                    const minBid = isAuction ? getMinRequiredBid(item) : 0;
                    const shownPrice = isAuction ? (item.currentHighestBid ?? item.startingPrice) : item.grossGem;

                    return `
                      <div class="item-card ${isAuction ? "listing-type-auction" : "listing-type-fixed"}">
                        <div>
                          <div class="item-card-top">
                            <div>
                              <div class="item-name">${escapeHtml(metaTitle || item.itemName)} <span class="text-accent mono">×${escapeHtml(item.quantity)}</span></div>
                              ${metaTitle && metaTitle !== item.itemName ? `<div class="text-muted" style="font-size:11.5px;">Template: ${escapeHtml(item.itemName)}</div>` : ""}
                            </div>
                            ${statusBadge(item.status)}
                          </div>
                          <div class="item-meta">
                            ${gameBadge(item.gameName, item.gameCode)}
                            ${item.externalItemCode ? `<span class="badge badge-muted mono">${escapeHtml(item.externalItemCode)}</span>` : ""}
                            ${listingTypeBadge(item.listingType)}
                          </div>
                        </div>

                        <div class="item-price-block">
                          <div>
                            <div class="text-muted" style="font-size:11px;">
                              ${isAuction ? (item.bidCount > 0 ? `Giá cao nhất hiện tại (${item.bidCount} lượt bid)` : "Giá khởi điểm (chưa có bid)") : "Tổng giá (grossGem)"}
                            </div>
                            <div class="text-muted mono" style="font-size:11px;">
                              ${
                                isAuction
                                  ? `Bước giá: +${formatGem(item.minBidIncrement)} • Tối thiểu: ${formatGem(minBid)}`
                                  : `Đơn giá: ${formatGem(item.unitPrice)} / cái`
                              }
                            </div>
                          </div>
                          <span class="item-price-main">${formatGem(shownPrice)} Gem</span>
                        </div>

                        ${
                          isAuction
                            ? `
                          <div style="display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:6px;">
                            ${
                              cd
                                ? `<span class="countdown-pill ${cd.expired ? "expired" : cd.urgent ? "urgent" : ""}" data-countdown-iso="${escapeHtml(item.endsAt)}" data-countdown-mode="auction" data-countdown-key="cat-${escapeHtml(item.listingId)}">${
                                    cd.expired ? "⏳ Đang chốt phiên..." : `⏱ ${cd.text}`
                                  }</span>`
                                : `<span class="badge badge-muted">Không có endsAt</span>`
                            }
                            ${
                              isHighestBidder
                                ? `<span class="badge badge-success">★ Bạn đang dẫn đầu</span>`
                                : item.highestBidderId
                                  ? `<span class="badge badge-warning">Dẫn đầu: ${escapeHtml(getUserLabel(item.highestBidderId) || item.highestBidderId.slice(0, 8))}</span>`
                                  : `<span class="badge badge-muted">0 bids</span>`
                            }
                          </div>`
                            : ""
                        }

                        <div class="custody-strip ${isAuction ? "custody-strip-auction" : "custody-strip-fixed"}">
                          <span>🔒</span>
                          <span>${
                            isAuction
                              ? "<strong>Vật phẩm đang khóa ký gửi tại MARKETPLACE_ESCROW_VAULT (ItemLock):</strong> Đang trưng bày công khai cho phiên đấu giá — Seller không thể dùng hay rút khi có bid."
                              : "<strong>Vật phẩm đang khóa ký gửi tại MARKETPLACE_ESCROW_VAULT (ItemLock):</strong> Đã xác thực &amp; khóa sẵn sàng bàn giao Escrow."
                          }</span>
                        </div>

                        <div class="item-kv-list">
                          <div class="item-kv"><span class="text-muted">listingId</span>${renderIdChip(item.listingId)}</div>
                          <div class="item-kv"><span class="text-muted">itemId (Locked)</span>${renderIdChip(item.itemId)}</div>
                          <div class="item-kv"><span class="text-muted">sellerId</span>${renderIdChip(item.sellerId, getUserLabel(item.sellerId))}</div>
                        </div>

                        ${
                          isAuction && !isMine && !cd?.expired
                            ? `
                          <form class="bid-inline-form" data-bid-form-idx="${idx}">
                            <input type="number" min="${minBid}" step="1" value="${minBid}" aria-label="Giá đặt (Gem)" ${isHighestBidder ? "disabled" : ""} />
                            <button type="submit" class="btn btn-sm btn-primary" ${isHighestBidder ? "disabled title='Bạn đang là người trả giá cao nhất'" : ""}>
                              ${isHighestBidder ? "Đang dẫn đầu" : "Place Bid"}
                            </button>
                          </form>`
                            : ""
                        }

                        <div class="item-actions">
                          <button type="button" class="btn btn-sm btn-secondary" data-inspect-idx="${idx}">🔍 Inspect</button>
                          <button type="button" class="btn btn-sm btn-secondary" data-detail-idx="${idx}">${isAuction ? `Bids (${item.bidCount}) / SQL` : "Chi tiết SQL"}</button>
                          ${
                            !isAuction
                              ? `<button type="button" class="btn btn-sm btn-success" data-buy-idx="${idx}" ${isMine ? "disabled title='Không thể tự mua tin của mình (409 SELF_PURCHASE)'" : ""}>
                                  ${isMine ? "Tin của bạn" : "Mua ngay (MKT-03)"}
                                </button>`
                              : isMine
                                ? `<span class="badge badge-muted" style="align-self:center;">Phiên của bạn</span>`
                                : cd?.expired
                                  ? `<span class="badge badge-danger" style="align-self:center;">Đang chốt phiên</span>`
                                  : ""
                          }
                        </div>
                      </div>
                    `;
                  })
                  .join("")}
              </div>`
        }

        <div class="pagination-bar">
          <span>Trang ${state.catalog.page} / ${totalPages} (Tổng ${state.catalog.totalCount} tin)</span>
          <div class="header-actions">
            <button id="btnCatPrev" type="button" class="btn btn-xs btn-secondary" ${state.catalog.page <= 1 ? "disabled" : ""}>← Trước</button>
            <button id="btnCatNext" type="button" class="btn btn-xs btn-secondary" ${state.catalog.page >= totalPages ? "disabled" : ""}>Sau →</button>
          </div>
        </div>
      </div>
    `;
  }

  function renderMineSubTab() {
    if (!getSession().isAuthenticated) {
      return `<div class="card"><div class="alert alert-warning mb-0">Vui lòng đăng nhập để quản lý tin đăng bán của bạn.</div></div>`;
    }
    const totalPages = Math.max(1, Math.ceil(state.mine.totalCount / state.mine.pageSize));
    return `
      <div class="card">
        <div class="card-header">
          <div>
            <h3 class="card-title">Tin đăng bán của tôi (MKT-06)</h3>
            <p class="card-subtitle">Đọc SQL authoritative theo seller • Chặn hủy phiên Auction khi <code>bidCount &gt; 0</code></p>
          </div>
          <button id="btnRefreshMine" type="button" class="btn btn-sm btn-secondary">↻ Làm mới</button>
        </div>

        <form id="mineFilterForm" class="form-row">
          <div class="form-group" style="max-width:220px;">
            <label for="mineStatusSelect">Trạng thái (status)</label>
            <select id="mineStatusSelect">
              <option value="all" ${state.mine.status === "all" ? "selected" : ""}>Tất cả trạng thái</option>
              ${LISTING_STATUSES.map((s) => `<option value="${s}" ${state.mine.status === s ? "selected" : ""}>${s}</option>`).join("")}
            </select>
          </div>
          <button type="submit" class="btn btn-primary">Lọc tin</button>
        </form>

        <div class="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Listing ID</th>
                <th>Game / Vật phẩm</th>
                <th>Loại tin</th>
                <th>SL</th>
                <th>Giá / Cao nhất</th>
                <th>Trạng thái / Đếm ngược</th>
                <th>Ngày tạo</th>
                <th>Thao tác</th>
              </tr>
            </thead>
            <tbody>
              ${
                state.mine.items.length === 0
                  ? `<tr><td colspan="8" class="text-muted" style="text-align:center;padding:22px;">Không có tin đăng bán nào ở trạng thái ${escapeHtml(state.mine.status)}.</td></tr>`
                  : state.mine.items
                      .map((l, idx) => {
                        const isAuction = l.listingType === "Auction";
                        const hasBids = isAuction && Number(l.bidCount || 0) > 0;
                        const canCancel = l.status === "Active" && !hasBids;
                        const cancelTooltip = hasBids
                          ? "Không thể hủy phiên đấu giá đã có người đặt giá"
                          : l.status !== "Active"
                            ? "Chỉ hủy được tin đang Active"
                            : "Hủy tin đăng bán (MKT-02)";
                        const cd = isAuction && l.status === "Active" && l.endsAt ? formatCountdown(l.endsAt) : null;
                        return `
                          <tr>
                            <td>${renderIdChip(l.listingId)}</td>
                            <td>
                              <div style="display:flex;flex-wrap:wrap;gap:4px;align-items:center;">
                                ${gameBadge(l.gameName, l.gameCode)}
                                <strong>${escapeHtml(l.itemName)}</strong>
                              </div>
                              ${l.externalItemCode ? `<div class="mono text-muted" style="font-size:11px;">${escapeHtml(l.externalItemCode)}</div>` : ""}
                            </td>
                            <td>
                              ${listingTypeBadge(l.listingType)}
                              ${isAuction ? `<div class="text-muted mono" style="font-size:11px;margin-top:2px;">${l.bidCount} bids</div>` : ""}
                            </td>
                            <td class="mono">${escapeHtml(l.quantity)}</td>
                            <td class="mono text-warning" style="font-weight:700;">
                              ${
                                isAuction
                                  ? `${formatGem(l.currentHighestBid ?? l.startingPrice)} Gem`
                                  : `${formatGem(l.grossGem)} Gem`
                              }
                            </td>
                            <td>
                              ${statusBadge(l.status)}
                              ${
                                ["Active", "Processing"].includes(l.status)
                                  ? `<div style="margin-top:4px;"><span class="badge ${hasBids ? "badge-purple" : "badge-warning"}">${hasBids ? "🔒 Item Locked (Có bid — cấm rút)" : "🔒 Item Locked tại Inventory"}</span></div>`
                                  : ""
                              }
                              ${
                                cd
                                  ? `<div style="margin-top:4px;"><span class="countdown-pill ${cd.expired ? "expired" : cd.urgent ? "urgent" : ""}" data-countdown-iso="${escapeHtml(l.endsAt)}" data-countdown-mode="auction" data-countdown-key="mine-${escapeHtml(l.listingId)}">${
                                      cd.expired ? "⏳ Đang chốt phiên..." : `⏱ ${cd.text}`
                                    }</span></div>`
                                  : ""
                              }
                            </td>
                            <td>${escapeHtml(formatDateTime(l.createdAt))}</td>
                            <td>
                              <div style="display:flex;flex-wrap:wrap;gap:4px;">
                                <button type="button" class="btn btn-xs btn-secondary" data-mine-inspect-idx="${idx}">Inspect</button>
                                <button type="button" class="btn btn-xs btn-secondary" data-sql-id="${escapeHtml(l.listingId)}">SQL</button>
                                <button type="button" class="btn btn-xs btn-danger" data-cancel-id="${escapeHtml(l.listingId)}" ${!canCancel ? "disabled" : ""} title="${escapeHtml(cancelTooltip)}">
                                  Hủy tin
                                </button>
                              </div>
                            </td>
                          </tr>
                        `;
                      })
                      .join("")
              }
            </tbody>
          </table>
        </div>

        <div class="pagination-bar">
          <span>Trang ${state.mine.page} / ${totalPages} (Tổng ${state.mine.totalCount} tin)</span>
          <div class="header-actions">
            <button id="btnMinePrev" type="button" class="btn btn-xs btn-secondary" ${state.mine.page <= 1 ? "disabled" : ""}>← Trước</button>
            <button id="btnMineNext" type="button" class="btn btn-xs btn-secondary" ${state.mine.page >= totalPages ? "disabled" : ""}>Sau →</button>
          </div>
        </div>
      </div>
    `;
  }

  function renderHistorySubTab() {
    if (!getSession().isAuthenticated) {
      return `<div class="card"><div class="alert alert-warning mb-0">Vui lòng đăng nhập để xem Giao dịch Escrow &amp; Biên lai của bạn.</div></div>`;
    }
    const userId = String(getSession().user?.userId || "").toLowerCase();
    const totalPages = Math.max(1, Math.ceil(state.history.totalCount / state.history.pageSize));
    return `
      <div class="card">
        <div class="card-header">
          <div>
            <h3 class="card-title">Giao dịch của tôi — Escrow, Xác nhận / Khiếu nại &amp; Biên lai (MKT-07..14)</h3>
            <p class="card-subtitle">Theo dõi tiến trình Escrow (<code>AwaitingConfirmation</code> 60s, <code>Disputed</code>), xác nhận/khiếu nại và xác thực chữ ký HMAC biên lai</p>
          </div>
          <button id="btnRefreshHistory" type="button" class="btn btn-sm btn-secondary">↻ Làm mới</button>
        </div>

        <form id="historyFilterForm" class="form-row">
          <div class="form-group" style="max-width:170px;">
            <label for="histSideSelect">Vai trò (side)</label>
            <select id="histSideSelect">
              <option value="all" ${state.history.side === "all" ? "selected" : ""}>Tất cả (all)</option>
              <option value="buy" ${state.history.side === "buy" ? "selected" : ""}>Mua (buy)</option>
              <option value="sell" ${state.history.side === "sell" ? "selected" : ""}>Bán (sell)</option>
            </select>
          </div>
          <div class="form-group" style="max-width:220px;">
            <label for="histStatusSelect">Trạng thái Escrow (status)</label>
            <select id="histStatusSelect">
              <option value="all" ${state.history.status === "all" ? "selected" : ""}>Tất cả trạng thái</option>
              ${TRADE_STATUSES.map((s) => `<option value="${s}" ${state.history.status === s ? "selected" : ""}>${s}</option>`).join("")}
            </select>
          </div>
          <button type="submit" class="btn btn-primary">Lọc giao dịch</button>
        </form>

        <div class="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Trade ID</th>
                <th>Chiều</th>
                <th>Game / Vật phẩm</th>
                <th>Giá trị (Gem)</th>
                <th>Trạng thái Escrow &amp; Thời hạn</th>
                <th>Thời gian</th>
                <th>Thao tác Escrow &amp; Biên lai</th>
              </tr>
            </thead>
            <tbody>
              ${
                state.history.items.length === 0
                  ? `<tr><td colspan="7" class="text-muted" style="text-align:center;padding:22px;">Không có giao dịch nào khớp bộ lọc.</td></tr>`
                  : state.history.items
                      .map((t) => {
                        const isBuyer = userId && String(t.buyerId || "").toLowerCase() === userId;
                        const tpl = getTemplateInfo(t.templateId);
                        const tplName = tpl?.name || getTemplateName(t.templateId);
                        const isAwaiting = t.status === "AwaitingConfirmation";
                        const isDisputed = t.status === "Disputed";
                        const confirmCd = isAwaiting && t.confirmDeadlineAt ? formatCountdown(t.confirmDeadlineAt) : null;
                        const hasAnyReceipt = t.hasTransferReceipt || t.hasSettlementReceipt || ["AwaitingConfirmation", "Disputed", "Completed"].includes(t.status);

                        return `
                          <tr>
                            <td>${renderIdChip(t.tradeId)}</td>
                            <td>
                              ${isBuyer ? `<span class="badge badge-info">Buy</span>` : `<span class="badge badge-success">Sell</span>`}
                              ${t.winningBidId ? `<div style="margin-top:2px;"><span class="badge badge-purple">Auction</span></div>` : ""}
                            </td>
                            <td>
                              <div style="display:flex;flex-wrap:wrap;gap:4px;align-items:center;">
                                ${t.gameId ? gameBadge(getGameName(t.gameId)) : ""}
                                ${tplName ? `<strong>${escapeHtml(tplName)}</strong>` : renderIdChip(t.templateId)}
                                <span class="mono text-muted">×${escapeHtml(t.quantity)}</span>
                              </div>
                            </td>
                            <td class="mono" style="white-space:nowrap;">
                              <div>${formatGem(t.grossGem)} Gem</div>
                              ${isBuyer
  ? `<div style="font-size:11px;" class="text-muted">Tổng thanh toán</div>`
  : `<div style="font-size:11px;"><span class="text-warning">-${formatGem(t.feeGem)}</span> / <span class="text-success">+${formatGem(t.sellerNetGem)}</span></div>`}
                            </td>
                            <td>
                              <div>${statusBadge(t.status)}</div>
                              ${
                                confirmCd
                                  ? `<div style="margin-top:4px;"><span class="countdown-pill ${confirmCd.expired ? "expired" : confirmCd.urgent ? "urgent" : ""}" data-countdown-iso="${escapeHtml(t.confirmDeadlineAt)}" data-countdown-mode="confirm" data-countdown-key="hist-${escapeHtml(t.tradeId)}">${
                                      confirmCd.expired ? "⏳ Đang tự động xác nhận..." : `⏱ Auto-confirm: ${confirmCd.text}`
                                    }</span></div>`
                                  : ""
                              }
                              ${
                                isDisputed
                                  ? `<div class="text-danger" style="font-size:11.5px;margin-top:4px;max-width:260px;">
                                      <strong>Escrow đóng băng chờ CS:</strong> ${escapeHtml(t.disputeReason || "Đang khiếu nại")}
                                    </div>`
                                  : ""
                              }
                              ${t.failureCode ? `<div class="mono text-danger" style="font-size:11px;margin-top:2px;">${escapeHtml(t.failureCode)}</div>` : ""}
                            </td>
                            <td style="font-size:12px;">${escapeHtml(formatDateTime(t.createdAt))}</td>
                            <td>
                              <div style="display:flex;flex-wrap:wrap;gap:4px;">
                                <button type="button" class="btn btn-xs btn-primary" data-track-trade="${escapeHtml(t.tradeId)}">Tiến trình</button>
                                ${
                                  isAwaiting && isBuyer
                                    ? `
                                      <button type="button" class="btn btn-xs btn-success" data-confirm-trade="${escapeHtml(t.tradeId)}">Xác nhận nhận hàng</button>
                                      <button type="button" class="btn btn-xs btn-danger" data-dispute-trade="${escapeHtml(t.tradeId)}">Khiếu nại</button>
                                    `
                                    : ""
                                }
                                <button type="button" class="btn btn-xs btn-secondary" data-receipt-trade="${escapeHtml(t.tradeId)}" ${!hasAnyReceipt ? "disabled title='Chưa có biên lai'" : ""}>
                                  🧾 Xem biên lai
                                </button>
                              </div>
                            </td>
                          </tr>
                        `;
                      })
                      .join("")
              }
            </tbody>
          </table>
        </div>
        <div class="pagination-bar">
          <span>Trang ${state.history.page} / ${totalPages} (Tổng ${state.history.totalCount} giao dịch)</span>
          <div class="header-actions">
            <button id="btnHistPrev" type="button" class="btn btn-xs btn-secondary" ${state.history.page <= 1 ? "disabled" : ""}>← Trước</button>
            <button id="btnHistNext" type="button" class="btn btn-xs btn-secondary" ${state.history.page >= totalPages ? "disabled" : ""}>Sau →</button>
          </div>
        </div>
      </div>
    `;
  }

  function render() {
    panel.innerHTML = `
      <div class="sub-nav">
        <button type="button" class="sub-tab ${state.subTab === "catalog" ? "active" : ""}" data-subtab="catalog">Duyệt Chợ (MKT-04)</button>
        <button type="button" class="sub-tab ${state.subTab === "mine" ? "active" : ""}" data-subtab="mine">Tin của tôi (MKT-06)</button>
        <button type="button" class="sub-tab ${state.subTab === "history" ? "active" : ""}" data-subtab="history">Giao dịch của tôi &amp; Escrow (MKT-07)</button>
      </div>
      ${state.subTab === "catalog" ? renderCatalogSubTab() : ""}
      ${state.subTab === "mine" ? renderMineSubTab() : ""}
      ${state.subTab === "history" ? renderHistorySubTab() : ""}
    `;
    bindEvents();
    startCountdownTicker();
  }

  function bindEvents() {
    panel.querySelectorAll("[data-subtab]").forEach((btn) => {
      btn.addEventListener("click", () => {
        state.subTab = btn.dataset.subtab;
        loadCurrentSubTab();
      });
    });

    panel.querySelector("#btnGenBuyIdem")?.addEventListener("click", () => {
      state.buyIdemKey = newUuid();
      const input = panel.querySelector("#mktBuyIdemKey");
      if (input) input.value = state.buyIdemKey;
    });

    panel.querySelector("#catalogFilterForm")?.addEventListener("submit", (e) => {
      e.preventDefault();
      state.filters.q = panel.querySelector("#mktQ").value.trim();
      state.filters.gameId = panel.querySelector("#mktGame").value;
      state.filters.listingType = panel.querySelector("#mktListingType").value;
      state.filters.minPrice = panel.querySelector("#mktMinPrice").value;
      state.filters.maxPrice = panel.querySelector("#mktMaxPrice").value;
      state.filters.sort = panel.querySelector("#mktSort").value;
      state.catalog.page = 1;
      loadCurrentSubTab();
    });

    panel.querySelector("#mineFilterForm")?.addEventListener("submit", (e) => {
      e.preventDefault();
      state.mine.status = panel.querySelector("#mineStatusSelect").value;
      state.mine.page = 1;
      loadCurrentSubTab();
    });

    panel.querySelector("#historyFilterForm")?.addEventListener("submit", (e) => {
      e.preventDefault();
      state.history.side = panel.querySelector("#histSideSelect").value;
      state.history.status = panel.querySelector("#histStatusSelect").value;
      state.history.page = 1;
      loadCurrentSubTab();
    });

    panel.querySelector("#btnRefreshCatalog")?.addEventListener("click", loadCurrentSubTab);
    panel.querySelector("#btnRefreshMine")?.addEventListener("click", loadCurrentSubTab);
    panel.querySelector("#btnRefreshHistory")?.addEventListener("click", loadCurrentSubTab);

    panel.querySelectorAll("[data-inspect-idx]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const item = state.catalog.items[Number(btn.dataset.inspectIdx)];
        if (item) openInspectModal(item);
      });
    });

    panel.querySelectorAll("[data-mine-inspect-idx]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const item = state.mine.items[Number(btn.dataset.mineInspectIdx)];
        if (item) openInspectModal(item);
      });
    });

    panel.querySelectorAll("[data-detail-idx]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const item = state.catalog.items[Number(btn.dataset.detailIdx)];
        if (item) openListingDetailModal(item.listingId, item);
      });
    });

    panel.querySelectorAll("[data-buy-idx]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const item = state.catalog.items[Number(btn.dataset.buyIdx)];
        if (item) buyListing(item);
      });
    });

    panel.querySelectorAll("[data-bid-form-idx]").forEach((form) => {
      form.addEventListener("submit", (e) => {
        e.preventDefault();
        const item = state.catalog.items[Number(form.dataset.bidFormIdx)];
        const input = form.querySelector("input[type='number']");
        if (item && input) placeBid(item, input.value);
      });
    });

    panel.querySelectorAll("[data-sql-id]").forEach((btn) => {
      btn.addEventListener("click", () => openListingDetailModal(btn.dataset.sqlId));
    });

    panel.querySelectorAll("[data-cancel-id]").forEach((btn) => {
      btn.addEventListener("click", () => cancelListing(btn.dataset.cancelId));
    });

    panel.querySelectorAll("[data-track-trade]").forEach((btn) => {
      btn.addEventListener("click", () => openSagaTrackerModal(btn.dataset.trackTrade));
    });

    panel.querySelectorAll("[data-confirm-trade]").forEach((btn) => {
      btn.addEventListener("click", () => confirmTrade(btn.dataset.confirmTrade));
    });

    panel.querySelectorAll("[data-dispute-trade]").forEach((btn) => {
      btn.addEventListener("click", () => openDisputeModal(btn.dataset.disputeTrade));
    });

    panel.querySelectorAll("[data-receipt-trade]").forEach((btn) => {
      btn.addEventListener("click", () => openReceiptModal(btn.dataset.receiptTrade));
    });

    panel.querySelector("#btnCatPrev")?.addEventListener("click", () => {
      if (state.catalog.page > 1) {
        state.catalog.page -= 1;
        loadCurrentSubTab();
      }
    });
    panel.querySelector("#btnCatNext")?.addEventListener("click", () => {
      state.catalog.page += 1;
      loadCurrentSubTab();
    });
    panel.querySelector("#btnMinePrev")?.addEventListener("click", () => {
      if (state.mine.page > 1) {
        state.mine.page -= 1;
        loadCurrentSubTab();
      }
    });
    panel.querySelector("#btnMineNext")?.addEventListener("click", () => {
      state.mine.page += 1;
      loadCurrentSubTab();
    });
    panel.querySelector("#btnHistPrev")?.addEventListener("click", () => {
      if (state.history.page > 1) {
        state.history.page -= 1;
        loadCurrentSubTab();
      }
    });
    panel.querySelector("#btnHistNext")?.addEventListener("click", () => {
      state.history.page += 1;
      loadCurrentSubTab();
    });
  }

  return {
    init: render,
    refresh: loadCurrentSubTab,
    render,
    openSagaTrackerModal,
  };
}

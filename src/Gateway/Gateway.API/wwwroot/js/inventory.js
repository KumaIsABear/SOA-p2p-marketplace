import {
  DTO_MAPPERS,
  ENDPOINTS,
  apiRequest,
  closeModal,
  escapeHtml,
  fetchGamesCatalog,
  formatGem,
  gameBadge,
  getCachedGames,
  getSession,
  newUuid,
  openInspectModal,
  openModal,
  problemMessage,
  renderIdChip,
  showToast,
  statusBadge,
} from "./api.js";

function computeEstimateFeeBigInt(grossVal) {
  try {
    const gross = BigInt(String(grossVal || "0").replace(/[^\d]/g, "") || "0");
    const rawFee = (gross * 500n) / 10000n;
    // Default 5% estimate with 5 Gem minimum floor
    const fee = gross > 0n ? (rawFee < 5n ? (gross < 5n ? gross : 5n) : rawFee) : 0n;
    const net = gross - fee;
    return { gross, fee, net };
  } catch {
    return { gross: 0n, fee: 0n, net: 0n };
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

const ESCROW_VAULT_OWNER_ID = "00000000-0000-0000-0000-000000000099";

export function createInventoryModule(appCtx) {
  const panel = document.getElementById("panel-inventory");

  const state = {
    items: [],
    gamesSummary: [],
    usedSlots: 0,
    capacity: 20,
    search: "",
    gameFilter: "",
    statusFilter: "",
  };

  async function loadInventory() {
    if (!getSession().isAuthenticated) {
      state.items = [];
      state.gamesSummary = [];
      render();
      return;
    }

    await fetchGamesCatalog();
    const res = await apiRequest(ENDPOINTS.inventoryMe, {
      query: state.gameFilter ? { gameId: state.gameFilter } : undefined,
    });
    if (!res.ok) {
      showToast("Không tải được Kho đồ (INV-01)", problemMessage(res), "danger");
      render();
      return;
    }
    const d = res.data || {};
    state.items = Array.isArray(d.items) ? d.items.map(DTO_MAPPERS.fromInventoryItemDto) : [];
    state.gamesSummary = Array.isArray(d.games) ? d.games : [];
    state.usedSlots = Number(d.usedSlots ?? state.items.length);
    state.capacity = Number(d.capacity ?? 20);
    render();
  }

  function openCreateListingModal(item) {
    const itemId = item.itemId;
    const quantity = Number(item.quantity ?? 1);
    const metaTitle = getMetadataDisplayName(item);
    let currentKey = newUuid();
    let pendingPollTimer = null;

    const modalBody = openModal(
      `Đăng bán vật phẩm (MKT-01) — ${metaTitle || item.name}`,
      `
      <div class="alert ${item.tradable ? "alert-info" : "alert-warning"}">
        <div style="display:flex;flex-wrap:wrap;align-items:center;gap:6px;">
          <strong>${escapeHtml(metaTitle || item.name)}</strong>
          <span class="mono">(×${escapeHtml(quantity)})</span>
          ${gameBadge(item.gameName, item.gameCode)}
          ${item.externalItemCode ? `<span class="badge badge-muted mono">${escapeHtml(item.externalItemCode)}</span>` : ""}
          ${item.tradable ? `<span class="badge badge-success">Tradable</span>` : `<span class="badge badge-danger">Soulbound (Non-Tradable)</span>`}
        </div>
        ${
          !item.tradable
            ? `<div style="margin-top:6px;font-size:12px;">⚠ Vật phẩm này có <code>tradable = false</code>. Bạn vẫn có thể bấm gửi để kiểm chứng backend chặn đúng quy tắc (<code>422 ITEM_NOT_TRADABLE</code>).</div>`
            : ""
        }
        <div style="margin-top:6px;display:flex;flex-wrap:wrap;gap:6px;">
          ${renderIdChip(itemId, "itemId")}
          ${renderIdChip(item.templateId, "templateId")}
        </div>
      </div>

      <form id="createListingForm">
        <div class="idem-bar">
          <label for="listIdemKey">Idempotency-Key:</label>
          <input id="listIdemKey" type="text" value="${escapeHtml(currentKey)}" />
          <button id="btnNewListIdem" type="button" class="btn btn-xs btn-secondary">Tạo mới</button>
        </div>

        <div class="form-row">
          <div class="form-group">
            <label for="listTypeSelect">Loại tin đăng (listingType)</label>
            <select id="listTypeSelect">
              <option value="FixedPrice" selected>FixedPrice — Bán giá cố định</option>
              <option value="Auction">Auction — Đấu giá thời gian thực</option>
            </select>
          </div>
          <div class="form-group" style="max-width:150px;">
            <label for="listQuantity">Số lượng (quantity)</label>
            <input id="listQuantity" type="number" min="1" step="1" required value="${escapeHtml(quantity)}" readonly title="Đăng bán trọn stack" />
          </div>
        </div>

        <!-- FixedPrice Fields -->
        <div id="fixedPriceFields" class="form-row">
          <div class="form-group">
            <label for="listUnitPrice">Đơn giá bán — unitPrice (Gem / 1 item, tối thiểu 10 Gem)</label>
            <input id="listUnitPrice" type="number" min="10" step="1" value="500" placeholder="Nhập giá bán ≥ 10 Gem..." />
          </div>
        </div>

        <!-- Auction Fields -->
        <div id="auctionFields" class="hidden">
          <div class="form-row">
            <div class="form-group">
              <label for="listStartingPrice">Giá khởi điểm — startingPrice (Gem, ≥ 10)</label>
              <input id="listStartingPrice" type="number" min="10" step="1" value="500" placeholder="≥ 10 Gem" />
            </div>
            <div class="form-group">
              <label for="listMinBidIncrement">Bước giá tối thiểu — minBidIncrement (Gem, ≥ 1)</label>
              <input id="listMinBidIncrement" type="number" min="1" step="1" value="50" placeholder="≥ 1 Gem" />
            </div>
          </div>

          <div class="form-row">
            <div class="form-group">
              <label for="listDurationSeconds">Thời lượng phiên đấu giá — durationSeconds (giây, ≥ 15)</label>
              <input id="listDurationSeconds" type="number" min="15" max="604800" step="1" value="60" />
              <div class="preset-group">
                <span class="text-muted" style="font-size:11.5px;align-self:center;">Preset demo nhanh:</span>
                <button type="button" class="btn btn-xs btn-secondary" data-duration-preset="30">⏱ 30 giây</button>
                <button type="button" class="btn btn-xs btn-secondary" data-duration-preset="60">⏱ 60 giây</button>
                <button type="button" class="btn btn-xs btn-secondary" data-duration-preset="120">⏱ 120 giây</button>
              </div>
            </div>
          </div>
        </div>

        <div class="fee-preview">
          <div class="fee-preview-row">
            <span id="previewGrossLabel" class="text-muted">Tổng giá trị (grossGem = unitPrice × quantity):</span>
            <span id="previewGross" class="mono">0 Gem</span>
          </div>
          <div class="fee-preview-row">
            <span class="text-muted">Phí sàn dự kiến (TaxBurn, mặc định 5%, tối thiểu 5 Gem — áp dụng % hiện hành từ PlatformAdmin):</span>
            <span id="previewFee" class="mono text-warning">-0 Gem</span>
          </div>
          <div class="fee-preview-row total">
            <span>Người bán thực nhận dự kiến (sellerNetGem):</span>
            <span id="previewNet" class="mono">0 Gem</span>
          </div>
        </div>

        <div id="pendingLockStatus" class="hidden"></div>

        <div class="modal-footer">
          <button type="button" id="btnCancelModal" class="btn btn-secondary">Đóng</button>
          <button type="submit" id="btnSubmitListing" class="btn btn-primary">Đăng bán lên Chợ</button>
        </div>
      </form>
      `,
      {
        onClose: () => {
          if (pendingPollTimer) {
            clearInterval(pendingPollTimer);
            pendingPollTimer = null;
          }
        },
      }
    );

    if (!modalBody) return;

    const typeSelect = modalBody.querySelector("#listTypeSelect");
    const fixedFields = modalBody.querySelector("#fixedPriceFields");
    const auctionFields = modalBody.querySelector("#auctionFields");
    const unitPriceInput = modalBody.querySelector("#listUnitPrice");
    const startingPriceInput = modalBody.querySelector("#listStartingPrice");
    const minIncInput = modalBody.querySelector("#listMinBidIncrement");
    const durationInput = modalBody.querySelector("#listDurationSeconds");
    const qtyInput = modalBody.querySelector("#listQuantity");
    const grossLabel = modalBody.querySelector("#previewGrossLabel");

    const updateFeePreview = () => {
      const isAuction = typeSelect.value === "Auction";
      const qty = Math.max(1, Number(qtyInput.value || 1));
      let grossNum = 0n;
      try {
        if (isAuction) {
          grossNum = BigInt(String(startingPriceInput.value || "0").replace(/[^\d]/g, "") || "0");
          grossLabel.textContent = "Giá khởi điểm cả lô (startingPrice):";
        } else {
          const unit = BigInt(String(unitPriceInput.value || "0").replace(/[^\d]/g, "") || "0");
          grossNum = unit * BigInt(qty);
          grossLabel.textContent = "Tổng giá trị (grossGem = unitPrice × quantity):";
        }
      } catch {
        grossNum = 0n;
      }
      const { gross, fee, net } = computeEstimateFeeBigInt(grossNum.toString());
      modalBody.querySelector("#previewGross").textContent = `${formatGem(gross)} Gem`;
      modalBody.querySelector("#previewFee").textContent = `-${formatGem(fee)} Gem`;
      modalBody.querySelector("#previewNet").textContent = `${formatGem(net)} Gem`;
    };

    const syncTypeVisibility = () => {
      const isAuction = typeSelect.value === "Auction";
      fixedFields.classList.toggle("hidden", isAuction);
      auctionFields.classList.toggle("hidden", !isAuction);
      updateFeePreview();
    };

    typeSelect.addEventListener("change", syncTypeVisibility);
    unitPriceInput.addEventListener("input", updateFeePreview);
    startingPriceInput.addEventListener("input", updateFeePreview);

    modalBody.querySelectorAll("[data-duration-preset]").forEach((btn) => {
      btn.addEventListener("click", () => {
        durationInput.value = btn.dataset.durationPreset;
      });
    });

    syncTypeVisibility();

    modalBody.querySelector("#btnNewListIdem")?.addEventListener("click", () => {
      currentKey = newUuid();
      modalBody.querySelector("#listIdemKey").value = currentKey;
    });

    modalBody.querySelector("#btnCancelModal")?.addEventListener("click", closeModal);

    modalBody.querySelector("#createListingForm")?.addEventListener("submit", async (e) => {
      e.preventDefault();
      const submitBtn = modalBody.querySelector("#btnSubmitListing");
      const statusBox = modalBody.querySelector("#pendingLockStatus");
      const idemKey = modalBody.querySelector("#listIdemKey").value.trim() || newUuid();
      const listingType = typeSelect.value;
      const qty = Number(qtyInput.value);

      let payload;
      if (listingType === "Auction") {
        const startingPrice = Number(startingPriceInput.value);
        const minBidIncrement = Number(minIncInput.value);
        const durationSeconds = Number(durationInput.value);

        if (!Number.isInteger(startingPrice) || startingPrice < 10) {
          showToast("Giá khởi điểm không hợp lệ", "Vui lòng nhập số nguyên ≥ 10 Gem.", "warning");
          return;
        }
        if (!Number.isInteger(minBidIncrement) || minBidIncrement < 1) {
          showToast("Bước giá không hợp lệ", "Bước giá tối thiểu phải là số nguyên ≥ 1 Gem.", "warning");
          return;
        }
        if (!Number.isInteger(durationSeconds) || durationSeconds < 15) {
          showToast("Thời lượng không hợp lệ", "Thời lượng đấu giá tối thiểu 15 giây (khuyến nghị 30s hoặc 60s).", "warning");
          return;
        }

        payload = DTO_MAPPERS.toCreateListingRequest({
          itemId,
          quantity: qty,
          listingType: "Auction",
          startingPrice,
          minBidIncrement,
          durationSeconds,
        });
      } else {
        const unitPrice = Number(unitPriceInput.value);
        if (!Number.isInteger(unitPrice) || unitPrice < 10) {
          showToast("Đơn giá không hợp lệ", "Vui lòng nhập số nguyên ≥ 10 Gem.", "warning");
          return;
        }

        payload = DTO_MAPPERS.toCreateListingRequest({
          itemId,
          quantity: qty,
          listingType: "FixedPrice",
          unitPrice,
        });
      }

      submitBtn.disabled = true;
      const res = await apiRequest(ENDPOINTS.listings, {
        method: "POST",
        idempotencyKey: idemKey,
        body: payload,
      });

      if (!res.ok) {
        submitBtn.disabled = false;
        showToast("Đăng bán thất bại (MKT-01)", problemMessage(res), "danger");
        statusBox.className = "alert alert-danger";
        statusBox.textContent = problemMessage(res);
        return;
      }

      const listingId = res.data?.listingId;
      const listingStatus = String(res.data?.status || "");

      if (res.status === 202 || listingStatus === "PendingLock") {
        statusBox.className = "alert alert-warning";
        statusBox.innerHTML = `<span class="spinner"></span> Nhận <strong>202 PendingLock</strong> — đang chờ Inventory khóa vật phẩm (${escapeHtml(listingId || "")})...`;

        if (listingId) {
          let attempts = 0;
          pendingPollTimer = setInterval(async () => {
            attempts += 1;
            const check = await apiRequest(ENDPOINTS.listingDetail(listingId));
            const st = String(check.data?.status || "");
            if (check.ok && st === "Active") {
              clearInterval(pendingPollTimer);
              pendingPollTimer = null;
              showToast("Đăng bán thành công", `Tin ${listingId} (${listingType}) đã Active.`, "success");
              closeModal();
              await loadInventory();
              appCtx.refreshTab("marketplace");
            } else if ((check.ok && ["CreateFailed", "Cancelled"].includes(st)) || attempts >= 20) {
              clearInterval(pendingPollTimer);
              pendingPollTimer = null;
              submitBtn.disabled = false;
              statusBox.className = "alert alert-danger";
              statusBox.textContent = `Khóa vật phẩm không hoàn tất (Trạng thái: ${check.data?.status || "Timeout"}).`;
            }
          }, 1500);
        }
        return;
      }

      const summaryMsg =
        listingType === "Auction"
          ? `Đấu giá khởi điểm ${formatGem(res.data?.startingPrice ?? payload.startingPrice)} Gem • Thời lượng ${payload.durationSeconds}s.`
          : `Giá bán ${formatGem(res.data?.grossGem ?? payload.unitPrice * qty)} Gem.`;
      showToast(`Đăng bán ${listingType} thành công (201 Active)`, summaryMsg, "success");
      closeModal();
      await loadInventory();
      appCtx.refreshTab("marketplace");
    });
  }

  function render() {
    if (!getSession().isAuthenticated) {
      panel.innerHTML = `<div class="card"><div class="alert alert-warning mb-0">Vui lòng đăng nhập để xem Kho đồ đa game và đăng bán vật phẩm.</div></div>`;
      return;
    }

    const gamesList = getCachedGames();
    const filtered = state.items.filter((it) => {
      const q = state.search.trim().toLowerCase();
      const metaTitle = getMetadataDisplayName(it).toLowerCase();
      const matchQ =
        !q ||
        String(it.name || "").toLowerCase().includes(q) ||
        metaTitle.includes(q) ||
        String(it.externalItemCode || "").toLowerCase().includes(q);
      const matchGame = !state.gameFilter || String(it.gameId || "").toLowerCase() === state.gameFilter.toLowerCase();
      const matchStatus = !state.statusFilter || String(it.status || "") === state.statusFilter;
      return matchQ && matchGame && matchStatus;
    });

    const scopedItems = state.items.filter(
      (it) => !state.gameFilter || String(it.gameId || "").toLowerCase() === state.gameFilter.toLowerCase()
    );
    const availableCount = scopedItems.filter((it) => it.status === "Available").length;
    const lockedCount = scopedItems.filter((it) => it.status === "Locked").length;
    const pendingCount = scopedItems.filter((it) => it.status === "PendingConfirmation").length;

    // Group filtered items by Game
    const groupedMap = new Map();
    filtered.forEach((item, idx) => {
      const gKey = String(item.gameId || "unknown");
      if (!groupedMap.has(gKey)) {
        groupedMap.set(gKey, {
          gameId: item.gameId,
          gameCode: item.gameCode,
          gameName: item.gameName || "Game",
          items: [],
        });
      }
      groupedMap.get(gKey).items.push({ item, idx });
    });

    const groups = Array.from(groupedMap.values());

    // Capacity summaries: prefer per-game summary array from InventoryViewDto.games
    const capSummaries =
      state.gamesSummary.length > 0
        ? state.gamesSummary.filter((g) => !state.gameFilter || String(g.gameId).toLowerCase() === state.gameFilter.toLowerCase())
        : [
            {
              gameId: state.gameFilter || "all",
              gameCode: "",
              gameName: "Tổng kho đồ",
              usedSlots: state.usedSlots,
              capacity: state.capacity,
            },
          ];

    panel.innerHTML = `
      <div class="card">
        <div class="card-header">
          <div>
            <h3 class="card-title">Kho đồ đa Game (INV-01 &amp; MKT-01)</h3>
            <p class="card-subtitle">Sức chứa kho tách biệt theo từng <code>(UserId, GameId)</code> • Nhóm vật phẩm theo Game, hỗ trợ Inspect kiểu Steam &amp; Đăng bán FixedPrice / Auction</p>
          </div>
          <button id="btnRefreshInventory" type="button" class="btn btn-sm btn-secondary">↻ Làm mới kho</button>
        </div>

        <!-- Inventory Custody Summary (Mirroring Wallet Total / Hold / Available) -->
        <div class="inv-custody-stats">
          <div class="stat-box">
            <div class="stat-label">Khả dụng (Available)</div>
            <div class="stat-value text-success">${availableCount}</div>
            <div class="stat-meta">Sẵn sàng sử dụng hoặc đăng bán lên Chợ</div>
          </div>
          <div class="stat-box">
            <div class="stat-label">🔒 Đang khóa ký gửi Chợ (Locked)</div>
            <div class="stat-value text-warning">${lockedCount}</div>
            <div class="stat-meta">Khóa tại <code>ItemLocks</code> cho tin FixedPrice / Auction</div>
          </div>
          <div class="stat-box">
            <div class="stat-label">⏳ Đang giữ Escrow (PendingConfirmation)</div>
            <div class="stat-value" style="color:var(--purple);">${pendingCount}</div>
            <div class="stat-meta">Chờ Buyer xác nhận — không thể bán lại cho đến khi chốt</div>
          </div>
        </div>

        <!-- Per-Game Capacity Bars -->
        <div class="game-cap-grid">
          ${capSummaries
            .map((g) => {
              const used = Number(g.usedSlots ?? 0);
              const cap = Math.max(1, Number(g.capacity ?? 20));
              const pct = Math.min(100, Math.round((used / cap) * 100));
              const isFull = used >= cap;
              return `
                <div class="game-cap-card">
                  <div class="capacity-header" style="margin-bottom:6px;">
                    <span style="display:flex;align-items:center;gap:6px;">
                      ${gameBadge(g.gameName || g.name, g.gameCode)}
                      <span class="mono"><strong>${used} / ${cap}</strong> ô</span>
                    </span>
                    <span class="${isFull ? "text-danger" : "text-accent"}" style="font-weight:700;">${pct}%${isFull ? " (FULL)" : ""}</span>
                  </div>
                  <div class="capacity-track">
                    <div class="capacity-fill ${isFull ? "full" : ""}" style="width:${pct}%"></div>
                  </div>
                  ${(() => {
                    const gItems = state.items.filter(
                      (it) => g.gameId === "all" || String(it.gameId || "").toLowerCase() === String(g.gameId || "").toLowerCase()
                    );
                    const gAvail = gItems.filter((it) => it.status === "Available").length;
                    const gLock = gItems.filter((it) => it.status === "Locked").length;
                    const gPend = gItems.filter((it) => it.status === "PendingConfirmation").length;
                    return `<div class="game-cap-breakdown">
                      <span class="badge badge-success">Khả dụng: ${gAvail}</span>
                      <span class="badge badge-warning">🔒 Khóa Chợ: ${gLock}</span>
                      ${gPend > 0 ? `<span class="badge badge-purple">⏳ Escrow: ${gPend}</span>` : ""}
                    </div>`;
                  })()}
                </div>
              `;
            })
            .join("")}
        </div>

        <div class="form-row">
          <div class="form-group">
            <label for="invSearchInput">Tìm theo tên vật phẩm / mã ExternalItemCode</label>
            <input id="invSearchInput" type="text" value="${escapeHtml(state.search)}" placeholder="VD: Longsword, CB_LONGSWORD_01, Staff..." />
          </div>
          <div class="form-group" style="max-width:200px;">
            <label for="invGameSelect">Lọc theo Game</label>
            <select id="invGameSelect">
              <option value="">Tất cả Game</option>
              ${gamesList
                .map(
                  (g) =>
                    `<option value="${escapeHtml(g.gameId)}" ${
                      state.gameFilter.toLowerCase() === String(g.gameId).toLowerCase() ? "selected" : ""
                    }>${escapeHtml(g.name)}</option>`
                )
                .join("")}
            </select>
          </div>
          <div class="form-group" style="max-width:230px;">
            <label for="invStatusSelect">Trạng thái ký gửi (Custody)</label>
            <select id="invStatusSelect">
              <option value="" ${state.statusFilter === "" ? "selected" : ""}>Tất cả trạng thái</option>
              <option value="Available" ${state.statusFilter === "Available" ? "selected" : ""}>Available (Khả dụng)</option>
              <option value="Locked" ${state.statusFilter === "Locked" ? "selected" : ""}>🔒 Locked (Đang ký gửi Chợ)</option>
              <option value="PendingConfirmation" ${state.statusFilter === "PendingConfirmation" ? "selected" : ""}>⏳ PendingConfirmation (Escrow)</option>
            </select>
          </div>
        </div>

        ${
          groups.length === 0
            ? `<div class="empty-placeholder">Không có vật phẩm nào phù hợp trong kho đồ.</div>`
            : groups
                .map(
                  (group) => `
                <div class="game-group-section">
                  <div class="game-group-header">
                    <div class="game-group-title">
                      ${gameBadge(group.gameName, group.gameCode)}
                      <span class="text-muted mono" style="font-size:12px;">${escapeHtml(group.gameCode || "")}</span>
                    </div>
                    <span class="badge badge-muted">${group.items.length} vật phẩm</span>
                  </div>

                  <div class="items-grid">
                    ${group.items
                      .map(({ item, idx }) => {
                        const metaTitle = getMetadataDisplayName(item);
                        const isAvailable = item.status === "Available";
                        const isInVault = String(item.ownerId || "").toLowerCase() === ESCROW_VAULT_OWNER_ID;
                        const canSellNormally = Boolean(item.tradable) && isAvailable;
                        const nonTradableAvailable = !item.tradable && isAvailable;
                        const statusReason =
                          item.status === "Locked"
                            ? "Đang khóa (Locked)"
                            : item.status === "PendingConfirmation"
                              ? "Đang chờ xác nhận Escrow"
                              : "Không khả dụng";

                        return `
                          <div class="item-card ${!item.tradable ? "item-non-tradable" : item.status === "Locked" ? "item-locked" : item.status === "PendingConfirmation" ? "item-pending" : "listing-type-fixed"}">
                            <div>
                              <div class="item-card-top">
                                <div>
                                  <div class="item-name">${escapeHtml(metaTitle || item.name)} <span class="text-accent mono">×${escapeHtml(item.quantity)}</span></div>
                                  ${metaTitle && metaTitle !== item.name ? `<div class="text-muted" style="font-size:11.5px;">Template: ${escapeHtml(item.name)}</div>` : ""}
                                </div>
                                ${statusBadge(item.status)}
                              </div>
                              <div class="item-meta">
                                ${gameBadge(item.gameName, item.gameCode)}
                                ${item.externalItemCode ? `<span class="badge badge-muted mono">${escapeHtml(item.externalItemCode)}</span>` : ""}
                                ${item.tradable ? `<span class="badge badge-success">Tradable</span>` : `<span class="badge badge-danger" title="Vật phẩm gắn linh hồn (Tradable = false) — không thể giao dịch">🔒 Soulbound (Tradable=false)</span>`}
                              </div>
                            </div>

                            ${
                              item.status === "Locked"
                                ? `<div class="custody-strip custody-strip-fixed">
                                    <span>🔒</span>
                                    <span><strong>Đang khóa ký gửi bởi MARKETPLACE_ESCROW_VAULT (ItemLock):</strong> Vật phẩm đang niêm yết/đấu giá trên Chợ — không thể sử dụng hay đăng bán lại.</span>
                                  </div>`
                                : item.status === "PendingConfirmation"
                                  ? `<div class="custody-strip custody-strip-auction">
                                      <span>⏳</span>
                                      <span><strong>Đang giữ trong MARKETPLACE_ESCROW_VAULT (PendingConfirmation):</strong> Bạn có thể Inspect kiểm tra hàng nhưng chưa thể bán lại cho đến khi xác nhận giao dịch.</span>
                                    </div>`
                                  : ""
                            }

                            <div class="item-kv-list">
                              <div class="item-kv">
                                <span class="text-muted">custodian</span>
                                <span class="badge ${isInVault ? "badge-warning" : "badge-muted"}">${isInVault ? "MARKETPLACE_ESCROW_VAULT" : "Player Bag"}</span>
                              </div>
                              <div class="item-kv">
                                <span class="text-muted">ownerId</span>
                                ${renderIdChip(item.ownerId)}
                              </div>
                              <div class="item-kv">
                                <span class="text-muted">itemId</span>
                                ${renderIdChip(item.itemId)}
                              </div>
                              <div class="item-kv">
                                <span class="text-muted">templateId</span>
                                ${renderIdChip(item.templateId)}
                              </div>
                              ${item.listingId ? `<div class="item-kv"><span class="text-muted">listingId</span>${renderIdChip(item.listingId)}</div>` : ""}
                              ${item.tradeId ? `<div class="item-kv"><span class="text-muted">tradeId</span>${renderIdChip(item.tradeId)}</div>` : ""}
                            </div>

                            <div class="item-actions">
                              <button type="button" class="btn btn-sm btn-secondary" data-inspect-idx="${idx}">🔍 Inspect</button>
                              ${
                                canSellNormally
                                  ? `<button type="button" class="btn btn-sm btn-primary" data-sell-idx="${idx}">Đăng bán (MKT-01)</button>`
                                  : nonTradableAvailable
                                    ? `<button type="button" class="btn btn-sm btn-danger" data-sell-idx="${idx}" title="Vật phẩm có tradable=false — bấm để thử gọi API và xác minh backend trả 422 ITEM_NOT_TRADABLE">Thử đăng bán (Demo chặn)</button>`
                                    : `<button type="button" class="btn btn-sm btn-secondary" disabled>${escapeHtml(statusReason)}</button>`
                              }
                            </div>
                          </div>
                        `;
                      })
                      .join("")}
                  </div>
                </div>
              `
                )
                .join("")
        }
      </div>
    `;

    bindEvents(filtered);
  }

  function bindEvents(filteredItems) {
    panel.querySelector("#btnRefreshInventory")?.addEventListener("click", loadInventory);
    panel.querySelector("#invSearchInput")?.addEventListener("input", (e) => {
      state.search = e.target.value;
      render();
    });
    panel.querySelector("#invGameSelect")?.addEventListener("change", (e) => {
      state.gameFilter = e.target.value;
      loadInventory();
    });
    panel.querySelector("#invStatusSelect")?.addEventListener("change", (e) => {
      state.statusFilter = e.target.value;
      render();
    });
    panel.querySelectorAll("[data-inspect-idx]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const item = filteredItems[Number(btn.dataset.inspectIdx)];
        if (item) openInspectModal(item);
      });
    });
    panel.querySelectorAll("[data-sell-idx]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const item = filteredItems[Number(btn.dataset.sellIdx)];
        if (item && item.status === "Available") {
          openCreateListingModal(item);
        }
      });
    });
  }

  return {
    init: render,
    refresh: loadInventory,
    render,
  };
}

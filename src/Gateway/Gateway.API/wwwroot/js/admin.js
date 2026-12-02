import {
  DTO_MAPPERS,
  ENDPOINTS,
  SEED_TEMPLATES,
  addDaysYmd,
  apiRequest,
  escapeHtml,
  formatDateTime,
  formatGem,
  gameBadge,
  getCachedGames,
  getGameName,
  getSession,
  getTemplateInfo,
  getTemplateName,
  getTodayHoChiMinh,
  newUuid,
  problemMessage,
  renderIdChip,
  renderProblemAlert,
  setCachedGames,
  showToast,
  statusBadge,
} from "./api.js";

function formatBpsToPct(bps) {
  const num = Number(bps);
  if (!Number.isFinite(num)) return "—";
  return `${(num / 100).toFixed(2)}%`;
}

export function createAdminModule() {
  const panel = document.getElementById("panel-admin");
  const todayVn = getTodayHoChiMinh();

  const state = {
    games: {
      items: [],
      error: null,
      createForm: {
        gameCode: "",
        name: "",
        isActive: true,
        error: null,
        saved: null,
      },
    },

    fee: {
      config: null,
      error: null,
      form: {
        feeBasisPoints: "500",
        reason: "Điều chỉnh mức phí TaxBurn nền tảng",
        expectedVersion: "",
        idempotencyKey: newUuid(),
        error: null,
        saved: null,
      },
    },

    overviewDay: todayVn,
    overviewGameId: "",
    overview: null,
    overviewError: null,

    history: {
      from: addDaysYmd(todayVn, -6),
      to: addDaysYmd(todayVn, 1),
      gameId: "",
      templateId: "",
      page: 1,
      pageSize: 15,
      items: [],
      totalCount: 0,
      error: null,
    },
  };

  async function loadGames() {
    if (!getSession().isAuthenticated) return;
    const res = await apiRequest(ENDPOINTS.adminGames, { query: { activeOnly: "false" } });
    if (res.ok && Array.isArray(res.data)) {
      state.games.items = res.data.map(DTO_MAPPERS.fromGameDto);
      state.games.error = null;
      setCachedGames(res.data);
    } else {
      state.games.error = res;
      showToast("Lỗi tải danh sách Games (/admin/games)", problemMessage(res), "danger");
    }
    render();
  }

  async function createGame() {
    const f = state.games.createForm;
    const gameCode = f.gameCode.trim();
    const name = f.name.trim();
    if (!gameCode || !name) {
      showToast("Thiếu thông tin Game", "Vui lòng nhập đầy đủ GameCode và Tên Game.", "warning");
      return;
    }

    const res = await apiRequest(ENDPOINTS.adminGames, {
      method: "POST",
      body: DTO_MAPPERS.toCreateGameRequest({ gameCode, name, isActive: f.isActive }),
    });

    if (!res.ok) {
      f.error = res;
      f.saved = null;
      showToast("Thêm Game thất bại", problemMessage(res), "danger");
      render();
      return;
    }

    f.error = null;
    f.saved = DTO_MAPPERS.fromGameDto(res.data);
    f.gameCode = "";
    f.name = "";
    f.isActive = true;
    showToast("Đã thêm Game mới", `${f.saved.name} (${f.saved.gameCode})`, "success");
    await loadGames();
  }

  async function toggleGameActive(game) {
    const nextActive = !game.isActive;
    const res = await apiRequest(ENDPOINTS.adminGameById(game.gameId), {
      method: "PATCH",
      body: DTO_MAPPERS.toUpdateGameRequest({ isActive: nextActive }),
    });

    if (!res.ok) {
      showToast("Cập nhật trạng thái Game thất bại", problemMessage(res), "danger");
      return;
    }

    showToast(
      "Đã cập nhật trạng thái Game",
      `${game.name} → IsActive = ${nextActive ? "true (Hoạt động)" : "false (Tạm ngưng)"}`,
      "success"
    );
    await loadGames();
  }

  async function loadFeeConfig() {
    if (!getSession().isAuthenticated) return;
    const res = await apiRequest(ENDPOINTS.adminEconomyFee);
    if (res.ok && res.data) {
      const cfg = DTO_MAPPERS.fromPlatformFeeConfigDto(res.data);
      state.fee.config = cfg;
      state.fee.error = null;
      state.fee.form.feeBasisPoints = String(cfg.feeBasisPoints);
      state.fee.form.expectedVersion = String(cfg.version);
    } else {
      state.fee.error = res;
      showToast("Lỗi tải cấu hình TaxBurn (/admin/economy/fee)", problemMessage(res), "danger");
    }
    render();
  }

  async function submitFeeUpdate() {
    const f = state.fee.form;
    const bps = Number(f.feeBasisPoints);
    if (!Number.isInteger(bps) || bps < 0 || bps > 5000) {
      showToast("Mức phí không hợp lệ", "FeeBasisPoints phải là số nguyên từ 0 đến 5000 (0% – 50%).", "warning");
      return;
    }

    const idemKey = f.idempotencyKey.trim() || newUuid();
    f.idempotencyKey = idemKey;

    const res = await apiRequest(ENDPOINTS.adminEconomyFee, {
      method: "PUT",
      idempotencyKey: idemKey,
      body: DTO_MAPPERS.toUpdatePlatformFeeRequest({
        feeBasisPoints: bps,
        reason: f.reason,
        expectedVersion: f.expectedVersion,
      }),
    });

    if (!res.ok) {
      f.error = res;
      f.saved = null;
      showToast("Cập nhật TaxBurn thất bại", problemMessage(res), "danger");
      render();
      return;
    }

    const cfg = DTO_MAPPERS.fromPlatformFeeConfigDto(res.data);
    state.fee.config = cfg;
    f.error = null;
    f.saved = cfg;
    f.feeBasisPoints = String(cfg.feeBasisPoints);
    f.expectedVersion = String(cfg.version);
    f.idempotencyKey = newUuid();
    showToast(
      "Đã cập nhật cấu hình TaxBurn",
      `Mức phí mới: ${cfg.feeBasisPoints} bps (${formatBpsToPct(cfg.feeBasisPoints)}) • v${cfg.version}`,
      "success"
    );
    render();
  }

  async function loadOverview() {
    if (!getSession().isAuthenticated) return;
    const res = await apiRequest(ENDPOINTS.adminAnalytics, {
      query: {
        day: state.overviewDay,
        gameId: state.overviewGameId,
      },
    });
    if (res.ok && res.data) {
      state.overview = res.data;
      state.overviewError = null;
    } else {
      state.overview = null;
      state.overviewError = res;
      showToast("Lỗi ADM-01 (Analytics Overview)", problemMessage(res), "danger");
    }
    render();
  }

  async function loadHistory() {
    if (!getSession().isAuthenticated) return;
    const res = await apiRequest(ENDPOINTS.adminAnalyticsHistory, {
      query: {
        from: state.history.from,
        to: state.history.to,
        gameId: state.history.gameId,
        templateId: state.history.templateId,
        page: state.history.page,
        pageSize: state.history.pageSize,
      },
    });
    if (res.ok && res.data) {
      state.history.items = Array.isArray(res.data.items) ? res.data.items : [];
      state.history.totalCount = res.data.totalCount ?? state.history.items.length;
      state.history.error = null;
    } else {
      state.history.items = [];
      state.history.totalCount = 0;
      state.history.error = res;
      showToast("Lỗi ADM-02 (Market Daily Summaries)", problemMessage(res), "danger");
    }
    render();
  }

  async function refreshAll() {
    if (!getSession().isAuthenticated) {
      render();
      return;
    }
    await Promise.all([loadGames(), loadFeeConfig(), loadOverview(), loadHistory()]);
  }

  function renderGamesSection() {
    const gState = state.games;
    const f = gState.createForm;

    return `
      <div class="card">
        <div class="card-header">
          <div>
            <h3 class="card-title">1. Quản lý Games kết nối sàn (<code>/api/v1/admin/games</code>)</h3>
            <p class="card-subtitle">Bật/tắt <code>IsActive</code> từng Game hoặc đăng ký Game mới cho hệ sinh thái đa game</p>
          </div>
          <button id="btnRefreshAdminGames" type="button" class="btn btn-sm btn-secondary">↻ Làm mới Games</button>
        </div>

        ${gState.error ? renderProblemAlert(gState.error) : ""}

        <div class="table-wrap" style="margin-bottom:14px;">
          <table>
            <thead>
              <tr>
                <th>Game</th>
                <th>GameCode</th>
                <th>GameId</th>
                <th>Trạng thái (IsActive)</th>
                <th>Cập nhật lúc</th>
                <th>Thao tác</th>
              </tr>
            </thead>
            <tbody>
              ${
                gState.items.length === 0
                  ? `<tr><td colspan="6" class="text-muted" style="text-align:center;padding:18px;">Chưa có Game nào trong hệ thống.</td></tr>`
                  : gState.items
                      .map(
                        (g, idx) => `
                      <tr>
                        <td>${gameBadge(g.name, g.gameCode)}</td>
                        <td class="mono"><strong>${escapeHtml(g.gameCode)}</strong></td>
                        <td>${renderIdChip(g.gameId)}</td>
                        <td>${g.isActive ? `<span class="badge badge-success">Active (true)</span>` : `<span class="badge badge-danger">Inactive (false)</span>`}</td>
                        <td>${escapeHtml(formatDateTime(g.updatedAt || g.createdAt))}</td>
                        <td>
                          <button type="button" class="btn btn-xs ${g.isActive ? "btn-danger" : "btn-success"}" data-toggle-game-idx="${idx}">
                            ${g.isActive ? "Tắt IsActive" : "Bật IsActive"}
                          </button>
                        </td>
                      </tr>`
                      )
                      .join("")
              }
            </tbody>
          </table>
        </div>

        <div class="trace-section mb-0">
          <div class="trace-section-header">
            <h4 class="trace-section-title">Thêm Game mới (<code>POST /api/v1/admin/games</code>)</h4>
          </div>
          <form id="adminCreateGameForm">
            <div class="form-row">
              <div class="form-group">
                <label for="newGameCode">GameCode (VD: STAR_ODYSSEY)</label>
                <input id="newGameCode" type="text" maxlength="64" required value="${escapeHtml(f.gameCode)}" placeholder="MY_GAME_CODE" />
              </div>
              <div class="form-group">
                <label for="newGameName">Tên hiển thị (Name)</label>
                <input id="newGameName" type="text" maxlength="200" required value="${escapeHtml(f.name)}" placeholder="Star Odyssey" />
              </div>
              <div class="form-group" style="max-width:140px;justify-content:flex-end;">
                <label class="checkbox-inline" style="padding:8px 0;">
                  <input id="newGameActive" type="checkbox" ${f.isActive ? "checked" : ""} />
                  IsActive = true
                </label>
              </div>
              <button type="submit" class="btn btn-primary">+ Thêm Game</button>
            </div>
            ${f.error ? renderProblemAlert(f.error) : ""}
            ${
              f.saved
                ? `<div class="alert alert-success mb-0">✓ Đã tạo Game <strong>${escapeHtml(f.saved.name)}</strong> (<code>${escapeHtml(f.saved.gameCode)}</code>).</div>`
                : ""
            }
          </form>
        </div>
      </div>
    `;
  }

  function renderFeeSection() {
    const cfg = state.fee.config;
    const f = state.fee.form;
    const pctVal = Number.isFinite(Number(f.feeBasisPoints)) ? (Number(f.feeBasisPoints) / 100).toFixed(2) : "0.00";

    return `
      <div class="card">
        <div class="card-header">
          <div>
            <h3 class="card-title">2. Cấu hình % Phí đốt TaxBurn (<code>/api/v1/admin/economy/fee</code>)</h3>
            <p class="card-subtitle">Đơn vị <code>FeeBasisPoints</code> (100 bps = 1%, miền 0 – 5000 bps = 0% – 50%) • Đồng bộ sang Redis cho Marketplace</p>
          </div>
          <button id="btnRefreshAdminFee" type="button" class="btn btn-sm btn-secondary">↻ Làm mới Phí</button>
        </div>

        ${state.fee.error ? renderProblemAlert(state.fee.error) : ""}

        ${
          cfg
            ? `
          <div class="grid-3" style="margin-bottom:14px;">
            <div class="stat-box">
              <div class="stat-label">Thuế đốt hiện hành (TaxBurn)</div>
              <div class="stat-value text-accent">${formatBpsToPct(cfg.feeBasisPoints)}</div>
              <div class="stat-meta"><code class="mono">${escapeHtml(cfg.feeBasisPoints)} bps</code></div>
            </div>
            <div class="stat-box">
              <div class="stat-label">Phiên bản cấu hình (Version)</div>
              <div class="stat-value">v${escapeHtml(cfg.version)}</div>
              <div class="stat-meta">Optimistic concurrency control</div>
            </div>
            <div class="stat-box">
              <div class="stat-label">Cập nhật lần cuối</div>
              <div class="stat-value" style="font-size:15px;margin-top:8px;">${escapeHtml(formatDateTime(cfg.updatedAt))}</div>
              <div class="stat-meta">Áp dụng cho mọi tin đăng mới</div>
            </div>
          </div>`
            : ""
        }

        <div class="trace-section mb-0">
          <div class="trace-section-header">
            <h4 class="trace-section-title">Cập nhật cấu hình TaxBurn (<code>PUT /api/v1/admin/economy/fee</code>)</h4>
            <div class="preset-group" style="margin-top:0;">
              <button type="button" class="btn btn-xs btn-secondary" data-fee-preset="250">2.5% (250 bps)</button>
              <button type="button" class="btn btn-xs btn-secondary" data-fee-preset="500">5.0% (500 bps)</button>
              <button type="button" class="btn btn-xs btn-secondary" data-fee-preset="1000">10.0% (1000 bps)</button>
            </div>
          </div>

          <div class="idem-bar">
            <label for="adminFeeIdemKey">Idempotency-Key:</label>
            <input id="adminFeeIdemKey" type="text" value="${escapeHtml(f.idempotencyKey)}" />
            <button id="btnAdminFeeGenIdem" type="button" class="btn btn-xs btn-secondary">Tạo key mới</button>
          </div>

          <form id="adminFeeForm">
            <div class="form-row">
              <div class="form-group">
                <label for="adminFeeBps">FeeBasisPoints (0 – 5000)</label>
                <input id="adminFeeBps" type="number" min="0" max="5000" step="1" required value="${escapeHtml(f.feeBasisPoints)}" />
              </div>
              <div class="form-group">
                <label for="adminFeePct">Tương đương (%)</label>
                <input id="adminFeePct" type="number" min="0" max="50" step="0.01" value="${escapeHtml(pctVal)}" />
              </div>
              <div class="form-group" style="max-width:170px;">
                <label for="adminFeeExpectedVer">expectedVersion</label>
                <input id="adminFeeExpectedVer" type="number" min="1" value="${escapeHtml(f.expectedVersion)}" placeholder="Tự khớp" />
              </div>
            </div>

            <div class="form-row">
              <div class="form-group">
                <label for="adminFeeReason">Lý do cập nhật (reason)</label>
                <input id="adminFeeReason" type="text" maxlength="500" value="${escapeHtml(f.reason)}" placeholder="Lý do điều chỉnh phí sàn..." />
              </div>
            </div>

            ${f.error ? renderProblemAlert(f.error) : ""}
            ${
              f.saved
                ? `<div class="alert alert-success">✓ Đã lưu TaxBurn: <strong>${escapeHtml(f.saved.feeBasisPoints)} bps (${formatBpsToPct(f.saved.feeBasisPoints)})</strong> — v${escapeHtml(f.saved.version)}.</div>`
                : ""
            }

            <div class="form-row mb-0">
              <button type="submit" class="btn btn-primary">Lưu cấu hình TaxBurn</button>
            </div>
          </form>
        </div>
      </div>
    `;
  }

  function renderOverviewSection() {
    const ov = state.overview;
    const gamesList = getCachedGames();
    const isPartial = Boolean(ov && (ov.partial || (ov.unavailableSources && ov.unavailableSources.length > 0)));
    const unavailable = ov?.unavailableSources || [];
    const hasSupply = Boolean(ov?.gemSupply);
    const hasActiveCount = ov !== null && ov.activeListingCount !== null && ov.activeListingCount !== undefined;

    return `
      <div class="card">
        <div class="card-header">
          <div>
            <h3 class="card-title">3. Tổng quan kinh tế ngày (ADM-01)</h3>
            <p class="card-subtitle"><code>GET /api/v1/admin/analytics</code> — Tổng hợp Trade Facts thực tế + Wallet Supply + Active Listings</p>
          </div>
          <form id="adminOverviewForm" class="form-row" style="margin-bottom:0;">
            <select id="adminOverviewGame">
              <option value="">Tất cả Game</option>
              ${gamesList
                .map(
                  (g) =>
                    `<option value="${escapeHtml(g.gameId)}" ${
                      state.overviewGameId.toLowerCase() === String(g.gameId).toLowerCase() ? "selected" : ""
                    }>${escapeHtml(g.name)}</option>`
                )
                .join("")}
            </select>
            <input id="adminOverviewDay" type="date" value="${escapeHtml(state.overviewDay)}" />
            <button type="submit" class="btn btn-sm btn-primary">Xem ngày</button>
          </form>
        </div>

        ${state.overviewError ? renderProblemAlert(state.overviewError) : ""}

        ${
          isPartial
            ? `<div class="alert alert-warning">
                <strong>⚠ Dữ liệu không đầy đủ (<code>partial = true</code>):</strong>
                Nguồn đang lỗi: ${unavailable.map((s) => `<span class="badge badge-danger" style="margin-left:4px;">${escapeHtml(s)}</span>`).join("")}
                — Các chỉ số từ nguồn lỗi hiển thị <strong>N/A</strong>.
              </div>`
            : ""
        }

        ${
          ov
            ? `
          <div class="grid-4" style="margin-bottom:12px;">
            <div class="stat-box">
              <div class="stat-label">Số giao dịch (tradeCount)</div>
              <div class="stat-value text-accent">${formatGem(ov.tradeCount)}</div>
              <div class="stat-meta">Ngày: <strong>${escapeHtml(ov.day)}</strong> ${ov.gameId ? `• ${escapeHtml(getGameName(ov.gameId))}` : "• Toàn sàn"}</div>
            </div>
            <div class="stat-box">
              <div class="stat-label">Sản lượng item (volume)</div>
              <div class="stat-value">${formatGem(ov.volume)}</div>
              <div class="stat-meta">Tổng số lượng vật phẩm khớp lệnh</div>
            </div>
            <div class="stat-box">
              <div class="stat-label">Tổng giao dịch (totalGrossGem)</div>
              <div class="stat-value text-success">${formatGem(ov.totalGrossGem)} <span style="font-size:12px;">Gem</span></div>
              <div class="stat-meta">Doanh số theo giá thị trường thực tế</div>
            </div>
            <div class="stat-box">
              <div class="stat-label">Tổng thuế đốt (totalFeeGem)</div>
              <div class="stat-value text-warning">${formatGem(ov.totalFeeGem)} <span style="font-size:12px;">Gem</span></div>
              <div class="stat-meta">TaxBurn sink</div>
            </div>
          </div>

          <div class="grid-4">
            <div class="stat-box">
              <div class="stat-label">Tin đang mở bán (activeListingCount)</div>
              <div class="stat-value ${hasActiveCount ? "text-accent" : "text-danger"}">${hasActiveCount ? formatGem(ov.activeListingCount) : "N/A"}</div>
              <div class="stat-meta">Nguồn: Marketplace SQL</div>
            </div>
            <div class="stat-box">
              <div class="stat-label">Tổng cung Gem (gemSupply.totalGem)</div>
              <div class="stat-value ${hasSupply ? "" : "text-danger"}">${hasSupply ? formatGem(ov.gemSupply.totalGem) : "N/A"}</div>
              <div class="stat-meta">Nguồn: Wallet SQL</div>
            </div>
            <div class="stat-box">
              <div class="stat-label">Gem đang Hold (gemSupply.heldGem)</div>
              <div class="stat-value ${hasSupply ? "text-warning" : "text-danger"}">${hasSupply ? formatGem(ov.gemSupply.heldGem) : "N/A"}</div>
              <div class="stat-meta">Escrow + Bid Hold đang khóa</div>
            </div>
            <div class="stat-box">
              <div class="stat-label">Gem khả dụng (gemSupply.availableGem)</div>
              <div class="stat-value ${hasSupply ? "text-success" : "text-danger"}">${hasSupply ? formatGem(ov.gemSupply.availableGem) : "N/A"}</div>
              <div class="stat-meta">Cập nhật: ${escapeHtml(formatDateTime(ov.asOf))}</div>
            </div>
          </div>`
            : !state.overviewError
              ? `<div class="empty-placeholder">Chưa có dữ liệu tổng quan. Bấm "Xem ngày" để tải.</div>`
              : ""
        }
      </div>
    `;
  }

  function renderHistorySection() {
    const h = state.history;
    const gamesList = getCachedGames();
    const totalPages = Math.max(1, Math.ceil(h.totalCount / h.pageSize));

    return `
      <div class="card">
        <div class="card-header">
          <div>
            <h3 class="card-title">4. Thống kê thị trường — Market_Daily_Summaries (ADM-02)</h3>
            <p class="card-subtitle"><code>GET /api/v1/admin/analytics/history</code> — Tách theo <strong>(Ngày, Game, Vật phẩm/Template)</strong> hoàn toàn theo giá thị trường thực tế</p>
          </div>
        </div>

        <form id="adminHistoryForm" class="form-row">
          <div class="form-group" style="max-width:165px;">
            <label for="adminHistFrom">Từ ngày (from)</label>
            <input id="adminHistFrom" type="date" required value="${escapeHtml(h.from)}" />
          </div>
          <div class="form-group" style="max-width:165px;">
            <label for="adminHistTo">Đến trước ngày (to)</label>
            <input id="adminHistTo" type="date" required value="${escapeHtml(h.to)}" />
          </div>
          <div class="form-group" style="max-width:185px;">
            <label for="adminHistGame">Game (tuỳ chọn)</label>
            <select id="adminHistGame">
              <option value="">Tất cả Game</option>
              ${gamesList
                .map(
                  (g) =>
                    `<option value="${escapeHtml(g.gameId)}" ${
                      h.gameId.toLowerCase() === String(g.gameId).toLowerCase() ? "selected" : ""
                    }>${escapeHtml(g.name)}</option>`
                )
                .join("")}
            </select>
          </div>
          <div class="form-group" style="min-width:230px;">
            <label for="adminHistTemplate">Vật phẩm / Template (tuỳ chọn)</label>
            <select id="adminHistTemplate">
              <option value="">Tất cả Template</option>
              ${SEED_TEMPLATES.map(
                (t) =>
                  `<option value="${t.templateId}" ${h.templateId === t.templateId ? "selected" : ""}>[${escapeHtml(t.gameName)}] ${escapeHtml(t.name)} (${escapeHtml(t.externalItemCode)})</option>`
              ).join("")}
            </select>
          </div>
          <div class="form-group" style="max-width:100px;">
            <label for="adminHistPageSize">pageSize</label>
            <input id="adminHistPageSize" type="number" min="1" max="100" value="${escapeHtml(h.pageSize)}" />
          </div>
          <button type="submit" class="btn btn-primary">Truy vấn</button>
        </form>

        ${h.error ? renderProblemAlert(h.error) : ""}

        <div class="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Ngày (day)</th>
                <th>Game</th>
                <th>Vật phẩm / Template</th>
                <th>tradeCount</th>
                <th>volume</th>
                <th>totalGrossGem</th>
                <th>totalFeeGem</th>
                <th>Giá thấp nhất</th>
                <th>Giá cao nhất</th>
                <th>Giá TB thực tế</th>
              </tr>
            </thead>
            <tbody>
              ${
                h.items.length === 0
                  ? `<tr><td colspan="10" class="text-muted" style="text-align:center;padding:22px;">Không có bản ghi thống kê nào trong khoảng [${escapeHtml(h.from)}, ${escapeHtml(h.to)}).</td></tr>`
                  : h.items
                      .map((row) => {
                        const tpl = getTemplateInfo(row.templateId);
                        const name = tpl?.name || getTemplateName(row.templateId);
                        const gameLabel = getGameName(row.gameId, tpl?.gameName || "");
                        return `
                          <tr>
                            <td class="mono"><strong>${escapeHtml(row.day)}</strong></td>
                            <td>
                              ${gameBadge(gameLabel, tpl?.gameCode || "")}
                            </td>
                            <td>
                              ${name ? `<div><strong>${escapeHtml(name)}</strong> ${tpl?.externalItemCode ? `<code class="text-muted" style="font-size:11px;">${escapeHtml(tpl.externalItemCode)}</code>` : ""}</div>` : ""}
                              ${renderIdChip(row.templateId)}
                            </td>
                            <td class="mono">${formatGem(row.tradeCount)}</td>
                            <td class="mono">${formatGem(row.volume)}</td>
                            <td class="mono text-success">${formatGem(row.totalGrossGem)}</td>
                            <td class="mono text-warning">${formatGem(row.totalFeeGem)}</td>
                            <td class="mono">${row.minUnitPrice !== null && row.minUnitPrice !== undefined ? formatGem(row.minUnitPrice) : "—"}</td>
                            <td class="mono">${row.maxUnitPrice !== null && row.maxUnitPrice !== undefined ? formatGem(row.maxUnitPrice) : "—"}</td>
                            <td class="mono text-accent" style="font-weight:700;">${formatGem(row.referencePrice)}</td>
                          </tr>
                        `;
                      })
                      .join("")
              }
            </tbody>
          </table>
        </div>

        <div class="pagination-bar">
          <span>Trang ${h.page} / ${totalPages} (Tổng ${h.totalCount} dòng)</span>
          <div class="header-actions">
            <button id="btnAdminHistPrev" type="button" class="btn btn-xs btn-secondary" ${h.page <= 1 ? "disabled" : ""}>← Trước</button>
            <button id="btnAdminHistNext" type="button" class="btn btn-xs btn-secondary" ${h.page >= totalPages ? "disabled" : ""}>Sau →</button>
          </div>
        </div>
      </div>
    `;
  }

  function render() {
    if (!getSession().isAuthenticated) {
      panel.innerHTML = `<div class="card"><div class="alert alert-warning mb-0">Vui lòng đăng nhập tài khoản <strong>PlatformAdmin</strong> (<code>admin@marketplace.local</code>) để sử dụng PlatformAdmin Portal.</div></div>`;
      return;
    }

    panel.innerHTML = `
      ${renderGamesSection()}
      ${renderFeeSection()}
      ${renderOverviewSection()}
      ${renderHistorySection()}
    `;

    bindEvents();
  }

  function bindEvents() {
    // Games
    panel.querySelector("#btnRefreshAdminGames")?.addEventListener("click", loadGames);
    panel.querySelectorAll("[data-toggle-game-idx]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const g = state.games.items[Number(btn.dataset.toggleGameIdx)];
        if (g) toggleGameActive(g);
      });
    });
    panel.querySelector("#newGameCode")?.addEventListener("input", (e) => {
      state.games.createForm.gameCode = e.target.value;
    });
    panel.querySelector("#newGameName")?.addEventListener("input", (e) => {
      state.games.createForm.name = e.target.value;
    });
    panel.querySelector("#newGameActive")?.addEventListener("change", (e) => {
      state.games.createForm.isActive = e.target.checked;
    });
    panel.querySelector("#adminCreateGameForm")?.addEventListener("submit", (e) => {
      e.preventDefault();
      createGame();
    });

    // Economy TaxBurn Fee
    panel.querySelector("#btnRefreshAdminFee")?.addEventListener("click", loadFeeConfig);
    panel.querySelector("#btnAdminFeeGenIdem")?.addEventListener("click", () => {
      state.fee.form.idempotencyKey = newUuid();
      const input = panel.querySelector("#adminFeeIdemKey");
      if (input) input.value = state.fee.form.idempotencyKey;
    });
    panel.querySelector("#adminFeeIdemKey")?.addEventListener("input", (e) => {
      state.fee.form.idempotencyKey = e.target.value;
    });
    panel.querySelector("#adminFeeBps")?.addEventListener("input", (e) => {
      state.fee.form.feeBasisPoints = e.target.value;
      const pctInput = panel.querySelector("#adminFeePct");
      const n = Number(e.target.value);
      if (pctInput && Number.isFinite(n)) pctInput.value = (n / 100).toFixed(2);
    });
    panel.querySelector("#adminFeePct")?.addEventListener("input", (e) => {
      const pct = Number(e.target.value);
      if (Number.isFinite(pct)) {
        const bps = Math.round(pct * 100);
        state.fee.form.feeBasisPoints = String(bps);
        const bpsInput = panel.querySelector("#adminFeeBps");
        if (bpsInput) bpsInput.value = String(bps);
      }
    });
    panel.querySelectorAll("[data-fee-preset]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const bps = btn.dataset.feePreset;
        state.fee.form.feeBasisPoints = bps;
        const bpsInput = panel.querySelector("#adminFeeBps");
        const pctInput = panel.querySelector("#adminFeePct");
        if (bpsInput) bpsInput.value = bps;
        if (pctInput) pctInput.value = (Number(bps) / 100).toFixed(2);
      });
    });
    panel.querySelector("#adminFeeExpectedVer")?.addEventListener("input", (e) => {
      state.fee.form.expectedVersion = e.target.value;
    });
    panel.querySelector("#adminFeeReason")?.addEventListener("input", (e) => {
      state.fee.form.reason = e.target.value;
    });
    panel.querySelector("#adminFeeForm")?.addEventListener("submit", (e) => {
      e.preventDefault();
      submitFeeUpdate();
    });

    // Overview
    panel.querySelector("#adminOverviewForm")?.addEventListener("submit", (e) => {
      e.preventDefault();
      state.overviewDay = panel.querySelector("#adminOverviewDay").value || getTodayHoChiMinh();
      state.overviewGameId = panel.querySelector("#adminOverviewGame").value;
      loadOverview();
    });

    // History
    panel.querySelector("#adminHistoryForm")?.addEventListener("submit", (e) => {
      e.preventDefault();
      state.history.from = panel.querySelector("#adminHistFrom").value;
      state.history.to = panel.querySelector("#adminHistTo").value;
      state.history.gameId = panel.querySelector("#adminHistGame").value;
      state.history.templateId = panel.querySelector("#adminHistTemplate").value;
      state.history.pageSize = Number(panel.querySelector("#adminHistPageSize").value || 15);
      state.history.page = 1;
      loadHistory();
    });

    panel.querySelector("#btnAdminHistPrev")?.addEventListener("click", () => {
      if (state.history.page > 1) {
        state.history.page -= 1;
        loadHistory();
      }
    });
    panel.querySelector("#btnAdminHistNext")?.addEventListener("click", () => {
      state.history.page += 1;
      loadHistory();
    });
  }

  return {
    init: render,
    refresh: refreshAll,
    render,
  };
}

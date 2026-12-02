// Central HTTP Client, Endpoints, DTO Mappers, Auth Token Store, Activity Log, ProblemDetails & UI Helpers

const STORAGE_KEYS = {
  baseUrl: "p2p_api_base_url",
  accessToken: "p2p_access_token",
  refreshToken: "p2p_refresh_token",
  user: "p2p_user_profile",
  demoRbac: "p2p_demo_rbac_all_tabs",
};

export const SEED_GAMES = [
  {
    gameId: "20000000-0000-4000-8000-000000000001",
    gameCode: "CHRONO_BLADE",
    name: "Chrono Blade",
    isActive: true,
  },
  {
    gameId: "20000000-0000-4000-8000-000000000002",
    gameCode: "AETHER_REALM",
    name: "Aether Realm",
    isActive: true,
  },
];

export const SEED_TEMPLATES = [
  {
    templateId: "11111111-1111-4111-8111-000000000001",
    gameId: "20000000-0000-4000-8000-000000000001",
    gameCode: "CHRONO_BLADE",
    gameName: "Chrono Blade",
    externalItemCode: "CB_LONGSWORD_01",
    name: "Longsword",
  },
  {
    templateId: "11111111-1111-4111-8111-000000000002",
    gameId: "20000000-0000-4000-8000-000000000001",
    gameCode: "CHRONO_BLADE",
    gameName: "Chrono Blade",
    externalItemCode: "CB_SHIELD_01",
    name: "Aegis Knight Shield",
  },
  {
    templateId: "11111111-1111-4111-8111-000000000003",
    gameId: "20000000-0000-4000-8000-000000000001",
    gameCode: "CHRONO_BLADE",
    gameName: "Chrono Blade",
    externalItemCode: "CB_POTION_01",
    name: "Greater Healing Potion",
  },
  {
    templateId: "11111111-1111-4111-8111-000000000004",
    gameId: "20000000-0000-4000-8000-000000000001",
    gameCode: "CHRONO_BLADE",
    gameName: "Chrono Blade",
    externalItemCode: "CB_ORE_01",
    name: "Starlight Ore",
  },
  {
    templateId: "11111111-1111-4111-8111-000000000005",
    gameId: "20000000-0000-4000-8000-000000000001",
    gameCode: "CHRONO_BLADE",
    gameName: "Chrono Blade",
    externalItemCode: "CB_SOULBOUND_01",
    name: "Soulbound Starter Blade",
  },
  {
    templateId: "11111111-1111-4111-8111-000000000006",
    gameId: "20000000-0000-4000-8000-000000000002",
    gameCode: "AETHER_REALM",
    gameName: "Aether Realm",
    externalItemCode: "AR_LONGSWORD_01",
    name: "Longsword",
  },
  {
    templateId: "11111111-1111-4111-8111-000000000007",
    gameId: "20000000-0000-4000-8000-000000000002",
    gameCode: "AETHER_REALM",
    gameName: "Aether Realm",
    externalItemCode: "AR_STAFF_01",
    name: "Frost Crystal Staff",
  },
];

export const SEED_USERS = {
  admin: {
    userId: "10000000-0000-4000-8000-000000000001",
    label: "Platform Admin",
    email: "admin@marketplace.local",
    role: "PlatformAdmin",
  },
  cs: {
    userId: "10000000-0000-4000-8000-000000000002",
    label: "CS Staff",
    email: "cs@marketplace.local",
    role: "CS",
  },
  seller: {
    userId: "10000000-0000-4000-8000-000000000003",
    label: "Demo Seller",
    email: "seller@marketplace.local",
    role: "Player",
  },
  buyer: {
    userId: "10000000-0000-4000-8000-000000000004",
    label: "Demo Buyer",
    email: "buyer@marketplace.local",
    role: "Player",
  },
  buyerFull: {
    userId: "10000000-0000-4000-8000-000000000005",
    label: "Full-Inv Buyer",
    email: "buyer.full@marketplace.local",
    role: "Player",
  },
};

let cachedGames = [...SEED_GAMES];

export function getCachedGames() {
  return cachedGames;
}

export function setCachedGames(games) {
  if (Array.isArray(games) && games.length > 0) {
    cachedGames = games.map(DTO_MAPPERS.fromGameDto);
  }
}

export async function fetchGamesCatalog(activeOnly = false) {
  if (!getSession().isAuthenticated) return cachedGames;
  const res = await apiRequest(ENDPOINTS.inventoryGames, {
    query: activeOnly ? { activeOnly: "true" } : undefined,
    retryOn401: false,
  });
  if (res.ok && Array.isArray(res.data) && res.data.length > 0) {
    setCachedGames(res.data);
  }
  return cachedGames;
}

export function getGameById(gameId) {
  if (!gameId) return null;
  const target = String(gameId).toLowerCase();
  return cachedGames.find((g) => String(g.gameId).toLowerCase() === target) || null;
}

export function getGameName(gameId, fallback = "") {
  const found = getGameById(gameId);
  if (found) return found.name;
  return fallback || (gameId ? shortId(gameId, 10) : "—");
}

export function getTemplateInfo(templateId) {
  const target = String(templateId || "").toLowerCase();
  return SEED_TEMPLATES.find((t) => t.templateId.toLowerCase() === target) || null;
}

export function getTemplateName(templateId) {
  const found = getTemplateInfo(templateId);
  return found ? found.name : "";
}

export function getUserLabel(userId) {
  if (!userId) return "";
  const target = String(userId).toLowerCase();
  const found = Object.values(SEED_USERS).find((u) => u.userId.toLowerCase() === target);
  return found ? found.label : "";
}

// Centralized Gateway Route Registry Endpoints (100% aligned with GatewayRouteRegistry.cs)
export const ENDPOINTS = {
  authDemoConfig: "/demo-config",
  authLogin: "/api/v1/auth/login",
  authGoogle: "/api/v1/auth/google",
  authRefresh: "/api/v1/auth/refresh",
  authLogout: "/api/v1/auth/logout",
  authMe: "/api/v1/auth/me",

  walletMe: "/api/v1/wallet/balance",
  walletLedger: "/api/v1/wallet/transactions",
  walletPackages: "/api/v1/wallet/top-up-packages",
  walletTopUp: "/api/v1/wallet/top-ups",
  walletTopUpOrder: (id) => `/api/v1/wallet/top-ups/${encodeURIComponent(id)}`,

  inventoryMe: "/api/v1/inventory/items",
  inventoryGames: "/api/v1/inventory/games",

  listings: "/api/v1/marketplace/listings",
  listingsMine: "/api/v1/marketplace/my-listings",
  listingDetail: (id) => `/api/v1/marketplace/listings/${encodeURIComponent(id)}`,
  listingCancel: (id) => `/api/v1/marketplace/listings/${encodeURIComponent(id)}`,
  listingBuy: (id) => `/api/v1/marketplace/listings/${encodeURIComponent(id)}/purchase`,
  listingBids: (id) => `/api/v1/marketplace/listings/${encodeURIComponent(id)}/bids`,

  tradesMine: "/api/v1/marketplace/history",
  tradeDetail: (id) => `/api/v1/marketplace/trades/${encodeURIComponent(id)}`,
  tradeConfirm: (id) => `/api/v1/marketplace/trades/${encodeURIComponent(id)}/confirm`,
  tradeDispute: (id) => `/api/v1/marketplace/trades/${encodeURIComponent(id)}/dispute`,
  tradeReceipt: (id) => `/api/v1/marketplace/trades/${encodeURIComponent(id)}/receipt`,
  tradeReceiptVerify: (id) => `/api/v1/marketplace/trades/${encodeURIComponent(id)}/receipt/verify`,

  adminAnalytics: "/api/v1/admin/analytics",
  adminAnalyticsHistory: "/api/v1/admin/analytics/history",
  adminGames: "/api/v1/admin/games",
  adminGameById: (gameId) => `/api/v1/admin/games/${encodeURIComponent(gameId)}`,
  adminEconomyFee: "/api/v1/admin/economy/fee",
  adminTradeTrace: (tradeId) => `/api/v1/admin/trades/${encodeURIComponent(tradeId)}/trace`,
  adminTradesSearch: "/api/v1/admin/trades",
  adminModerateUser: (userId) => `/api/v1/admin/users/${encodeURIComponent(userId)}/status`,
  adminDisputes: "/api/v1/admin/disputes",
  adminDisputeResolve: (tradeId) => `/api/v1/admin/disputes/${encodeURIComponent(tradeId)}/resolve`,
};

// Centralized DTO Request/Response Mappers — adjust field names in one place if T12 integration changes
export const DTO_MAPPERS = {
  // --- Request Builders ---
  toCreateListingRequest({ itemId, quantity, listingType, unitPrice, startingPrice, minBidIncrement, durationSeconds }) {
    if (listingType === "Auction") {
      return {
        itemId,
        quantity: Number(quantity),
        listingType: "Auction",
        unitPrice: 0,
        startingPrice: Number(startingPrice),
        minBidIncrement: Number(minBidIncrement || 10),
        durationSeconds: Number(durationSeconds || 60),
      };
    }
    return {
      itemId,
      quantity: Number(quantity),
      listingType: "FixedPrice",
      unitPrice: Number(unitPrice),
      startingPrice: 0,
      minBidIncrement: 10,
      durationSeconds: 60,
    };
  },

  toPlaceBidRequest(amount) {
    return { amount: Number(amount) };
  },

  toDisputeTradeRequest(reason) {
    return { reason: String(reason || "").trim() };
  },

  toCreateGameRequest({ gameCode, name, isActive = true }) {
    return {
      gameCode: String(gameCode || "").trim(),
      name: String(name || "").trim(),
      isActive: Boolean(isActive),
    };
  },

  toUpdateGameRequest({ name, isActive }) {
    const payload = {};
    if (name !== undefined && name !== null) payload.name = String(name).trim();
    if (isActive !== undefined && isActive !== null) payload.isActive = Boolean(isActive);
    return payload;
  },

  toUpdatePlatformFeeRequest({ feeBasisPoints, reason, expectedVersion }) {
    const payload = {
      feeBasisPoints: Number(feeBasisPoints),
      reason: String(reason || "").trim() || null,
    };
    if (expectedVersion !== undefined && expectedVersion !== null && expectedVersion !== "") {
      payload.expectedVersion = Number(expectedVersion);
    }
    return payload;
  },

  toResolveDisputeRequest({ decision, resolutionNote }) {
    const note = String(resolutionNote || "").trim();
    return {
      decision: String(decision || "").trim(),
      reason: note,
      resolutionNote: note,
    };
  },

  // --- Response Normalizers ---
  fromGameDto(raw) {
    if (!raw) return null;
    return {
      gameId: raw.gameId,
      gameCode: raw.gameCode || "",
      name: raw.name || raw.gameName || "",
      isActive: raw.isActive !== undefined ? Boolean(raw.isActive) : true,
      createdAt: raw.createdAt || null,
      updatedAt: raw.updatedAt || null,
    };
  },

  fromInventoryItemDto(raw) {
    if (!raw) return null;
    return {
      itemId: raw.itemId,
      ownerId: raw.ownerId,
      gameId: raw.gameId,
      gameCode: raw.gameCode || "",
      gameName: raw.gameName || getGameName(raw.gameId),
      templateId: raw.templateId,
      externalItemCode: raw.externalItemCode || "",
      name: raw.name || raw.itemName || "Unknown Item",
      itemMetadataJson: raw.itemMetadataJson || "{}",
      tradable: Boolean(raw.tradable),
      quantity: Number(raw.quantity ?? 1),
      status: raw.status || "Available",
      listingId: raw.listingId || null,
      tradeId: raw.tradeId || null,
    };
  },

  fromListingDto(raw) {
    if (!raw) return null;
    return {
      listingId: raw.listingId,
      sellerId: raw.sellerId,
      gameId: raw.gameId,
      gameCode: raw.gameCode || "",
      gameName: raw.gameName || getGameName(raw.gameId),
      itemId: raw.itemId,
      templateId: raw.templateId,
      externalItemCode: raw.externalItemCode || "",
      itemName: raw.itemName || raw.name || "Unknown Item",
      itemMetadataJson: raw.itemMetadataJson || "{}",
      quantity: Number(raw.quantity ?? 1),
      listingType: raw.listingType || "FixedPrice",
      unitPrice: Number(raw.unitPrice ?? 0),
      grossGem: Number(raw.grossGem ?? 0),
      startingPrice: Number(raw.startingPrice ?? 0),
      minBidIncrement: Number(raw.minBidIncrement ?? 1),
      currentHighestBid: raw.currentHighestBid ?? null,
      highestBidderId: raw.highestBidderId || null,
      bidCount: Number(raw.bidCount ?? 0),
      endsAt: raw.endsAt || null,
      status: raw.status || "Active",
      version: raw.version ?? 1,
      createdAt: raw.createdAt || null,
      updatedAt: raw.updatedAt || null,
    };
  },

  fromBidDto(raw) {
    if (!raw) return null;
    return {
      bidId: raw.bidId,
      listingId: raw.listingId,
      bidderId: raw.bidderId,
      amount: Number(raw.amount ?? 0),
      status: raw.status || "Active",
      createdAt: raw.createdAt || null,
    };
  },

  fromTradeDto(raw) {
    if (!raw) return null;
    return {
      tradeId: raw.tradeId,
      listingId: raw.listingId,
      gameId: raw.gameId || null,
      buyerId: raw.buyerId,
      sellerId: raw.sellerId,
      itemId: raw.itemId,
      templateId: raw.templateId,
      winningBidId: raw.winningBidId || null,
      quantity: Number(raw.quantity ?? 1),
      unitPrice: Number(raw.unitPrice ?? 0),
      grossGem: Number(raw.grossGem ?? 0),
      feeGem: Number(raw.feeGem ?? 0),
      sellerNetGem: Number(raw.sellerNetGem ?? 0),
      status: raw.status || "HoldingFunds",
      failureCode: raw.failureCode || null,
      requiresReview: Boolean(raw.requiresReview),
      confirmDeadlineAt: raw.confirmDeadlineAt || null,
      confirmedAt: raw.confirmedAt || null,
      disputedAt: raw.disputedAt || null,
      disputeReason: raw.disputeReason || null,
      hasTransferReceipt: Boolean(raw.hasTransferReceipt),
      hasSettlementReceipt: Boolean(raw.hasSettlementReceipt),
      createdAt: raw.createdAt || null,
      updatedAt: raw.updatedAt || null,
      completedAt: raw.completedAt || null,
    };
  },

  fromTradeReceiptDto(raw) {
    if (!raw) return null;
    return {
      tradeId: raw.tradeId,
      listingId: raw.listingId,
      gameId: raw.gameId,
      status: raw.status,
      transferReceipt: raw.transferReceipt || null,
      settlementReceipt: raw.settlementReceipt || null,
    };
  },

  fromReceiptVerificationDto(raw) {
    if (!raw) return null;
    return {
      tradeId: raw.tradeId,
      allVerified: Boolean(raw.allVerified),
      inventoryReceipt: raw.inventoryReceipt || { present: false, verified: false, message: "Chưa có dữ liệu." },
      walletReceipt: raw.walletReceipt || { present: false, verified: false, message: "Chưa có dữ liệu." },
      verifiedAt: raw.verifiedAt || null,
    };
  },

  fromPlatformFeeConfigDto(raw) {
    if (!raw) return null;
    const bps = Number(raw.feeBasisPoints ?? 0);
    return {
      feeBasisPoints: bps,
      feePercent: raw.feePercent !== undefined ? Number(raw.feePercent) : bps / 100,
      version: Number(raw.version ?? 1),
      updatedAt: raw.updatedAt || null,
    };
  },
};

const listeners = {
  session: new Set(),
  logs: new Set(),
};

const activityLogs = [];
const MAX_LOGS = 80;
let refreshPromise = null;

// --- Storage & Session ---
export function getApiBaseUrl() {
  return (localStorage.getItem(STORAGE_KEYS.baseUrl) ?? "").trim().replace(/\/+$/, "");
}

export function setApiBaseUrl(url) {
  const clean = (url ?? "").trim().replace(/\/+$/, "");
  localStorage.setItem(STORAGE_KEYS.baseUrl, clean);
  return clean;
}

export function getDemoRbacEnabled() {
  return localStorage.getItem(STORAGE_KEYS.demoRbac) === "1";
}

export function setDemoRbacEnabled(enabled) {
  localStorage.setItem(STORAGE_KEYS.demoRbac, enabled ? "1" : "0");
}

export function getSession() {
  const accessToken = localStorage.getItem(STORAGE_KEYS.accessToken) || null;
  const refreshToken = localStorage.getItem(STORAGE_KEYS.refreshToken) || null;
  let user = null;
  try {
    const raw = localStorage.getItem(STORAGE_KEYS.user);
    if (raw) user = JSON.parse(raw);
  } catch {
    user = null;
  }
  return { accessToken, refreshToken, user, isAuthenticated: Boolean(accessToken) };
}

export function setSession({ accessToken, refreshToken, user }) {
  if (accessToken !== undefined) {
    if (accessToken) localStorage.setItem(STORAGE_KEYS.accessToken, accessToken);
    else localStorage.removeItem(STORAGE_KEYS.accessToken);
  }
  if (refreshToken !== undefined) {
    if (refreshToken) localStorage.setItem(STORAGE_KEYS.refreshToken, refreshToken);
    else localStorage.removeItem(STORAGE_KEYS.refreshToken);
  }
  if (user !== undefined) {
    if (user) localStorage.setItem(STORAGE_KEYS.user, JSON.stringify(user));
    else localStorage.removeItem(STORAGE_KEYS.user);
  }
  const snap = getSession();
  listeners.session.forEach((fn) => fn(snap));
}

export function clearSession() {
  localStorage.removeItem(STORAGE_KEYS.accessToken);
  localStorage.removeItem(STORAGE_KEYS.refreshToken);
  localStorage.removeItem(STORAGE_KEYS.user);
  const snap = getSession();
  listeners.session.forEach((fn) => fn(snap));
}

export function onSessionChange(fn) {
  listeners.session.add(fn);
  return () => listeners.session.delete(fn);
}

// --- Activity Log ---
export function getActivityLogs() {
  return activityLogs;
}

export function clearActivityLogs() {
  activityLogs.length = 0;
  listeners.logs.forEach((fn) => fn(activityLogs));
}

export function onLogsChange(fn) {
  listeners.logs.add(fn);
  return () => listeners.logs.delete(fn);
}

function pushActivityLog(entry) {
  activityLogs.unshift({
    id: crypto.randomUUID(),
    timestamp: new Date().toISOString(),
    ...entry,
  });
  if (activityLogs.length > MAX_LOGS) activityLogs.pop();
  listeners.logs.forEach((fn) => fn(activityLogs));
}

// --- Core HTTP Client ---
export function newUuid() {
  return crypto.randomUUID();
}

function extractProblemDetails(contentType, body, status) {
  if (!body || typeof body !== "object") return null;
  const isProblem =
    (contentType || "").toLowerCase().includes("application/problem+json") ||
    (status >= 400 && (body.title || body.detail || body.code || body.errors));
  if (!isProblem) return null;

  const flatErrors = [];
  if (Array.isArray(body.errors)) {
    body.errors.forEach((e) => flatErrors.push(typeof e === "string" ? e : JSON.stringify(e)));
  } else if (body.errors && typeof body.errors === "object") {
    Object.entries(body.errors).forEach(([field, msgs]) => {
      const list = Array.isArray(msgs) ? msgs : [msgs];
      list.forEach((m) => flatErrors.push(`${field}: ${m}`));
    });
  }

  return {
    type: body.type || "",
    title: body.title || `HTTP ${status}`,
    status: body.status || status,
    code: body.code || body.errorCode || body.extensions?.code || "",
    detail: body.detail || body.message || "",
    traceId: body.traceId || body.extensions?.traceId || "",
    errors: flatErrors,
  };
}

async function performRefreshToken() {
  if (refreshPromise) return refreshPromise;

  const { refreshToken } = getSession();
  if (!refreshToken) return false;

  refreshPromise = (async () => {
    try {
      const res = await apiRequest(ENDPOINTS.authRefresh, {
        method: "POST",
        body: { refreshToken },
        auth: false,
        retryOn401: false,
      });
      if (!res.ok || !res.data) {
        clearSession();
        return false;
      }
      const nextAccess = res.data.accessToken;
      const nextRefresh = res.data.refreshToken || refreshToken;
      const nextUser = res.data.user || getSession().user;
      if (!nextAccess) {
        clearSession();
        return false;
      }
      setSession({ accessToken: nextAccess, refreshToken: nextRefresh, user: nextUser });
      return true;
    } catch {
      clearSession();
      return false;
    } finally {
      refreshPromise = null;
    }
  })();

  return refreshPromise;
}

export async function refreshAccessToken() {
  return performRefreshToken();
}

export async function apiRequest(path, options = {}) {
  const {
    method = "GET",
    body = undefined,
    query = undefined,
    auth = true,
    idempotencyKey = undefined,
    headers: customHeaders = {},
    retryOn401 = true,
  } = options;

  let fullPath = path;
  if (query && typeof query === "object") {
    const params = new URLSearchParams();
    Object.entries(query).forEach(([k, v]) => {
      if (v !== undefined && v !== null && v !== "") params.set(k, String(v));
    });
    const qs = params.toString();
    if (qs) fullPath += (fullPath.includes("?") ? "&" : "?") + qs;
  }

  const url = `${getApiBaseUrl()}${fullPath}`;
  const correlationId = newUuid();
  const headers = {
    Accept: "application/json, application/problem+json",
    "X-Correlation-ID": correlationId,
    ...customHeaders,
  };

  if (body !== undefined) {
    headers["Content-Type"] = "application/json";
  }
  if (idempotencyKey) {
    headers["Idempotency-Key"] = idempotencyKey;
  }
  if (auth) {
    const { accessToken } = getSession();
    if (accessToken) headers.Authorization = `Bearer ${accessToken}`;
  }

  const startedAt = performance.now();
  let response;
  try {
    response = await fetch(url, {
      method,
      headers,
      body: body !== undefined ? JSON.stringify(body) : undefined,
    });
  } catch (networkErr) {
    const durationMs = Math.round(performance.now() - startedAt);
    const problem = {
      title: "Network Error",
      status: 0,
      code: "NETWORK_ERROR",
      detail: networkErr?.message || "Không thể kết nối tới API Gateway",
      traceId: "",
      errors: [],
    };
    pushActivityLog({
      method,
      path: fullPath,
      status: 0,
      ok: false,
      durationMs,
      correlationId,
      idempotencyKey: idempotencyKey || "",
      location: "",
      problem,
    });
    return { ok: false, status: 0, data: null, problem, headers: new Headers(), correlationId };
  }

  const durationMs = Math.round(performance.now() - startedAt);
  const contentType = response.headers.get("content-type") || "";
  const respCorrelationId = response.headers.get("x-correlation-id") || correlationId;
  const locationHeader = response.headers.get("location") || "";

  let data = null;
  if (response.status !== 204) {
    const text = await response.text();
    if (text) {
      try {
        data = JSON.parse(text);
      } catch {
        data = text;
      }
    }
  }

  const problem = extractProblemDetails(contentType, data, response.status);

  // Tuyệt đối không lưu token hay password trong Activity Log
  pushActivityLog({
    method,
    path: fullPath,
    status: response.status,
    ok: response.ok,
    durationMs,
    correlationId: respCorrelationId,
    idempotencyKey: idempotencyKey || "",
    location: locationHeader,
    problem,
  });

  if (
    response.status === 401 &&
    auth &&
    retryOn401 &&
    !fullPath.includes("/auth/refresh") &&
    !fullPath.includes("/auth/login")
  ) {
    const refreshed = await performRefreshToken();
    if (refreshed) {
      return apiRequest(path, { ...options, retryOn401: false });
    }
  }

  return {
    ok: response.ok,
    status: response.status,
    data,
    problem,
    headers: response.headers,
    correlationId: respCorrelationId,
    location: locationHeader,
  };
}

// --- Formatters & Security Helpers ---
export function escapeHtml(value) {
  return String(value ?? "")
    .replaceAll("&", "\x26amp;")
    .replaceAll("<", "\x26lt;")
    .replaceAll(">", "\x26gt;")
    .replaceAll('"', "\x26quot;")
    .replaceAll("'", "\x26#39;");
}

export function formatGem(value) {
  if (value === null || value === undefined || value === "") return "0";
  try {
    const bi = BigInt(String(value).split(".")[0]);
    return bi.toLocaleString("vi-VN");
  } catch {
    const num = Number(value);
    return Number.isFinite(num) ? Math.trunc(num).toLocaleString("vi-VN") : String(value);
  }
}

export function formatSignedGem(value) {
  if (value === null || value === undefined || value === "") return "0";
  try {
    const bi = BigInt(String(value).split(".")[0]);
    if (bi > 0n) return `+${bi.toLocaleString("vi-VN")}`;
    return bi.toLocaleString("vi-VN");
  } catch {
    return formatGem(value);
  }
}

export function formatVnd(value) {
  const num = Number(value || 0);
  return `${num.toLocaleString("vi-VN")} ₫`;
}

export function formatDateTime(iso) {
  if (!iso) return "—";
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return String(iso);
  return d.toLocaleString("vi-VN", {
    hour12: false,
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
  });
}

export function formatCountdown(targetIso, nowMs = Date.now()) {
  if (!targetIso) return { text: "—", remainingSec: -1, expired: false, urgent: false };
  const targetMs = new Date(targetIso).getTime();
  if (Number.isNaN(targetMs)) return { text: "—", remainingSec: -1, expired: false, urgent: false };
  const diffMs = targetMs - nowMs;
  if (diffMs <= 0) {
    return { text: "00:00", remainingSec: 0, expired: true, urgent: true };
  }
  const totalSec = Math.ceil(diffMs / 1000);
  const hours = Math.floor(totalSec / 3600);
  const mins = Math.floor((totalSec % 3600) / 60);
  const secs = totalSec % 60;
  const mm = String(mins).padStart(2, "0");
  const ss = String(secs).padStart(2, "0");
  const text = hours > 0 ? `${String(hours).padStart(2, "0")}:${mm}:${ss}` : `${mm}:${ss}`;
  return { text, remainingSec: totalSec, expired: false, urgent: totalSec <= 15 };
}

export function getTodayHoChiMinh() {
  return new Intl.DateTimeFormat("en-CA", {
    timeZone: "Asia/Ho_Chi_Minh",
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).format(new Date());
}

export function addDaysYmd(ymd, deltaDays) {
  const [y, m, d] = String(ymd).split("-").map(Number);
  const dt = new Date(Date.UTC(y, m - 1, d + deltaDays));
  const yy = dt.getUTCFullYear();
  const mm = String(dt.getUTCMonth() + 1).padStart(2, "0");
  const dd = String(dt.getUTCDate()).padStart(2, "0");
  return `${yy}-${mm}-${dd}`;
}

export function shortId(id, len = 10) {
  const s = String(id ?? "");
  return s.length > len ? `${s.slice(0, len)}…` : s;
}

export function renderIdChip(id, label = "") {
  if (!id) return `<span class="text-muted">—</span>`;
  const safe = escapeHtml(id);
  const shown = escapeHtml(shortId(id, 12));
  return `<span class="id-chip" title="${safe}">
    ${label ? `<span class="text-muted">${escapeHtml(label)}:</span>` : ""}
    <span>${shown}</span>
    <button type="button" class="id-chip-copy" data-copy="${safe}">copy</button>
  </span>`;
}

export function gameBadge(gameName, gameCode = "") {
  const code = String(gameCode || "").toUpperCase();
  const name = gameName || getGameName(null, gameCode || "Game");
  let cls = "badge-game-default";
  if (code.includes("CHRONO") || String(name).toLowerCase().includes("chrono")) {
    cls = "badge-game-chrono";
  } else if (code.includes("AETHER") || String(name).toLowerCase().includes("aether")) {
    cls = "badge-game-aether";
  }
  return `<span class="badge ${cls}" title="${escapeHtml(gameCode || name)}">${escapeHtml(name)}</span>`;
}

export function listingTypeBadge(listingType) {
  const isAuction = String(listingType || "").toLowerCase() === "auction";
  return isAuction
    ? `<span class="badge badge-purple">Auction</span>`
    : `<span class="badge badge-info">FixedPrice</span>`;
}

export function statusBadge(status) {
  const s = String(status || "Unknown");
  const lower = s.toLowerCase();
  let cls = "badge-muted";
  if (["active", "completed", "succeeded", "paid", "available", "finalized", "settled", "won", "valid"].includes(lower)) {
    cls = "badge-success";
  } else if (
    [
      "pending",
      "pendinglock",
      "processing",
      "locked",
      "pendingsettlement",
      "traderestricted",
      "holdingfunds",
      "transferring",
      "awaitingconfirmation",
      "settling",
      "finalizing",
      "reversingitem",
      "releasingfunds",
      "held",
      "retrying",
      "unknown",
      "notsettled",
      "reversed",
      "outbid",
    ].includes(lower)
  ) {
    cls = "badge-warning";
  } else if (["failed", "createfailed", "banned", "cancelled", "rejected", "expired", "disputed", "tampered", "invalid"].includes(lower)) {
    cls = "badge-danger";
  } else if (["taxburn", "platformadmin", "auction"].includes(lower)) {
    cls = "badge-purple";
  } else if (["cs", "sold", "player", "topup", "settlementcredit", "settlementdebit", "hold", "release", "released", "fixedprice"].includes(lower)) {
    cls = "badge-info";
  }
  return `<span class="badge ${cls}">${escapeHtml(s)}</span>`;
}

export function problemMessage(res, fallback = "Yêu cầu thất bại") {
  if (res?.problem) {
    const code = res.problem.code ? `[${res.problem.code}] ` : "";
    return `${code}${res.problem.detail || res.problem.title || fallback}`;
  }
  return fallback;
}

export function renderProblemAlert(res) {
  if (!res?.problem) return "";
  const p = res.problem;
  return `
    <div class="alert alert-danger">
      <div>
        <strong>HTTP ${escapeHtml(p.status)}</strong>
        ${p.code ? `<code>${escapeHtml(p.code)}</code> — ` : ""}
        ${escapeHtml(p.detail || p.title)}
      </div>
      ${p.errors?.length ? `<ul style="margin:6px 0 0 18px;padding:0;">${p.errors.map((e) => `<li>${escapeHtml(e)}</li>`).join("")}</ul>` : ""}
      ${p.traceId ? `<div style="margin-top:6px;">${renderIdChip(p.traceId, "traceId")}</div>` : ""}
    </div>
  `;
}

// --- Steam-style Item Metadata Inspect Modal ---
function formatMetadataKeyLabel(key) {
  return String(key || "")
    .replace(/([a-z0-9])([A-Z])/g, "$1 $2")
    .replace(/[_-]+/g, " ")
    .replace(/^./, (c) => c.toUpperCase());
}

function formatMetadataValueHtml(val) {
  if (val === null || val === undefined) return `<span class="inspect-val-muted">—</span>`;
  if (typeof val === "boolean") {
    return val
      ? `<span class="inspect-chip inspect-chip-ok">true</span>`
      : `<span class="inspect-chip inspect-chip-muted">false</span>`;
  }
  if (Array.isArray(val)) {
    if (val.length === 0) return `<span class="inspect-val-muted">[]</span>`;
    return `<div class="inspect-chip-list">${val
      .map((entry) => `<span class="inspect-chip">${escapeHtml(typeof entry === "object" ? JSON.stringify(entry) : String(entry))}</span>`)
      .join("")}</div>`;
  }
  if (typeof val === "object") {
    return `<code class="inspect-inline-json">${escapeHtml(JSON.stringify(val))}</code>`;
  }
  return `<span class="inspect-val-text">${escapeHtml(String(val))}</span>`;
}

export function openInspectModal(item) {
  if (!item) return;
  const itemName = item.itemName || item.name || "Unknown Item";
  const gameName = item.gameName || getGameName(item.gameId);
  const gameCode = item.gameCode || getGameById(item.gameId)?.gameCode || "";
  const extCode = item.externalItemCode || getTemplateInfo(item.templateId)?.externalItemCode || "—";
  const tradable = item.tradable !== undefined ? Boolean(item.tradable) : true;
  const rawMeta = typeof item.itemMetadataJson === "string" ? item.itemMetadataJson : JSON.stringify(item.itemMetadataJson ?? {});

  let parsed = null;
  let parseError = false;
  try {
    const trimmed = (rawMeta || "").trim();
    if (trimmed) {
      const obj = JSON.parse(trimmed);
      if (obj && typeof obj === "object" && !Array.isArray(obj)) {
        parsed = obj;
      } else if (Array.isArray(obj) && obj.length > 0) {
        parsed = { attributes: obj };
      } else {
        parsed = {};
      }
    } else {
      parsed = {};
    }
  } catch {
    parseError = true;
  }

  const displayNameFromMeta = parsed && typeof parsed.displayName === "string" ? parsed.displayName : "";
  const entries = parsed ? Object.entries(parsed).filter(([k]) => k !== "displayName") : [];

  const statsHtml = parseError
    ? `
      <div class="inspect-raw-warn">Không thể parse JSON thuộc tính — hiển thị dữ liệu gốc:</div>
      <pre class="inspect-raw-box">${escapeHtml(rawMeta)}</pre>
    `
    : entries.length === 0
      ? `<div class="inspect-empty">Vật phẩm không có thuộc tính mở rộng trong <code>itemMetadataJson</code>.</div>`
      : `
        <div class="inspect-stats-grid">
          ${entries
            .map(
              ([key, value]) => `
            <div class="inspect-stat-tile">
              <div class="inspect-stat-key">${escapeHtml(formatMetadataKeyLabel(key))}</div>
              <div class="inspect-stat-val">${formatMetadataValueHtml(value)}</div>
            </div>
          `
            )
            .join("")}
        </div>
      `;

  const body = openModal(
    `Inspect vật phẩm — ${itemName}`,
    `
      <div class="inspect-steam-card">
        <div class="inspect-hero">
          <div class="inspect-hero-top">
            <div>
              <div class="inspect-item-title">${escapeHtml(displayNameFromMeta || itemName)}</div>
              ${
                displayNameFromMeta && displayNameFromMeta !== itemName
                  ? `<div class="inspect-template-sub">Template: ${escapeHtml(itemName)}</div>`
                  : ""
              }
            </div>
            <div class="inspect-badges">
              <span class="inspect-pill inspect-pill-game">${escapeHtml(gameName)}</span>
              <span class="inspect-pill ${tradable ? "inspect-pill-tradable" : "inspect-pill-soulbound"}">
                ${tradable ? "✓ Tradable" : "🔒 Soulbound (Non-Tradable)"}
              </span>
            </div>
          </div>

          <div class="inspect-code-row">
            <span class="inspect-code-tag">Code: <code>${escapeHtml(extCode)}</code></span>
            ${gameCode ? `<span class="inspect-code-tag">Game: <code>${escapeHtml(gameCode)}</code></span>` : ""}
            ${item.quantity !== undefined ? `<span class="inspect-code-tag">Số lượng: <code>×${escapeHtml(item.quantity)}</code></span>` : ""}
          </div>
        </div>

        <div class="inspect-section-label">Thuộc tính vật phẩm (itemMetadataJson)</div>
        ${statsHtml}

        <details class="inspect-raw-details">
          <summary>Xem JSON gốc (raw itemMetadataJson)</summary>
          <pre class="inspect-raw-box">${escapeHtml(parsed ? JSON.stringify(parsed, null, 2) : rawMeta)}</pre>
        </details>

        <div class="inspect-footer-ids">
          ${item.itemId ? renderIdChip(item.itemId, "itemId") : ""}
          ${item.templateId ? renderIdChip(item.templateId, "templateId") : ""}
          ${item.listingId ? renderIdChip(item.listingId, "listingId") : ""}
        </div>

        <div class="inspect-actions">
          <button type="button" id="btnCloseInspectModal" class="btn btn-sm btn-secondary">Đóng Inspect</button>
        </div>
      </div>
    `,
    { large: true, darkInspect: true }
  );

  body?.querySelector("#btnCloseInspectModal")?.addEventListener("click", closeModal);
}

// --- Shared Trade Receipt & HMAC Verification Modal ---
export async function openReceiptModal(tradeId) {
  const body = openModal(
    "Biên lai giao dịch & Xác thực chữ ký HMAC",
    `<div class="empty-placeholder"><span class="spinner"></span> Đang tải biên lai từ Marketplace...</div>`,
    { large: true }
  );
  if (!body) return;

  let receiptData = null;
  let verifyData = null;
  let verifyLoading = false;
  let verifyError = null;

  const renderReceiptContent = () => {
    const tr = receiptData?.transferReceipt || null;
    const sr = receiptData?.settlementReceipt || null;
    const invVer = verifyData?.inventoryReceipt || null;
    const walVer = verifyData?.walletReceipt || null;
    // Hide seller payout and fee breakdown when viewed by the buyer
    const session = getSession();
    const currentUserId = String(session?.user?.userId || "").toLowerCase();
    const currentRole = String(session?.user?.role || "");
    const isStaff = currentRole === "PlatformAdmin" || currentRole === "CS";
    const buyerId = String(sr?.buyerId || tr?.buyerId || "").toLowerCase();
    const sellerId = String(sr?.sellerId || tr?.sellerId || "").toLowerCase();
    const isBuyerView = Boolean(!isStaff && currentUserId && buyerId && currentUserId === buyerId && currentUserId !== sellerId);

    const renderVerifyPill = (check) => {
      if (!check) return "";
      if (!check.present) {
        return `<span class="badge badge-muted">Chưa phát hành</span>`;
      }
      return check.verified
        ? `<span class="badge badge-success">✓ Hợp lệ (Valid)</span>`
        : `<span class="badge badge-danger">✕ Không hợp lệ (Tampered)</span>`;
    };

    body.innerHTML = `
      <div style="display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:8px;margin-bottom:12px;">
        <div style="display:flex;flex-wrap:wrap;gap:6px;align-items:center;">
          ${renderIdChip(tradeId, "tradeId")}
          ${receiptData?.gameId ? gameBadge(getGameName(receiptData.gameId)) : ""}
          ${receiptData?.status ? statusBadge(receiptData.status) : ""}
        </div>
        <button type="button" id="btnVerifyReceiptNow" class="btn btn-sm btn-primary" ${verifyLoading ? "disabled" : ""}>
          ${verifyLoading ? `<span class="spinner"></span> Đang xác thực...` : "🔐 Kiểm tra xác thực biên lai"}
        </button>
      </div>

      ${verifyError ? renderProblemAlert(verifyError) : ""}

      ${
        verifyData
          ? `
        <div class="alert ${verifyData.allVerified ? "alert-success" : "alert-danger"}">
          <strong>${verifyData.allVerified ? "✓ Xác thực tổng thể: HỢP LỆ (All Verified)" : "✕ Xác thực tổng thể: CHƯA HỢP LỆ / TAMPERED"}</strong>
          <div style="font-size:12px;margin-top:4px;">
            Inventory TransferReceipt: <strong>${escapeHtml(invVer?.message || "—")}</strong> •
            Wallet SettlementReceipt: <strong>${escapeHtml(walVer?.message || "—")}</strong>
          </div>
          <div class="text-muted" style="font-size:11px;margin-top:2px;">Verified at: ${escapeHtml(formatDateTime(verifyData.verifiedAt))}</div>
        </div>`
          : ""
      }

      <div class="grid-2">
        <!-- TransferReceipt (Inventory) -->
        <div class="trace-section mb-0">
          <div class="trace-section-header">
            <h4 class="trace-section-title">1. TransferReceipt (Inventory.API)</h4>
            ${renderVerifyPill(invVer)}
          </div>
          ${
            tr
              ? `
            <div class="item-kv-list">
              <div class="item-kv"><span class="text-muted">transferId</span>${renderIdChip(tr.transferId)}</div>
              <div class="item-kv"><span class="text-muted">itemId</span>${renderIdChip(tr.itemId)}</div>
              <div class="item-kv"><span class="text-muted">Game</span>${gameBadge(getGameName(tr.gameId))}</div>
              <div class="item-kv"><span class="text-muted">sellerId</span>${renderIdChip(tr.sellerId)}</div>
              <div class="item-kv"><span class="text-muted">buyerId</span>${renderIdChip(tr.buyerId)}</div>
              <div class="item-kv"><span class="text-muted">quantity</span><strong class="mono">×${escapeHtml(tr.quantity)}</strong></div>
              <div class="item-kv"><span class="text-muted">deliveredAt</span><span>${escapeHtml(formatDateTime(tr.deliveredAt))}</span></div>
              <div class="item-kv"><span class="text-muted">HMAC Signature</span>${renderIdChip(tr.signature, "sig")}</div>
            </div>
            ${invVer ? `<div class="receipt-check-note ${invVer.verified ? "text-success" : "text-danger"}">${escapeHtml(invVer.message)}</div>` : ""}
          `
              : `<div class="alert alert-info mb-0">Chưa có <code>TransferReceipt</code> (vật phẩm chưa hoàn tất bàn giao).</div>`
          }
        </div>

        <!-- SettlementReceipt (Wallet) -->
        <div class="trace-section mb-0">
          <div class="trace-section-header">
            <h4 class="trace-section-title">2. SettlementReceipt (Wallet.API)</h4>
            ${renderVerifyPill(walVer)}
          </div>
          ${
            sr
              ? `
            <div class="item-kv-list">
              <div class="item-kv"><span class="text-muted">${isBuyerView ? "Tổng thanh toán (grossGem)" : "grossGem"}</span><strong class="mono">${formatGem(sr.grossGem)} Gem</strong></div>
              ${
                !isBuyerView
                  ? `<div class="item-kv"><span class="text-muted">feeGem (TaxBurn)</span><strong class="mono text-warning">${formatGem(sr.feeGem)} Gem</strong></div>
              <div class="item-kv"><span class="text-muted">sellerNetGem</span><strong class="mono text-success">${formatGem(sr.sellerNetGem)} Gem</strong></div>`
                  : ""
              }
              <div class="item-kv"><span class="text-muted">buyerId</span>${renderIdChip(sr.buyerId)}</div>
              <div class="item-kv"><span class="text-muted">sellerId</span>${renderIdChip(sr.sellerId)}</div>
              <div class="item-kv"><span class="text-muted">settledAt</span><span>${escapeHtml(formatDateTime(sr.settledAt))}</span></div>
              <div class="item-kv"><span class="text-muted">ledgerEntryIds</span><span class="mono">${Array.isArray(sr.ledgerEntryIds) ? (isBuyerView ? "Đã đối chiếu sổ cái ví" : `${sr.ledgerEntryIds.length} bút toán (Trừ Buyer / Cộng Seller / Đốt phí)`) : "—"}</span></div>
              <div class="item-kv"><span class="text-muted">HMAC Signature</span>${renderIdChip(sr.signature, "sig")}</div>
            </div>
            ${walVer ? `<div class="receipt-check-note ${walVer.verified ? "text-success" : "text-danger"}">${escapeHtml(walVer.message)}</div>` : ""}
          `
              : `<div class="alert alert-warning mb-0">Chưa có <code>SettlementReceipt</code> (Escrow chưa giải ngân — đang chờ xác nhận hoặc đang khiếu nại).</div>`
          }
        </div>
      </div>

      <div class="modal-footer">
        <button type="button" class="btn btn-sm btn-secondary" id="btnCloseReceiptModal">Đóng</button>
      </div>
    `;

    body.querySelector("#btnCloseReceiptModal")?.addEventListener("click", closeModal);
    body.querySelector("#btnVerifyReceiptNow")?.addEventListener("click", async () => {
      verifyLoading = true;
      verifyError = null;
      renderReceiptContent();
      const vRes = await apiRequest(ENDPOINTS.tradeReceiptVerify(tradeId), { method: "POST" });
      verifyLoading = false;
      if (vRes.ok && vRes.data) {
        verifyData = DTO_MAPPERS.fromReceiptVerificationDto(vRes.data);
        showToast(
          verifyData.allVerified ? "Biên lai hợp lệ (Valid)" : "Cảnh báo xác thực biên lai",
          `Inventory: ${verifyData.inventoryReceipt.verified ? "Valid" : "Invalid"} • Wallet: ${verifyData.walletReceipt.present ? (verifyData.walletReceipt.verified ? "Valid" : "Invalid") : "Pending"}`,
          verifyData.allVerified ? "success" : "danger"
        );
      } else {
        verifyError = vRes;
        showToast("Lỗi xác thực biên lai", problemMessage(vRes), "danger");
      }
      renderReceiptContent();
    });
  };

  const res = await apiRequest(ENDPOINTS.tradeReceipt(tradeId));
  if (!res.ok || !res.data) {
    body.innerHTML = `
      ${renderProblemAlert(res) || `<div class="alert alert-warning">Không tải được biên lai cho giao dịch này.</div>`}
      <div class="modal-footer">
        <button type="button" class="btn btn-sm btn-secondary" id="btnCloseReceiptErr">Đóng</button>
      </div>
    `;
    body.querySelector("#btnCloseReceiptErr")?.addEventListener("click", closeModal);
    return;
  }

  receiptData = DTO_MAPPERS.fromTradeReceiptDto(res.data);
  renderReceiptContent();
}

// --- Toast & Modal ---
export function showToast(title, message = "", type = "info", durationMs = 4200) {
  const container = document.getElementById("toastContainer");
  if (!container) return;
  const el = document.createElement("div");
  el.className = `toast toast-${type}`;
  el.innerHTML = `
    <div>
      <div class="toast-title">${escapeHtml(title)}</div>
      ${message ? `<div class="toast-msg">${escapeHtml(message)}</div>` : ""}
    </div>
    <button type="button" class="btn btn-xs btn-ghost" aria-label="Đóng">✕</button>
  `;
  const close = () => el.remove();
  el.querySelector("button")?.addEventListener("click", close);
  container.appendChild(el);
  if (durationMs > 0) setTimeout(close, durationMs);
}

let activeModalCleanup = null;

export function openModal(title, htmlContent, { large = false, darkInspect = false, onClose = null } = {}) {
  const backdrop = document.getElementById("modalBackdrop");
  const dialog = document.getElementById("modalDialog");
  const titleEl = document.getElementById("modalTitle");
  const bodyEl = document.getElementById("modalBody");
  if (!backdrop || !dialog || !titleEl || !bodyEl) return null;

  if (typeof activeModalCleanup === "function") {
    activeModalCleanup();
    activeModalCleanup = null;
  }

  titleEl.textContent = title;
  bodyEl.innerHTML = htmlContent;
  dialog.classList.toggle("modal-lg", Boolean(large));
  dialog.classList.toggle("modal-steam-inspect", Boolean(darkInspect));
  backdrop.classList.remove("hidden");
  activeModalCleanup = onClose;
  return bodyEl;
}

export function closeModal() {
  const backdrop = document.getElementById("modalBackdrop");
  const dialog = document.getElementById("modalDialog");
  const bodyEl = document.getElementById("modalBody");
  if (typeof activeModalCleanup === "function") {
    activeModalCleanup();
    activeModalCleanup = null;
  }
  if (backdrop) backdrop.classList.add("hidden");
  if (dialog) dialog.classList.remove("modal-steam-inspect");
  if (bodyEl) bodyEl.innerHTML = "";
}

export async function copyToClipboard(text) {
  try {
    await navigator.clipboard.writeText(text);
    showToast("Đã copy", shortId(text, 36), "info", 1800);
  } catch {
    showToast("Không thể copy", text, "warning", 2500);
  }
}

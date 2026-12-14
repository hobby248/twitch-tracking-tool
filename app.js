const STORAGE = {
  autoUpdateEnabled: "twitchPin.autoUpdateEnabled",
  watchTimeEnabled: "twitchPin.watchTimeEnabled",
  trackedChannels: "twitchPin.trackedChannels",
  accountProfiles: "twitchPin.accountProfiles",
  activeProfileId: "twitchPin.activeProfileId",
  twitchToken: "twitchPin.twitchToken",
  oauthState: "twitchPin.oauthState",
  viewerVolume: "twitchPin.viewerVolume",
  viewerMuted: "twitchPin.viewerMuted",
  layoutColumns: "twitchPin.layoutColumns",
  lowPerformanceMode: "twitchPin.lowPerformanceMode",
  maxActiveViewers: "twitchPin.maxActiveViewers",
  liveNotificationsEnabled: "twitchPin.liveNotificationsEnabled",
  idleCacheCleanupEnabled: "twitchPin.idleCacheCleanupEnabled",
  idleCacheCleanupDays: "twitchPin.idleCacheCleanupDays",
  oldIdleCacheCleanupMinutes: "twitchPin.idleCacheCleanupMinutes",
  navigationLock: "twitchPin.navigationLock",
  oldPinnedChannel: "twitchPin.pinnedChannel",
  oldPinnedUser: "twitchPin.pinnedUser"
};

const DEFAULT_VOLUME = 0.01;
const TWITCH_CLIENT_ID = "bnv9sqppxtdnxul1zucqvmaa5mlk1v";
const DEFAULT_PROFILE_ID = "default";
const METADATA_REFRESH_MS = 60000;
const TWITCH_BATCH_SIZE = 100;

const refs = {
  sevenTvButton: document.querySelector("#sevenTvButton"),
  closeBehaviorSelect: document.querySelector("#closeBehaviorSelect"),
  autoUpdateToggle: document.querySelector("#autoUpdateToggle"),
  checkUpdateButton: document.querySelector("#checkUpdateButton"),
  installUpdateButton: document.querySelector("#installUpdateButton"),
  updateStatus: document.querySelector("#updateStatus"),
  updateNotes: document.querySelector("#updateNotes"),
  watchTimeToggle: document.querySelector("#watchTimeToggle"),
  statisticsList: document.querySelector("#statisticsList"),
  statisticsError: document.querySelector("#statisticsError"),
  trackForm: document.querySelector("#trackForm"),
  channelInput: document.querySelector("#channelInput"),
  addButton: document.querySelector("#addButton"),
  trackBadge: document.querySelector("#trackBadge"),
  clearAllButton: document.querySelector("#clearAllButton"),
  exportTrackedButton: document.querySelector("#exportTrackedButton"),
  importTrackedButton: document.querySelector("#importTrackedButton"),
  importTrackedInput: document.querySelector("#importTrackedInput"),
  oauthRedirectUrl: document.querySelector("#oauthRedirectUrl"),
  loginWithTwitchButton: document.querySelector("#loginWithTwitchButton"),
  tokenInput: document.querySelector("#tokenInput"),
  tokenStatus: document.querySelector("#tokenStatus"),
  saveTokenButton: document.querySelector("#saveTokenButton"),
  refreshInfoButton: document.querySelector("#refreshInfoButton"),
  clearTokenButton: document.querySelector("#clearTokenButton"),
  tokenHelper: document.querySelector("#tokenHelper"),
  navigationLockToggle: document.querySelector("#navigationLockToggle"),
  layoutColumnsSelect: document.querySelector("#layoutColumnsSelect"),
  lowPerformanceModeToggle: document.querySelector("#lowPerformanceModeToggle"),
  maxActiveViewersInput: document.querySelector("#maxActiveViewersInput"),
  viewerLimitStatus: document.querySelector("#viewerLimitStatus"),
  openExtensionsFolderButton: document.querySelector("#openExtensionsFolderButton"),
  reloadExtensionsButton: document.querySelector("#reloadExtensionsButton"),
  extensionsStatusButton: document.querySelector("#extensionsStatusButton"),
  clearCacheButton: document.querySelector("#clearCacheButton"),
  exportSettingsButton: document.querySelector("#exportSettingsButton"),
  importSettingsButton: document.querySelector("#importSettingsButton"),
  importSettingsInput: document.querySelector("#importSettingsInput"),
  idleCacheCleanupToggle: document.querySelector("#idleCacheCleanupToggle"),
  idleCacheDaysInput: document.querySelector("#idleCacheDaysInput"),
  cacheLocationInput: document.querySelector("#cacheLocationInput"),
  browseCacheLocationButton: document.querySelector("#browseCacheLocationButton"),
  saveCacheLocationButton: document.querySelector("#saveCacheLocationButton"),
  resetCacheLocationButton: document.querySelector("#resetCacheLocationButton"),
  openCacheLocationButton: document.querySelector("#openCacheLocationButton"),
  cacheLocationStatus: document.querySelector("#cacheLocationStatus"),
  liveNotificationToggle: document.querySelector("#liveNotificationToggle"),
  enableAllNotificationsButton: document.querySelector("#enableAllNotificationsButton"),
  disableAllNotificationsButton: document.querySelector("#disableAllNotificationsButton"),
  volumeSlider: document.querySelector("#volumeSlider"),
  volumeValue: document.querySelector("#volumeValue"),
  muteButton: document.querySelector("#muteButton"),
  openTwitchLoginButton: document.querySelector("#openTwitchLoginButton"),
  onlineCount: document.querySelector("#onlineCount"),
  offlineCount: document.querySelector("#offlineCount"),
  trackedList: document.querySelector("#trackedList"),
  toast: document.querySelector("#toast")
};

const state = {
  autoUpdateEnabled: localStorage.getItem(STORAGE.autoUpdateEnabled) === "true",
  animate7tv: localStorage.getItem("twitchPin.animate7tv") !== "false",
  settingsIdle: false,
  multiMemory: localStorage.getItem("twitchPin.multiMemory") !== "false",
  chatLimit: normalizeChatLimit(localStorage.getItem("twitchPin.chatLimit")),
  watchTimeEnabled: localStorage.getItem(STORAGE.watchTimeEnabled) !== "false",
  watchStatistics: [],
  trackedChannels: loadTrackedChannels(),
  accountProfiles: loadAccountProfiles(),
  activeProfileId: localStorage.getItem(STORAGE.activeProfileId) || DEFAULT_PROFILE_ID,
  twitchToken: localStorage.getItem(STORAGE.twitchToken) || "",
  tokenInfo: null,
  metadataRefreshTimer: 0,
  metadataRefreshing: false,
  metadataReady: false,
  lastMetadataError: "",
  viewerVolume: loadViewerVolume(),
  viewerMuted: localStorage.getItem(STORAGE.viewerMuted) === "true",
  layoutColumns: normalizeLayoutColumns(localStorage.getItem(STORAGE.layoutColumns)),
  lowPerformanceMode: localStorage.getItem(STORAGE.lowPerformanceMode) === "true",
  maxActiveViewers: normalizeViewerLimit(localStorage.getItem(STORAGE.maxActiveViewers)),
  trackedListSignature: null,
  liveNotificationsEnabled: localStorage.getItem(STORAGE.liveNotificationsEnabled) !== "false",
  liveNotificationPrimed: false,
  idleCacheCleanupEnabled: localStorage.getItem(STORAGE.idleCacheCleanupEnabled) === "true",
  idleCacheCleanupDays: loadIdleCacheCleanupDays(),
  lastUserActivityAt: Date.now(),
  lastIdleCacheCleanupAt: 0,
  idleCacheCleanupTimer: 0,
  cacheLocation: "",
  effectiveCacheLocation: "",
  navigationLock: localStorage.getItem(STORAGE.navigationLock) === "true",
  channelStates: new Map(),
};

const healthRows = new Map();
bindEvents();
boot();

function bindEvents() {
  window.addEventListener("online", () => refreshChannelInfo({ silent: true, force: true }));
  window.setInterval(() => {
    if (document.hidden || state.settingsIdle) return;
    for (const entry of healthRows.values()) {
      if (Date.now() - entry.updated > 20000) {
        entry.status.textContent = "等待回報";
        entry.status.className = "badge health-warning";
        entry.detail.textContent = "請檢查直播頁面";
        entry.signIn.hidden = false;
      }
    }
  }, 5000);
  refs.sevenTvButton?.addEventListener("click", () => postAccountProfileAction("7tv", state.activeProfileId));
  refs.closeBehaviorSelect?.addEventListener("change", () => {
    window.chrome?.webview?.postMessage({ type: "close-behavior", value: refs.closeBehaviorSelect.value });
  });
  refs.exportTrackedButton?.addEventListener("click", () => {
    downloadTextFile(`twitch-tracked-channels-${new Date().toISOString().slice(0, 10)}.json`, JSON.stringify(buildTrackedExport(), null, 2));
    toast(`已匯出 ${state.trackedChannels.length} 個台主。`);
  });
  refs.importTrackedButton?.addEventListener("click", () => refs.importTrackedInput?.click());
  refs.importTrackedInput?.addEventListener("change", () => {
    const file = refs.importTrackedInput.files?.[0];
    refs.importTrackedInput.value = "";
    if (file) importTrackedFile(file);
  });
  refs.autoUpdateToggle?.addEventListener("change", () => {
    state.autoUpdateEnabled = refs.autoUpdateToggle.checked;
    localStorage.setItem(STORAGE.autoUpdateEnabled, String(state.autoUpdateEnabled));
    postUpdateSettings();
  });
  refs.checkUpdateButton?.addEventListener("click", () => postUpdateAction("check"));
  refs.installUpdateButton?.addEventListener("click", () => postUpdateAction("install"));
  refs.watchTimeToggle?.addEventListener("change", () => {
    state.watchTimeEnabled = refs.watchTimeToggle.checked;
    saveStatisticsSettings();
  });
  refs.layoutColumnsSelect?.addEventListener("change", () => {
    state.layoutColumns = normalizeLayoutColumns(refs.layoutColumnsSelect.value);
    localStorage.setItem(STORAGE.layoutColumns, String(state.layoutColumns));
    postLayoutSettings();
  });
  document.querySelector("#animate7tv")?.addEventListener("change", event => {
    state.animate7tv = event.target.checked;
    syncMemory();
  });
  document.querySelector("#multiMemory")?.addEventListener("change", event => {
    state.multiMemory = event.target.checked;
    syncMemory();
  });
  document.querySelector("#chatLimit")?.addEventListener("change", event => {
    state.chatLimit = normalizeChatLimit(event.target.value);
    syncMemory();
  });
  refs.lowPerformanceModeToggle?.addEventListener("change", () => {
    state.lowPerformanceMode = refs.lowPerformanceModeToggle.checked;
    savePerformanceSettings();
    render();
  });
  refs.maxActiveViewersInput?.addEventListener("change", () => {
    state.maxActiveViewers = normalizeViewerLimit(refs.maxActiveViewersInput.value);
    savePerformanceSettings();
    render();
  });

  refs.trackForm.addEventListener("submit", (event) => {
    event.preventDefault();
    addChannels(refs.channelInput.value);
  });

  refs.clearAllButton.addEventListener("click", () => {
    if (!state.trackedChannels.length) {
      return;
    }

    if (window.confirm("確定要清空所有追蹤台主？")) {
      clearAllChannels();
      render();
      toast("已清空追蹤清單。");
    }
  });

  refs.loginWithTwitchButton.addEventListener("click", () => {
    startTwitchOAuth();
  });

  refs.saveTokenButton.addEventListener("click", () => {
    saveTokenFromInput();
  });

  refs.refreshInfoButton.addEventListener("click", () => {
    refreshChannelInfo({ silent: false, force: true });
  });

  refs.clearTokenButton.addEventListener("click", () => {
    clearToken();
  });

  refs.navigationLockToggle?.addEventListener("change", () => {
    setNavigationLock(refs.navigationLockToggle.checked);
  });

  refs.openExtensionsFolderButton?.addEventListener("click", () => {
    postBrowserExtensionAction("open-folder");
  });

  refs.reloadExtensionsButton?.addEventListener("click", () => {
    postBrowserExtensionAction("reload");
  });

  refs.extensionsStatusButton?.addEventListener("click", () => {
    postBrowserExtensionAction("status");
  });

  refs.clearCacheButton?.addEventListener("click", () => {
    if (window.confirm("確定要清除 WebView2 暫存快取？這不會清除 Twitch 登入或追蹤清單。")) {
      postCacheAction("clear");
    }
  });

  refs.idleCacheCleanupToggle?.addEventListener("change", () => {
    setIdleCacheCleanupEnabled(refs.idleCacheCleanupToggle.checked);
  });

  refs.idleCacheDaysInput?.addEventListener("change", () => {
    setIdleCacheCleanupDays(refs.idleCacheDaysInput.value);
  });

  refs.saveCacheLocationButton?.addEventListener("click", () => {
    postCacheLocationAction("save", refs.cacheLocationInput?.value || "");
  });

  refs.resetCacheLocationButton?.addEventListener("click", () => {
    refs.cacheLocationInput.value = "";
    postCacheLocationAction("save", "");
  });

  refs.browseCacheLocationButton?.addEventListener("click", () => {
    postCacheLocationAction("browse", refs.cacheLocationInput?.value || "");
  });

  refs.openCacheLocationButton?.addEventListener("click", () => {
    postCacheLocationAction("open", refs.cacheLocationInput?.value || "");
  });

  refs.exportSettingsButton?.addEventListener("click", () => {
    exportSettings();
  });

  refs.importSettingsButton?.addEventListener("click", () => {
    refs.importSettingsInput?.click();
  });

  refs.importSettingsInput?.addEventListener("change", () => {
    const file = refs.importSettingsInput.files?.[0];
    if (file) {
      importSettingsFile(file);
    }
    refs.importSettingsInput.value = "";
  });

  refs.liveNotificationToggle?.addEventListener("change", () => {
    setLiveNotificationsEnabled(refs.liveNotificationToggle.checked);
  });

  refs.enableAllNotificationsButton?.addEventListener("click", () => {
    setAllChannelNotifications(true);
  });

  refs.disableAllNotificationsButton?.addEventListener("click", () => {
    setAllChannelNotifications(false);
  });

  refs.openTwitchLoginButton?.addEventListener("click", () => {
    postAccountProfileAction("login", state.activeProfileId);
  });

  refs.volumeSlider?.addEventListener("input", () => {
    setViewerVolume(Number(refs.volumeSlider.value) / 100);
  });

  refs.muteButton?.addEventListener("click", () => {
    setViewerMuted(!state.viewerMuted);
  });

  refs.trackedList.addEventListener("click", handleChannelAction);
  refs.trackedList.addEventListener("change", handleTrackedNotificationChange);
  window.chrome?.webview?.addEventListener("message", handleHostMessage);
  for (const eventName of ["pointerdown", "keydown", "wheel", "touchstart", "mousemove"]) {
    document.addEventListener(eventName, markUserActivity, { passive: true, capture: true });
  }
}

function boot() {
  window.chrome?.webview?.postMessage({ type: "close-behavior" });
  handleOAuthRedirect();
  ensureInitialChannelStates();
  refs.tokenInput.value = state.twitchToken;
  updateOAuthRedirectUrl();
  startMetadataRefresh();
  startIdleCacheCleanupTimer();
  syncMemory();
  postLayoutSettings();
  render();
  postStatisticsSettings();
  postUpdateSettings();
  postAudioSettings();
  postNavigationLockSettings();
  postCacheLocationAction("status", "");
  refreshChannelInfo({ silent: true });
}

function addChannels(input) {
  const requestedLogins = parseChannelInput(input);
  if (!requestedLogins.length) {
    toast("請輸入至少一個有效的 Twitch 台主帳號。");
    refs.channelInput.focus();
    return;
  }

  const existing = new Set(state.trackedChannels.map((channel) => channel.login));
  const added = [];

  for (const login of requestedLogins) {
    if (existing.has(login)) {
      continue;
    }

    const channel = {
      id: login,
      login,
      display_name: login,
      profile_image_url: "",
      profile_id: state.activeProfileId || DEFAULT_PROFILE_ID,
      live_notify: true,
      added_at: new Date().toISOString()
    };
    state.trackedChannels.push(channel);
    state.channelStates.set(login, "unknown");
    existing.add(login);
    added.push(login);
  }

  refs.channelInput.value = "";
  saveTrackedChannels();
  render();

  if (added.length) {
    toast(`已加入 ${added.length} 個台主。`);
    refreshChannelInfo({ silent: true });
  } else {
    toast("這些台主已經在追蹤清單中。");
  }
}

function handleChannelAction(event) {
  const target = event.target.closest("[data-action]");
  if (!target) {
    return;
  }

  const holder = target.closest("[data-login]");
  const login = holder?.dataset.login;
  if (!login) {
    return;
  }

  const action = target.dataset.action;
  if (action === "remove") {
    removeChannel(login);
    render();
    toast(`已移除 ${login}。`);
    return;
  }

  if (action === "move-up" || action === "move-down") {
    const moved = moveChannel(login, action === "move-up" ? -1 : 1);
    if (moved) {
      render();
      toast("已更新觀看優先順序。");
    }
  }
}

function moveChannel(login, direction) {
  const index = state.trackedChannels.findIndex((channel) => channel.login === login);
  if (index < 0) {
    return false;
  }

  const nextIndex = index + direction;
  if (nextIndex < 0 || nextIndex >= state.trackedChannels.length) {
    return false;
  }

  const [channel] = state.trackedChannels.splice(index, 1);
  state.trackedChannels.splice(nextIndex, 0, channel);
  saveTrackedChannels();
  return true;
}

function removeChannel(login) {
  state.trackedChannels = state.trackedChannels.filter((channel) => channel.login !== login);
  state.channelStates.delete(login);

  saveTrackedChannels();
}

function handleTrackedNotificationChange(event) {
  const toggle = event.target.closest("[data-notify-toggle]");
  if (!toggle) {
    return;
  }

  const row = toggle.closest("[data-login]");
  const login = row?.dataset.login || "";
  const channel = state.trackedChannels.find((item) => item.login === login);
  if (!channel) {
    return;
  }

  channel.live_notify = Boolean(toggle.checked);
  saveTrackedChannels();
  renderTrackedList();
  toast(`@${channel.login} 開台通知已${channel.live_notify ? "開啟" : "關閉"}。`);
}

function clearAllChannels() {
  state.trackedChannels = [];
  state.channelStates.clear();
  saveTrackedChannels();
}

function startTwitchOAuth() {
  const oauthState = createOAuthState();
  localStorage.setItem(STORAGE.oauthState, oauthState);
  const redirectUri = oauthRedirectUri();
  const params = new URLSearchParams({
    client_id: TWITCH_CLIENT_ID,
    redirect_uri: redirectUri,
    response_type: "token",
    scope: "",
    state: oauthState
  });

  window.location.href = `https://id.twitch.tv/oauth2/authorize?${params.toString()}`;
}

function handleOAuthRedirect() {
  if (!location.hash) {
    return;
  }

  const params = new URLSearchParams(location.hash.slice(1));
  if (!params.has("access_token") && !params.has("error")) return;
  const error = params.get("error_description") || params.get("error");
  if (error) {
    state.lastMetadataError = error;
    cleanOAuthUrl();
    toast(`Twitch 登入失敗：${error}`);
    return;
  }

  const expectedState = localStorage.getItem(STORAGE.oauthState) || "";
  const returnedState = params.get("state") || "";
  if (!expectedState || expectedState !== returnedState) {
    state.lastMetadataError = "OAuth state 不一致，已拒絕這次登入結果。";
    cleanOAuthUrl();
    toast(state.lastMetadataError);
    return;
  }

  const token = normalizeToken(params.get("access_token") || "");
  if (!token) {
    cleanOAuthUrl();
    toast("Twitch 沒有回傳 Access Token。");
    return;
  }

  state.twitchToken = token;
  state.tokenInfo = null;
  state.lastMetadataError = "";
  localStorage.setItem(STORAGE.twitchToken, token);
  localStorage.removeItem(STORAGE.oauthState);
  cleanOAuthUrl();
  toast("已取得 Twitch Access Token。");
}

function cleanOAuthUrl() {
  const cleanPath = `${location.origin}/`;
  history.replaceState(null, "", cleanPath);
}

function oauthRedirectUri() {
  return `${location.origin}/auth-callback`;
}

function updateOAuthRedirectUrl() {
  refs.oauthRedirectUrl.textContent = oauthRedirectUri();
}

function createOAuthState() {
  const bytes = new Uint8Array(16);
  if (crypto?.getRandomValues) {
    crypto.getRandomValues(bytes);
    return Array.from(bytes, (byte) => byte.toString(16).padStart(2, "0")).join("");
  }

  return `${Date.now().toString(16)}${Math.random().toString(16).slice(2)}`;
}

function saveTokenFromInput() {
  const token = normalizeToken(refs.tokenInput.value);
  if (!token) {
    toast("請先貼上 Twitch Access Token。");
    refs.tokenInput.focus();
    return;
  }

  state.twitchToken = token;
  localStorage.setItem(STORAGE.twitchToken, token);
  startMetadataRefresh();
  render();
  refreshChannelInfo({ silent: false, force: true });
}

function clearToken() {
  state.twitchToken = "";
  state.tokenInfo = null;
  state.lastMetadataError = "";
  refs.tokenInput.value = "";
  localStorage.removeItem(STORAGE.twitchToken);
  stopMetadataRefresh();
  for (const channel of state.trackedChannels) {
    state.channelStates.set(channel.login, "unknown");
    channel.stream = null;
  }
  saveTrackedChannels();
  render();
  toast("已清除 Token。");
}

function normalizeToken(value) {
  return String(value || "")
    .trim()
    .replace(/^oauth:/i, "")
    .replace(/^bearer\s+/i, "")
    .replace(/^oauth\s+/i, "");
}

function startMetadataRefresh() {
  stopMetadataRefresh();
  if (!state.twitchToken) {
    return;
  }

  state.metadataRefreshTimer = window.setInterval(() => {
    refreshChannelInfo({ silent: true });
  }, METADATA_REFRESH_MS);
}

function stopMetadataRefresh() {
  if (!state.metadataRefreshTimer) {
    return;
  }

  window.clearInterval(state.metadataRefreshTimer);
  state.metadataRefreshTimer = 0;
}

async function refreshChannelInfo(options = {}) {
  if (!state.twitchToken || !state.trackedChannels.length || state.metadataRefreshing) {
    render();
    return;
  }

  state.metadataRefreshing = true;
  const requestedToken = state.twitchToken;
  state.lastMetadataError = "";
  renderAccount();

  try {
    const chunks = chunk(state.trackedChannels.map((channel) => channel.login), TWITCH_BATCH_SIZE);
    const results = [];
    for (const logins of chunks) {
      const payload = await fetchTwitchChannelInfo(logins);
      if (state.twitchToken !== requestedToken) return;
      results.push({ payload, logins });
    }
    for (const { payload, logins } of results) applyTwitchChannelInfo(payload, logins);
    state.metadataReady = true;
    state.liveNotificationPrimed = true;

    saveTrackedChannels();
    if (!options.silent) {
      toast("已更新台主資訊。");
    }
  } catch (error) {
    state.lastMetadataError = error?.message || "更新台主資訊失敗。";
    if (!options.silent || options.force) {
      toast(state.lastMetadataError);
    }
  } finally {
    state.metadataRefreshing = false;
    render();
  }
}

function fetchTimed(url, options) {
  return fetch(url, { ...options, signal: AbortSignal.timeout(15000) });
}

async function fetchTwitchChannelInfo(logins) {
  const query = encodeURIComponent(logins.join(","));
  try {
    const response = await fetchTimed(`/twitch/channel-info?logins=${query}`, {
      headers: {
        Authorization: `Bearer ${state.twitchToken}`
      },
      cache: "no-store"
    });

    const payload = await response.json().catch(() => null);
    if (response.ok && payload?.ok) {
      return payload;
    }

    if (!shouldFallbackToDirectTwitch(payload)) {
      throw new Error(payload?.message || "Token 無效或 Twitch API 暫時無法連線。");
    }
  } catch (error) {
    if (!shouldFallbackToDirectTwitch({ message: error?.message || "" })) {
      throw error;
    }
  }

  return fetchTwitchChannelInfoDirect(logins);
}

function shouldFallbackToDirectTwitch(payload) {
  const message = String(payload?.message || "").toLowerCase();
  return message.includes("基礎連接")
    || message.includes("unexpected")
    || message.includes("receive")
    || message.includes("tls")
    || message.includes("ssl");
}

async function fetchTwitchChannelInfoDirect(logins) {
  const tokenInfo = await validateTokenDirect();
  const usersUrl = `https://api.twitch.tv/helix/users${buildRepeatedQuery("login", logins)}`;
  const streamsUrl = `https://api.twitch.tv/helix/streams${buildRepeatedQuery("user_login", logins)}`;
  const headers = {
    Authorization: `Bearer ${state.twitchToken}`,
    "Client-Id": tokenInfo.client_id
  };

  const [usersResponse, streamsResponse] = await Promise.all([
    fetchTimed(usersUrl, { headers, cache: "no-store" }),
    fetchTimed(streamsUrl, { headers, cache: "no-store" })
  ]);

  const users = await usersResponse.json().catch(() => null);
  const streams = await streamsResponse.json().catch(() => null);
  if (!usersResponse.ok || !streamsResponse.ok) {
    throw new Error(users?.message || streams?.message || "Twitch API 回應失敗。");
  }

  return {
    ok: true,
    client_id: tokenInfo.client_id,
    token_login: tokenInfo.login || "",
    expires_in: Number(tokenInfo.expires_in || 0),
    fetched_at: new Date().toISOString(),
    users,
    streams
  };
}

async function validateTokenDirect() {
  const response = await fetchTimed("https://id.twitch.tv/oauth2/validate", {
    headers: {
      Authorization: `Bearer ${state.twitchToken}`
    },
    cache: "no-store"
  });

  const payload = await response.json().catch(() => null);
  if (!response.ok || !payload?.client_id) {
    throw new Error(payload?.message || "Token 無效，請重新產生 Twitch Access Token。");
  }

  return payload;
}

function buildRepeatedQuery(name, values) {
  return `?${values.map((value) => `${encodeURIComponent(name)}=${encodeURIComponent(value)}`).join("&")}`;
}

function applyTwitchChannelInfo(payload, requestedLogins = state.trackedChannels.map((channel) => channel.login)) {
  state.tokenInfo = {
    login: payload.token_login || "",
    expires_in: Number(payload.expires_in || 0),
    fetched_at: payload.fetched_at || new Date().toISOString()
  };

  const users = new Map();
  for (const user of payload.users?.data || []) {
    users.set(String(user.login || "").toLowerCase(), user);
  }

  const streams = new Map();
  for (const stream of payload.streams?.data || []) {
    streams.set(String(stream.user_login || "").toLowerCase(), stream);
  }

  const liveNotifications = [];
  const requested = new Set(requestedLogins);
  for (const channel of state.trackedChannels) {
    const login = channel.login.toLowerCase();
    if (!requested.has(login)) continue;
    const previousStatus = state.channelStates.get(login) || "unknown";
    const user = users.get(login);
    const stream = streams.get(login);

    if (user) {
      channel.id = String(user.id || channel.id || login);
      channel.login = String(user.login || channel.login).toLowerCase();
      channel.display_name = String(user.display_name || channel.display_name || channel.login);
      channel.profile_image_url = String(user.profile_image_url || channel.profile_image_url || "");
      channel.description = String(user.description || "");
    }

    if (stream) {
      state.channelStates.set(login, "online");
      channel.stream = {
        id: String(stream.id || ""),
        title: String(stream.title || ""),
        game_name: String(stream.game_name || ""),
        viewer_count: Number(stream.viewer_count || 0),
        started_at: String(stream.started_at || ""),
        language: String(stream.language || "")
      };
      if (state.liveNotificationPrimed && previousStatus !== "online" && shouldNotifyChannel(channel)) {
        liveNotifications.push(channel);
      }
    } else if (user) {
      state.channelStates.set(login, "offline");
      channel.stream = null;
    } else {
      state.channelStates.set(login, "missing");
      channel.stream = null;
    }
  }

  if (state.liveNotificationPrimed) {
    for (const channel of liveNotifications) {
      postLiveNotification(channel);
    }
  }
}

function chunk(items, size) {
  const chunks = [];
  for (let index = 0; index < items.length; index += size) {
    chunks.push(items.slice(index, index + size));
  }
  return chunks;
}

window.setSettingsIdle = setSettingsIdle;
function setSettingsIdle(idle) {
  const changed = state.settingsIdle !== idle;
  state.settingsIdle = idle;
  if (!idle && changed) render();
  return idle && !state.metadataRefreshing && !state.idleCacheCleanupEnabled &&
    !(state.twitchToken && state.trackedChannels.length);
}

function render() {
  if (state.settingsIdle) {
    postViewerChannels(getVisibleChannels());
    return;
  }
  if (refs.autoUpdateToggle) refs.autoUpdateToggle.checked = state.autoUpdateEnabled;
  renderStatistics();
  if (refs.layoutColumnsSelect) refs.layoutColumnsSelect.value = String(state.layoutColumns);
  renderAccount();
  renderNavigationControls();
  ensureValidActiveProfile();
  renderNotificationControls();
  renderCacheControls();
  renderSummary();
  renderAudioControls();
  renderTrackedList();
  renderChannelCards();
}


function renderAccount() {
  if (state.settingsIdle) return;
  refs.addButton.disabled = false;
  refs.clearAllButton.disabled = !state.trackedChannels.length;
  refs.loginWithTwitchButton.disabled = false;
  refs.refreshInfoButton.disabled = !state.twitchToken || !state.trackedChannels.length || state.metadataRefreshing;
  refs.clearTokenButton.disabled = !state.twitchToken;

  if (!state.twitchToken) {
    refs.tokenStatus.textContent = "未設定";
    refs.tokenStatus.className = "badge badge-muted";
    refs.tokenHelper.textContent = "尚未登入";
  } else if (state.metadataRefreshing) {
    refs.tokenStatus.textContent = "更新中";
    refs.tokenStatus.className = "badge badge-offline";
    refs.tokenHelper.textContent = "正在用 Token 更新台主資訊。播放頁面不會被重新整理。";
  } else if (state.lastMetadataError) {
    refs.tokenStatus.textContent = "錯誤";
    refs.tokenStatus.className = "badge badge-error";
    refs.tokenHelper.textContent = state.lastMetadataError;
  } else if (state.tokenInfo) {
    refs.tokenStatus.textContent = "已連線";
    refs.tokenStatus.className = "badge badge-online";
    refs.tokenHelper.textContent = `Token 已驗證${state.tokenInfo.login ? `：${state.tokenInfo.login}` : ""}。台主資訊每 60 秒更新一次，不會影響原站播放。`;
  } else {
    refs.tokenStatus.textContent = "已儲存";
    refs.tokenStatus.className = "badge badge-muted";
    refs.tokenHelper.textContent = "Token 已存在，加入台主或按「更新台主資訊」後會查 Twitch API。";
  }
}

function renderNavigationControls() {
  if (refs.navigationLockToggle) {
    refs.navigationLockToggle.checked = state.navigationLock;
  }
}

function renderNotificationControls() {
  if (refs.liveNotificationToggle) {
    refs.liveNotificationToggle.checked = state.liveNotificationsEnabled;
  }

  const hasChannels = state.trackedChannels.length > 0;
  if (refs.enableAllNotificationsButton) {
    refs.enableAllNotificationsButton.disabled = !hasChannels;
  }
  if (refs.disableAllNotificationsButton) {
    refs.disableAllNotificationsButton.disabled = !hasChannels;
  }
}

function renderCacheControls() {
  if (refs.idleCacheCleanupToggle) {
    refs.idleCacheCleanupToggle.checked = state.idleCacheCleanupEnabled;
  }
  if (refs.idleCacheDaysInput) {
    refs.idleCacheDaysInput.value = String(state.idleCacheCleanupDays);
    refs.idleCacheDaysInput.disabled = !state.idleCacheCleanupEnabled;
  }
  if (refs.cacheLocationInput && document.activeElement !== refs.cacheLocationInput) {
    refs.cacheLocationInput.value = state.cacheLocation || "";
  }
  if (refs.cacheLocationStatus) {
    const current = state.effectiveCacheLocation || "讀取中";
    refs.cacheLocationStatus.textContent = state.cacheLocation
      ? `目標位置：${state.cacheLocation}。下次啟動會先轉移 WebView2 資料；目前使用：${current}`
      : `使用預設位置：${current}`;
  }
}

function renderSummary() {
  const total = state.trackedChannels.length;
  const online = countChannelsByState("online");
  const offline = countChannelsByState("offline");
  const hidden = countAutoHiddenChannels();

  refs.trackBadge.textContent = `${total} 台`;
  refs.trackBadge.className = `badge ${total ? "badge-online" : "badge-muted"}`;
  refs.onlineCount.textContent = String(online);
  refs.offlineCount.textContent = state.twitchToken ? String(hidden || offline) : "原站";
}

function renderAudioControls() {
  if (refs.volumeSlider) {
    refs.volumeSlider.value = String(Math.round(state.viewerVolume * 100));
  }

  if (refs.volumeValue) {
    refs.volumeValue.textContent = state.viewerMuted ? "靜音" : `${Math.round(state.viewerVolume * 100)}%`;
    refs.volumeValue.className = `badge ${state.viewerMuted ? "badge-offline" : "badge-muted"}`;
  }

  if (refs.muteButton) {
    refs.muteButton.textContent = state.viewerMuted ? "解除靜音" : "一鍵靜音";
    refs.muteButton.setAttribute("aria-pressed", String(state.viewerMuted));
    refs.muteButton.className = `button ${state.viewerMuted ? "button-primary" : "button-secondary"}`;
  }
}

function countChannelsByState(status) {
  return state.trackedChannels.filter((channel) => state.channelStates.get(channel.login) === status).length;
}

function countAutoHiddenChannels() {
  return state.trackedChannels.filter((channel) => isAutoHiddenChannel(channel)).length;
}

function renderTrackedList() {
  const signature = JSON.stringify([
    state.trackedChannels.map((channel) => [channel.login, channel.display_name,
      channel.profile_image_url, getChannelProfileId(channel), channel.live_notify !== false,
      state.channelStates.get(channel.login)]), state.accountProfiles,
  ]);
  if (state.trackedListSignature === signature) return;
  state.trackedListSignature = signature;
  refs.trackedList.replaceChildren();

  for (const [index, channel] of state.trackedChannels.entries()) {
    const row = document.createElement("div");
    row.className = "tracked-row";
    row.dataset.login = channel.login;

    const image = document.createElement("img");
    image.src = channel.profile_image_url || makeAvatarDataUrl(channel.login);
    image.alt = channel.display_name || channel.login;

    const text = document.createElement("div");
    text.className = "tracked-info";
    const name = document.createElement("strong");
    name.textContent = channel.display_name || channel.login;
    const login = document.createElement("span");
    login.textContent = `@${channel.login}`;
    text.append(name, login);

    const orderButtons = document.createElement("div");
    orderButtons.className = "order-buttons";

    const moveUp = document.createElement("button");
    moveUp.type = "button";
    moveUp.className = "icon-button";
    moveUp.dataset.action = "move-up";
    moveUp.title = "提高優先順序";
    moveUp.setAttribute("aria-label", `提高 ${channel.login} 優先順序`);
    moveUp.disabled = index === 0;
    moveUp.textContent = "上";

    const moveDown = document.createElement("button");
    moveDown.type = "button";
    moveDown.className = "icon-button";
    moveDown.dataset.action = "move-down";
    moveDown.title = "降低優先順序";
    moveDown.setAttribute("aria-label", `降低 ${channel.login} 優先順序`);
    moveDown.disabled = index === state.trackedChannels.length - 1;
    moveDown.textContent = "下";

    orderButtons.append(moveUp, moveDown);

    const notifyLabel = document.createElement("label");
    notifyLabel.className = "notify-toggle";
    notifyLabel.title = "開台通知";
    const notifyToggle = document.createElement("input");
    notifyToggle.type = "checkbox";
    notifyToggle.dataset.notifyToggle = "true";
    notifyToggle.checked = channel.live_notify !== false;
    notifyToggle.setAttribute("aria-label", `${channel.login} 開台通知`);
    const notifyText = document.createElement("span");
    notifyText.textContent = "通知";
    notifyLabel.append(notifyToggle, notifyText);

    const status = document.createElement("span");
    const statusInfo = getStatusInfo(channel.login);
    status.className = `badge ${statusInfo.badgeClass}`;
    status.textContent = statusInfo.shortLabel;

    const remove = document.createElement("button");
    remove.type = "button";
    remove.className = "icon-button icon-button-danger";
    remove.dataset.action = "remove";
    remove.title = "移除";
    remove.setAttribute("aria-label", `移除 ${channel.login}`);
    remove.textContent = "X";

    const actions = document.createElement("div");
    actions.className = "tracked-actions";
    actions.append(orderButtons, notifyLabel, status, remove);

    row.append(image, text, actions);
    refs.trackedList.append(row);
  }
}

function renderChannelCards() {
  const visibleChannels = getVisibleChannels();
  if (refs.lowPerformanceModeToggle) refs.lowPerformanceModeToggle.checked = state.lowPerformanceMode;
  if (refs.maxActiveViewersInput) {
    refs.maxActiveViewersInput.disabled = !state.lowPerformanceMode;
    refs.maxActiveViewersInput.value = state.maxActiveViewers;
  }
  if (refs.viewerLimitStatus) {
    const eligible = state.trackedChannels.filter((channel) => !isAutoHiddenChannel(channel)).length;
    refs.viewerLimitStatus.textContent = `載入 ${visibleChannels.length} 台 / 待命 ${eligible - visibleChannels.length} 台`;
    if (!state.twitchToken) refs.viewerLimitStatus.textContent = "請先登入取得 Token，確認開台狀態後開始載入。";
    else if (!state.metadataReady) refs.viewerLimitStatus.textContent = state.lastMetadataError
      ? "開台狀態查詢失敗，等待重試。" : "等待確認開台狀態。";
  }
  postViewerChannels(visibleChannels);
}

function normalizeViewerLimit(value) {
  const number = Number(value);
  return Number.isFinite(number) && number > 0 ? Math.max(1, Math.min(32, Math.floor(number))) : 4;
}

function savePerformanceSettings() {
  localStorage.setItem(STORAGE.lowPerformanceMode, String(state.lowPerformanceMode));
  localStorage.setItem(STORAGE.maxActiveViewers, String(state.maxActiveViewers));
}

function getVisibleChannels(channels = state.trackedChannels) {
  if (!state.twitchToken || !state.metadataReady) return [];
  const visible = channels.filter((channel) => state.channelStates.get(channel.login) === "online");
  return state.lowPerformanceMode ? visible.slice(0, state.maxActiveViewers) : visible;
}

function syncHealthRows(channels) {
  const list = document.querySelector("#healthList");
  if (!list) return;
  const next = new Set(channels.map(channel => channel.login));
  for (const login of healthRows.keys()) if (!next.has(login)) healthRows.delete(login);
  const rows = channels.map(channel => {
    const login = channel.login;
    const profileId = getChannelProfileId(channel);
    const old = healthRows.get(login);
    if (old?.profileId === profileId) return old.row;
    const row = document.createElement("div");
    row.className = "health-row";
    const name = document.createElement("strong");
    name.textContent = login;
    const status = document.createElement("span");
    status.className = "badge badge-muted";
    status.textContent = "連線中";
    const detail = document.createElement("small");
    const signIn = document.createElement("button");
    signIn.className = "button button-secondary";
    signIn.textContent = "登入網站";
    signIn.onclick = () => postAccountProfileAction("login", profileId);
    const reload = document.createElement("button");
    reload.className = "button button-secondary";
    reload.textContent = "重載";
    reload.onclick = () => {
      window.chrome.webview.postMessage({type: "reload-viewer", login, profileId});
      status.textContent = "重載中";
      status.className = "badge badge-muted";
    };
    row.append(name, status, detail, signIn, reload);
    healthRows.set(login, {row, profileId, status, detail, signIn, updated: Date.now()});
    return row;
  });
  if (list.children.length !== rows.length || rows.some((row, i) => list.children[i] !== row)) {
    list.replaceChildren(...rows);
  }
  document.querySelector("#healthCount").textContent = rows.length + " 台";
}

function updateHealth(message) {
  const entry = healthRows.get(message.login);
  if (!entry || entry.profileId !== message.profileId) return;
  const labels = {playing:"播放中", waiting:"等待播放", paused:"暫停", error:"播放錯誤", blocked:"請查看直播頁", offline:"網路中斷",
    manual:"手動暫停", ended:"直播結束", ad:"廣告中", buffering:"緩衝中"};
  entry.updated = Date.now();
  entry.signIn.hidden = message.auth === "in";
  const actions = {reload:"重載中", retry:"重試中", rebuild:"重建中", queued:"等待修復"};
  const status = actions[message.action] || labels[message.state] || "等待回報";
  const auth = message.auth === "in" ? "網站已登入" : message.auth === "out" ? "網站未登入" : "登入待確認";
  const points = message.auth === "in" && message.points ? "忠誠點 " + message.points : "餘額未知";
  const detail = [auth, points, "重載 " + (message.reloads - (message.rebuilds || 0)) + " 次"];
  if (message.rebuilds) detail.push("重建 " + message.rebuilds + " 次");
  if (entry.status.textContent !== status) entry.status.textContent = status;
  entry.status.className = message.state === "playing" && message.auth === "in" ? "badge badge-online" : "badge health-warning";
  const summary = detail.join(" · ");
  if (entry.detail.textContent !== summary) entry.detail.textContent = summary;
}

function postViewerChannels(channels = getVisibleChannels()) {
  if (!window.chrome?.webview?.postMessage) {
    return false;
  }

  window.chrome.webview.postMessage({
    type: "viewer-channels",
    channels: channels
      .map((channel) => ({
        login: channel.login,
        profileId: getChannelProfileId(channel),
        profileName: getAccountProfile(getChannelProfileId(channel)).name,
      }))
      .filter((channel) => channel.login),
  });
  if (!state.settingsIdle) syncHealthRows(channels);
  return true;
}

function normalizeLayoutColumns(value) {
  const columns = Number(value);
  return Number.isInteger(columns) && columns >= 0 && columns <= 5 ? columns : 0;
}

function postLayoutSettings() {
  window.chrome?.webview?.postMessage({ type: "viewer-layout", columns: String(state.layoutColumns) });
}

function postAudioSettings() {
  if (!window.chrome?.webview?.postMessage) {
    return false;
  }

  window.chrome.webview.postMessage({
    type: "audio-settings",
    volume: state.viewerVolume,
    muted: state.viewerMuted,
  });
  return true;
}

function postNavigationLockSettings() {
  if (!window.chrome?.webview?.postMessage) {
    return false;
  }

  window.chrome.webview.postMessage({
    type: "navigation-lock-settings",
    enabled: state.navigationLock,
  });
  return true;
}

function postBrowserExtensionAction(action) {
  if (!window.chrome?.webview?.postMessage) {
    toast("目前不是 WebView2 程式環境，無法操作擴充功能。");
    return false;
  }

  window.chrome.webview.postMessage({
    type: "browser-extension",
    action,
  });
  return true;
}

function postAccountProfileAction(action, profileId) {
  if (!window.chrome?.webview?.postMessage) {
    toast("目前不是 WebView2 程式環境，無法開啟帳號登入視窗。");
    return false;
  }

  window.chrome.webview.postMessage({
    type: "account-profile",
    action,
    profileId: normalizeProfileId(profileId),
    profileName: getAccountProfile(profileId).name,
  });
  return true;
}

function postLiveNotification(channel) {
  const title = `${channel.display_name || channel.login} 開台了`;
  const body = channel.stream?.title || `@${channel.login} 目前正在直播。`;
  if (window.chrome?.webview?.postMessage) {
    window.chrome.webview.postMessage({
      type: "live-notification",
      title,
      body,
      login: channel.login,
    });
    return true;
  }

  if ("Notification" in window && Notification.permission === "granted") {
    new Notification(title, { body });
    return true;
  }

  toast(`${title}：${body}`);
  return false;
}

function handleHostMessage(event) {
  const message = typeof event.data === "string" ? safeParseJson(event.data) : (event.data || {});
  if (message.type === "viewer-health") return updateHealth(message);
  if (message.type === "close-behavior") {
    if (refs.closeBehaviorSelect) refs.closeBehaviorSelect.value = ["ask", "tray", "exit"].includes(message.value) ? message.value : "ask";
    return;
  }
  if (message.type === "update-status") {
    if (refs.updateStatus) refs.updateStatus.textContent = message.message || "";
    if (refs.updateNotes) refs.updateNotes.textContent = message.notes || "";
    if (refs.checkUpdateButton) refs.checkUpdateButton.disabled = Boolean(message.busy);
    if (refs.installUpdateButton) {
      refs.installUpdateButton.disabled = Boolean(message.busy) || !message.available;
      refs.installUpdateButton.hidden = !message.available;
      refs.installUpdateButton.textContent = message.version ? `更新至 ${message.version}` : "安裝更新";
    }
    return;
  }
  if (message.type === "watch-statistics") {
    state.watchStatistics = Array.isArray(message.rows) ? message.rows : [];
    if (refs.statisticsError) refs.statisticsError.textContent = message.error || "";
    renderStatistics();
    return;
  }
  if (message.type === "cache-location-status") {
    state.cacheLocation = String(message.path || "");
    state.effectiveCacheLocation = String(message.effectivePath || "");
    if (refs.cacheLocationInput && document.activeElement !== refs.cacheLocationInput) {
      refs.cacheLocationInput.value = state.cacheLocation;
    }
    renderCacheControls();
    if (message.message) {
      toast(String(message.message));
    }
  }
}

function postUpdateSettings() {
  window.chrome?.webview?.postMessage({ type: "update-settings", enabled: String(state.autoUpdateEnabled) });
}

function postUpdateAction(action) {
  if (!window.chrome?.webview?.postMessage) {
    toast("請在桌面程式中檢查更新。");
    return;
  }
  window.chrome.webview.postMessage({ type: "update-action", action });
}

function normalizeChatLimit(value) {
  return Math.min(750, Math.max(100, Math.round(Number(value) / 10) * 10 || 100));
}

function syncMemory() {
  const animation = document.querySelector("#animate7tv");
  if (animation) animation.checked = state.animate7tv;
  localStorage.setItem("twitchPin.animate7tv", String(state.animate7tv));
  const toggle = document.querySelector("#multiMemory");
  const input = document.querySelector("#chatLimit");
  if (toggle) toggle.checked = state.multiMemory;
  if (input) {
    input.value = state.chatLimit;
    input.disabled = !state.multiMemory;
  }
  localStorage.setItem("twitchPin.multiMemory", String(state.multiMemory));
  localStorage.setItem("twitchPin.chatLimit", String(state.chatLimit));
  window.chrome?.webview?.postMessage({type: "viewer-memory", animate: String(state.animate7tv), limit: String(state.multiMemory ? state.chatLimit : 0)});
}

function saveStatisticsSettings() {
  localStorage.setItem(STORAGE.watchTimeEnabled, String(state.watchTimeEnabled));
  postStatisticsSettings();
  renderStatistics();
}

function postStatisticsSettings() {
  window.chrome?.webview?.postMessage({ type: "statistics-settings",
    watchTime: String(state.watchTimeEnabled) });
}

function formatWatchDuration(value) {
  const seconds = Math.max(0, Math.floor(Number(value) || 0));
  return [Math.floor(seconds / 3600), Math.floor(seconds / 60) % 60, seconds % 60]
    .map(part => String(part).padStart(2, "0")).join(":");
}

function renderStatistics() {
  if (refs.watchTimeToggle) refs.watchTimeToggle.checked = state.watchTimeEnabled;
  if (!refs.statisticsList) return;
  refs.statisticsList.replaceChildren();
  for (const row of state.watchStatistics) {
    const item = document.createElement("div");
    item.className = "statistics-row";
    const name = document.createElement("strong");
    name.textContent = `@${row.channel} / ${getAccountProfile(row.profileId).name} / ${row.account || "未識別帳號"}`;
    const values = document.createElement("span");
    const fields = [];
    if (state.watchTimeEnabled) fields.push(`本次 ${formatWatchDuration(row.sessionSeconds)} · 累計 ${formatWatchDuration(row.totalSeconds)}`);
    values.textContent = fields.join(" / ") || "統計已關閉，紀錄保留";
    item.append(name, values);
    refs.statisticsList.append(item);
  }
}

function safeParseJson(value) {
  try {
    return JSON.parse(value);
  } catch {
    return {};
  }
}

function postCacheAction(action) {
  if (!window.chrome?.webview?.postMessage) {
    toast("目前不是 WebView2 程式環境，無法清除快取。");
    return false;
  }

  window.chrome.webview.postMessage({
    type: "cache-action",
    action,
  });
  toast("正在清除快取...");
  return true;
}

function postCacheLocationAction(action, path) {
  if (!window.chrome?.webview?.postMessage) {
    toast("目前不是 WebView2 程式環境，無法更改快取位置。");
    return false;
  }

  window.chrome.webview.postMessage({
    type: "cache-location-action",
    action,
    path: String(path || ""),
  });
  return true;
}

function setViewerVolume(volume) {
  state.viewerVolume = normalizeVolume(volume);
  if (state.viewerVolume > 0 && state.viewerMuted) {
    state.viewerMuted = false;
  }

  saveAudioSettings();
  renderAudioControls();
  postAudioSettings();
}

function setViewerMuted(muted) {
  state.viewerMuted = Boolean(muted);
  saveAudioSettings();
  renderAudioControls();
  postAudioSettings();
}

function setNavigationLock(enabled) {
  state.navigationLock = Boolean(enabled);
  localStorage.setItem(STORAGE.navigationLock, String(state.navigationLock));
  renderNavigationControls();
  postNavigationLockSettings();
  toast(state.navigationLock ? "已啟用固定台主頁。" : "已停用固定台主頁。");
}

function setLiveNotificationsEnabled(enabled) {
  state.liveNotificationsEnabled = Boolean(enabled);
  localStorage.setItem(STORAGE.liveNotificationsEnabled, String(state.liveNotificationsEnabled));
  renderNotificationControls();
  toast(state.liveNotificationsEnabled ? "已開啟選擇性開台通知。" : "已關閉所有開台通知。");
}

function setIdleCacheCleanupEnabled(enabled) {
  state.idleCacheCleanupEnabled = Boolean(enabled);
  localStorage.setItem(STORAGE.idleCacheCleanupEnabled, String(state.idleCacheCleanupEnabled));
  state.lastUserActivityAt = Date.now();
  renderCacheControls();
  toast(state.idleCacheCleanupEnabled ? "已開啟閒置自動清理快取。" : "已關閉閒置自動清理快取。");
}

function setIdleCacheCleanupDays(value) {
  state.idleCacheCleanupDays = normalizeIdleCacheCleanupDays(value);
  localStorage.setItem(STORAGE.idleCacheCleanupDays, String(state.idleCacheCleanupDays));
  localStorage.removeItem(STORAGE.oldIdleCacheCleanupMinutes);
  state.lastUserActivityAt = Date.now();
  renderCacheControls();
  toast(`閒置清理時間已設為 ${state.idleCacheCleanupDays} 天。`);
}

function markUserActivity() {
  state.lastUserActivityAt = Date.now();
}

function startIdleCacheCleanupTimer() {
  window.clearInterval(state.idleCacheCleanupTimer);
  state.idleCacheCleanupTimer = window.setInterval(runIdleCacheCleanupCheck, 60000);
}

function runIdleCacheCleanupCheck() {
  if (!state.idleCacheCleanupEnabled) {
    return;
  }

  const delayMs = state.idleCacheCleanupDays * 24 * 60 * 60 * 1000;
  const now = Date.now();
  if (now - state.lastUserActivityAt < delayMs) {
    return;
  }
  if (state.lastIdleCacheCleanupAt && now - state.lastIdleCacheCleanupAt < delayMs) {
    return;
  }

  state.lastIdleCacheCleanupAt = now;
  postCacheAction("clear-idle");
}

function setAllChannelNotifications(enabled) {
  if (!state.trackedChannels.length) {
    return;
  }

  for (const channel of state.trackedChannels) {
    channel.live_notify = Boolean(enabled);
  }
  saveTrackedChannels();
  renderTrackedList();
  toast(enabled ? "已開啟所有台主的開台通知。" : "已關閉所有台主的開台通知。");
}

function shouldNotifyChannel(channel) {
  return state.liveNotificationsEnabled && channel?.live_notify !== false;
}

function buildTrackedExport() {
  return {
    app: "Twitch 追台工具", type: "tracked-channels", schemaVersion: 1,
    trackedChannels: state.trackedChannels.map(channel => ({
      login: channel.login, display_name: channel.display_name,
      profile_id: getChannelProfileId(channel), live_notify: channel.live_notify !== false,
    })),
  };
}

function applyTrackedImport(payload) {
  const entries = Array.isArray(payload) ? payload : payload?.trackedChannels;
  if (!Array.isArray(entries)) throw new Error("找不到有效的追蹤清單。");
  if (entries.length > 10000) throw new Error("單次最多匯入 10,000 個台主。");
  const known = new Set(state.trackedChannels.map(channel => channel.login));
  const added = [];
  let skipped = 0;
  let fallback = 0;
  let valid = 0;
  for (const entry of entries) {
    const source = typeof entry === "string" ? { login: entry } : entry;
    if (!source || typeof source.login !== "string" || !/^@?[a-z0-9_]{1,25}$/i.test(source.login.trim())) { skipped++; continue; }
    valid++;
    // Only import list fields; never trust saved stream states or unrelated settings.
    const channel = normalizeStoredChannel({ login: source.login,
      display_name: source.display_name, profile_id: source.profile_id || source.profileId || state.activeProfileId,
      live_notify: source.live_notify });
    if (!channel || known.has(channel.login)) { skipped++; continue; }
    if (!state.accountProfiles.some(profile => profile.id === channel.profile_id)) {
      channel.profile_id = state.activeProfileId || DEFAULT_PROFILE_ID;
      fallback++;
    }
    known.add(channel.login);
    added.push(channel);
  }
  if (entries.length && !valid)
    throw new Error("清單中沒有有效的台主帳號。");
  if (added.length) {
    const next = [...state.trackedChannels, ...added];
    localStorage.setItem(STORAGE.trackedChannels, JSON.stringify(next));
    state.trackedChannels = next;
    ensureInitialChannelStates();
    render();
    refreshChannelInfo({ silent: true });
  }
  return { added: added.length, skipped, fallback };
}

function importTrackedFile(file) {
  if (file.size > 2 * 1024 * 1024) { toast("匯入失敗：清單檔案不能超過 2 MB。"); return; }
  const reader = new FileReader();
  reader.addEventListener("load", () => {
    try {
      const result = applyTrackedImport(JSON.parse(String(reader.result || "").replace(/^\uFEFF/, "")));
      toast(`已加入 ${result.added} 台，略過重複或無效項目 ${result.skipped} 筆。${result.fallback ? ` ${result.fallback} 台改用目前的登入資料。` : ""}`);
    } catch (error) { toast(`匯入失敗：${error?.message || "JSON 格式錯誤"}`); }
  });
  reader.addEventListener("error", () => toast("匯入失敗：無法讀取清單檔案。"));
  reader.readAsText(file, "utf-8");
}

function exportSettings() {
  const payload = buildSettingsExport();
  const stamp = new Date().toISOString().slice(0, 19).replace(/[:T]/g, "-");
  downloadTextFile(`twitch-tracking-settings-${stamp}.json`, JSON.stringify(payload, null, 2));
  toast("已匯出設定。匯出檔不包含 Twitch Token 或 Client ID。");
}

function buildSettingsExport() {
  return {
    app: "Twitch 追台工具",
    version: "v1.2.9",
    exported_at: new Date().toISOString(),
    trackedChannels: state.trackedChannels.map((channel) => ({
      id: channel.id,
      login: channel.login,
      display_name: channel.display_name,
      profile_image_url: channel.profile_image_url,
      description: channel.description || "",
      profile_id: getChannelProfileId(channel),
      live_notify: channel.live_notify !== false,
      added_at: channel.added_at || "",
    })),
    accountProfiles: state.accountProfiles.map((profile) => ({
      id: profile.id,
      name: profile.name,
      created_at: profile.created_at || "",
    })),
    activeProfileId: state.activeProfileId,
    animate7tv: state.animate7tv,
    multiMemory: state.multiMemory, chatLimit: state.chatLimit,
    watchTimeEnabled: state.watchTimeEnabled,
    liveNotificationsEnabled: state.liveNotificationsEnabled,
    idleCacheCleanupEnabled: state.idleCacheCleanupEnabled,
    idleCacheCleanupDays: state.idleCacheCleanupDays,
    viewerVolume: state.viewerVolume,
    viewerMuted: state.viewerMuted,
    navigationLock: state.navigationLock,
    layoutColumns: state.layoutColumns,
    lowPerformanceMode: state.lowPerformanceMode,
    maxActiveViewers: state.maxActiveViewers,
  };
}

function importSettingsFile(file) {
  const reader = new FileReader();
  reader.addEventListener("load", () => {
    try {
      const payload = JSON.parse(String(reader.result || "{}"));
      applyImportedSettings(payload);
    } catch (error) {
      toast(`匯入失敗：${error?.message || "JSON 格式錯誤"}`);
    }
  });
  reader.addEventListener("error", () => {
    toast("匯入失敗：無法讀取設定檔。");
  });
  reader.readAsText(file, "utf-8");
}

function applyImportedSettings(payload) {
  if (!payload || typeof payload !== "object" || Array.isArray(payload)) {
    throw new Error("設定檔格式不正確。");
  }

  const importedProfiles = Array.isArray(payload.accountProfiles)
    ? payload.accountProfiles.map(normalizeStoredProfile).filter(Boolean)
    : state.accountProfiles;
  state.accountProfiles = ensureDefaultProfile(importedProfiles).filter(uniqueProfileFilter());
  state.activeProfileId = normalizeProfileId(payload.activeProfileId || state.activeProfileId);
  ensureValidActiveProfile();

  const importedChannels = Array.isArray(payload.trackedChannels)
    ? payload.trackedChannels.map(normalizeStoredChannel).filter(Boolean).filter(uniqueChannelFilter())
    : state.trackedChannels;
  state.trackedChannels = importedChannels.map((channel) => ({ ...channel, stream: null }));

  state.liveNotificationsEnabled = payload.liveNotificationsEnabled === undefined
    ? state.liveNotificationsEnabled : payload.liveNotificationsEnabled !== false;
  state.idleCacheCleanupEnabled = payload.idleCacheCleanupEnabled === undefined ? state.idleCacheCleanupEnabled : Boolean(payload.idleCacheCleanupEnabled);
  state.idleCacheCleanupDays = normalizeIdleCacheCleanupDays(payload.idleCacheCleanupDays ?? minutesToDays(payload.idleCacheCleanupMinutes) ?? state.idleCacheCleanupDays);
  state.viewerVolume = normalizeVolume(payload.viewerVolume ?? state.viewerVolume);
  if (typeof payload.animate7tv === "boolean") state.animate7tv = payload.animate7tv;
  if (typeof payload.multiMemory === "boolean") state.multiMemory = payload.multiMemory;
  if (payload.chatLimit !== undefined) state.chatLimit = normalizeChatLimit(payload.chatLimit);
  syncMemory();
  state.watchTimeEnabled = payload.watchTimeEnabled === undefined ? state.watchTimeEnabled : payload.watchTimeEnabled !== false;
  saveStatisticsSettings();
  state.layoutColumns = normalizeLayoutColumns(payload.layoutColumns ?? state.layoutColumns);
  localStorage.setItem(STORAGE.layoutColumns, String(state.layoutColumns));
  postLayoutSettings();
  state.lowPerformanceMode = payload.lowPerformanceMode === undefined ? state.lowPerformanceMode : payload.lowPerformanceMode === true;
  state.maxActiveViewers = normalizeViewerLimit(payload.maxActiveViewers ?? state.maxActiveViewers);
  savePerformanceSettings();
  state.viewerMuted = payload.viewerMuted === undefined ? state.viewerMuted : Boolean(payload.viewerMuted);
  state.navigationLock = payload.navigationLock === undefined ? state.navigationLock : Boolean(payload.navigationLock);
  state.channelStates.clear();
  ensureInitialChannelStates();

  saveAccountProfiles();
  saveTrackedChannels();
  localStorage.setItem(STORAGE.liveNotificationsEnabled, String(state.liveNotificationsEnabled));
  localStorage.setItem(STORAGE.idleCacheCleanupEnabled, String(state.idleCacheCleanupEnabled));
  localStorage.setItem(STORAGE.idleCacheCleanupDays, String(state.idleCacheCleanupDays));
  localStorage.removeItem(STORAGE.oldIdleCacheCleanupMinutes);
  saveAudioSettings();
  localStorage.setItem(STORAGE.navigationLock, String(state.navigationLock));

  render();
  postAudioSettings();
  postNavigationLockSettings();
  refreshChannelInfo({ silent: true });
  toast("已匯入設定。Token、Client ID 與 Twitch 登入狀態維持本機原狀。");
}

function downloadTextFile(filename, text) {
  const blob = new Blob([text], { type: "application/json;charset=utf-8" });
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = filename;
  document.body.append(link);
  link.click();
  link.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 1000);
}

function saveAudioSettings() {
  localStorage.setItem(STORAGE.viewerVolume, String(state.viewerVolume));
  localStorage.setItem(STORAGE.viewerMuted, String(state.viewerMuted));
}

function isAutoHiddenChannel(channel) {
  if (!state.twitchToken) {
    return false;
  }

  const status = state.channelStates.get(channel.login);
  return status === "offline" || status === "missing";
}

function getStatusInfo(login) {
  const status = state.channelStates.get(login) || "unknown";
  const labels = {
    online: { shortLabel: "直播中", badgeClass: "badge-online" },
    offline: { shortLabel: "離線", badgeClass: "badge-offline" },
    missing: { shortLabel: "查無", badgeClass: "badge-error" },
    error: { shortLabel: "錯誤", badgeClass: "badge-error" },
    unknown: { shortLabel: "原站", badgeClass: "badge-muted" }
  };

  return labels[status] || labels.unknown;
}

function ensureInitialChannelStates() {
  for (const channel of state.trackedChannels) {
    if (!state.channelStates.has(channel.login)) {
      state.channelStates.set(channel.login, "unknown");
    }
  }
}

function parseChannelInput(input) {
  const seen = new Set();
  return String(input || "")
    .split(/[\s,，;；]+/)
    .map(normalizeChannel)
    .filter(Boolean)
    .filter((login) => {
      if (seen.has(login)) {
        return false;
      }
      seen.add(login);
      return true;
    });
}

function normalizeChannel(input) {
  let value = String(input || "").trim();
  value = value.replace(/^https?:\/\/(www\.)?twitch\.tv\//i, "");
  value = value.split(/[/?#]/)[0];
  value = value.replace(/^@/, "").toLowerCase();
  value = value.replace(/[^a-z0-9_]/g, "");

  if (value.length < 3 || value.length > 25) {
    return "";
  }

  return value;
}

function loadViewerVolume() {
  return normalizeVolume(localStorage.getItem(STORAGE.viewerVolume) ?? DEFAULT_VOLUME);
}

function loadIdleCacheCleanupDays() {
  const storedDays = localStorage.getItem(STORAGE.idleCacheCleanupDays);
  if (storedDays !== null) {
    return normalizeIdleCacheCleanupDays(storedDays);
  }

  const migratedDays = minutesToDays(localStorage.getItem(STORAGE.oldIdleCacheCleanupMinutes));
  if (migratedDays !== null) {
    localStorage.setItem(STORAGE.idleCacheCleanupDays, String(migratedDays));
    localStorage.removeItem(STORAGE.oldIdleCacheCleanupMinutes);
    return migratedDays;
  }

  return 7;
}

function normalizeIdleCacheCleanupDays(value) {
  const number = Number(value);
  if (!Number.isFinite(number)) {
    return 7;
  }

  return Math.min(365, Math.max(1, Math.round(number)));
}

function minutesToDays(value) {
  if (value === undefined || value === null || value === "") {
    return null;
  }

  const number = Number(value);
  if (!Number.isFinite(number)) {
    return null;
  }

  return normalizeIdleCacheCleanupDays(Math.ceil(number / 1440));
}

function normalizeVolume(value) {
  const number = Number(value);
  if (!Number.isFinite(number)) {
    return DEFAULT_VOLUME;
  }

  return Math.min(1, Math.max(0, number));
}

function ensureValidActiveProfile() {
  if (!state.accountProfiles.some((profile) => profile.id === state.activeProfileId)) {
    state.activeProfileId = DEFAULT_PROFILE_ID;
    saveAccountProfiles();
  }
}

function getAccountProfile(profileId) {
  const id = normalizeProfileId(profileId);
  return state.accountProfiles.find((profile) => profile.id === id)
    || state.accountProfiles[0]
    || { id: DEFAULT_PROFILE_ID, name: "預設帳號" };
}

function getChannelProfileId(channel) {
  const id = normalizeProfileId(channel?.profile_id || channel?.profileId || DEFAULT_PROFILE_ID);
  return state.accountProfiles.some((profile) => profile.id === id) ? id : DEFAULT_PROFILE_ID;
}

function loadAccountProfiles() {
  const stored = readJson(STORAGE.accountProfiles);
  const profiles = Array.isArray(stored)
    ? stored.map(normalizeStoredProfile).filter(Boolean)
    : [];

  return ensureDefaultProfile(profiles).filter(uniqueProfileFilter());
}

function ensureDefaultProfile(profiles) {
  const nextProfiles = Array.isArray(profiles) ? [...profiles] : [];

  if (!nextProfiles.some((profile) => profile.id === DEFAULT_PROFILE_ID)) {
    nextProfiles.unshift({
      id: DEFAULT_PROFILE_ID,
      name: "預設帳號",
      created_at: new Date().toISOString(),
    });
  }

  return nextProfiles;
}

function normalizeStoredProfile(profile) {
  const id = normalizeProfileId(profile?.id);
  const name = normalizeProfileName(profile?.name);
  if (!id || !name) {
    return null;
  }

  return {
    id,
    name,
    created_at: profile.created_at || new Date().toISOString(),
  };
}

function saveAccountProfiles() {
  localStorage.setItem(STORAGE.accountProfiles, JSON.stringify(state.accountProfiles));
  localStorage.setItem(STORAGE.activeProfileId, state.activeProfileId || DEFAULT_PROFILE_ID);
}

function normalizeProfileName(value) {
  return String(value || "").trim().replace(/\s+/g, " ").slice(0, 32);
}

function normalizeProfileId(value) {
  const id = String(value || DEFAULT_PROFILE_ID)
    .trim()
    .toLowerCase()
    .replace(/[^a-z0-9_-]/g, "-")
    .replace(/-+/g, "-")
    .replace(/^-|-$/g, "");
  return id || DEFAULT_PROFILE_ID;
}

function uniqueProfileFilter() {
  const seen = new Set();
  return (profile) => {
    if (seen.has(profile.id)) {
      return false;
    }
    seen.add(profile.id);
    return true;
  };
}

function loadTrackedChannels() {
  const stored = readJson(STORAGE.trackedChannels);
  if (Array.isArray(stored)) {
    return stored
      .map(normalizeStoredChannel)
      .filter(Boolean)
      .filter(uniqueChannelFilter());
  }

  const oldLogin = localStorage.getItem(STORAGE.oldPinnedChannel);
  const oldUser = readJson(STORAGE.oldPinnedUser);
  if (!oldLogin) {
    return [];
  }

  return [{
    id: oldUser?.id || oldLogin,
    login: oldLogin.toLowerCase(),
    display_name: oldUser?.display_name || oldLogin,
    profile_image_url: oldUser?.profile_image_url || "",
    profile_id: DEFAULT_PROFILE_ID,
    live_notify: true,
    added_at: new Date().toISOString()
  }];
}

function normalizeStoredChannel(channel) {
  const login = normalizeChannel(channel?.login);
  if (!login) {
    return null;
  }

  return {
    id: String(channel.id || login),
    login,
    display_name: String(channel.display_name || login),
    profile_image_url: String(channel.profile_image_url || ""),
    description: String(channel.description || ""),
    stream: normalizeStoredStream(channel.stream),
    profile_id: normalizeProfileId(channel.profile_id || channel.profileId || DEFAULT_PROFILE_ID),
    live_notify: channel.live_notify !== false,
    added_at: channel.added_at || new Date().toISOString()
  };
}

function normalizeStoredStream(stream) {
  if (!stream || typeof stream !== "object") {
    return null;
  }

  return {
    id: String(stream.id || ""),
    title: String(stream.title || ""),
    game_name: String(stream.game_name || ""),
    viewer_count: Number(stream.viewer_count || 0),
    started_at: String(stream.started_at || ""),
    language: String(stream.language || "")
  };
}

function uniqueChannelFilter() {
  const seen = new Set();
  return (channel) => {
    if (seen.has(channel.login)) {
      return false;
    }
    seen.add(channel.login);
    return true;
  };
}

function saveTrackedChannels() {
  localStorage.setItem(STORAGE.trackedChannels, JSON.stringify(state.trackedChannels));
}

function readJson(key) {
  try {
    const value = localStorage.getItem(key);
    return value ? JSON.parse(value) : null;
  } catch {
    return null;
  }
}

function makeAvatarDataUrl(login) {
  const initial = String(login || "T").slice(0, 1).toUpperCase();
  const hue = Math.abs(hashString(login)) % 360;
  const svg = `
    <svg xmlns="http://www.w3.org/2000/svg" width="96" height="96" viewBox="0 0 96 96">
      <rect width="96" height="96" rx="48" fill="hsl(${hue} 70% 42%)"/>
      <text x="48" y="58" text-anchor="middle" font-size="38" font-family="Segoe UI, Arial" font-weight="700" fill="white">${initial}</text>
    </svg>
  `;
  return `data:image/svg+xml;charset=UTF-8,${encodeURIComponent(svg)}`;
}

function hashString(value) {
  let hash = 0;
  for (let index = 0; index < String(value).length; index++) {
    hash = ((hash << 5) - hash) + String(value).charCodeAt(index);
    hash |= 0;
  }
  return hash;
}

function toast(message) {
  refs.toast.textContent = message;
  refs.toast.hidden = false;
  window.clearTimeout(toast.timer);
  toast.timer = window.setTimeout(() => {
    refs.toast.hidden = true;
  }, 4200);
}

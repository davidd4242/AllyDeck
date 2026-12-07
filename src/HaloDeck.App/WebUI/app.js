(() => {
  "use strict";

  // Global error tracking for GUI self-verify diagnostics
  window.__hoErrors = [];
  window.addEventListener("error", (e) => window.__hoErrors.push(e.message || String(e)));
  window.addEventListener("unhandledrejection", (e) => window.__hoErrors.push(String(e.reason || e)));

  const IS_QAM = new URLSearchParams(window.location.search).get("mode") === "qam";
  // Game Bar 小组件承载（AllyDeck.GameBarWidget 以 ?mode=qam&host=gamebar 加载本页）
  const IS_GAMEBAR = new URLSearchParams(window.location.search).get("host") === "gamebar";
  document.body.classList.toggle("mode-qam", IS_QAM);
  document.body.classList.toggle("host-gamebar", IS_GAMEBAR);
  document.documentElement.classList.toggle("host-gamebar", IS_GAMEBAR);
  document.documentElement.classList.toggle("gb-solid", IS_GAMEBAR && new URLSearchParams(window.location.search).get("solid") === "1");
  document.body.classList.toggle("mode-console", !IS_QAM);

  const CONSOLE_TABS = ["handheld", "opti", "monitor", "controls", "plugins"];
  const OPTI_SUB_TABS = ["tune", "library"];
  const SETTINGS_SUB_TABS = ["gamepad", "system", "components", "about", "community"];
  const QAM_TABS = ["handheld", "opti", "osd", "controls", "plugins"];

  const MIRROR_PRESETS = [
    { id: "direct", label: "GitHub 官方直连", desc: "默认直连 github.com，适合海外或代理网络环境", prefix: "" },
    { id: "ghproxy", label: "GH-Proxy · gh-proxy.com", desc: "国内常用 GitHub Releases 与组件加速节点", prefix: "https://gh-proxy.com/" },
    { id: "ghfast", label: "GHFast · ghfast.top", desc: "国内备用 GitHub 下载加速镜像节点", prefix: "https://ghfast.top/" },
    { id: "custom", label: "自定义镜像前缀...", desc: "使用自建或自定义 HTTPS 代理前缀", prefix: null }
  ];

  const COMPONENT_LICENSE_META = {
    OptiScalerNightly: { license: "MIT", author: "OptiScaler Team", url: "https://github.com/optiscaler/OptiScaler" },
    OptiScalerStable: { license: "MIT", author: "OptiScaler Team", url: "https://github.com/optiscaler/OptiScaler" },
    OptiPatcher: { license: "MIT", author: "OptiScaler Team", url: "https://github.com/optiscaler/OptiPatcher" },
    Fakenvapi: { license: "MIT", author: "FakeMichau", url: "https://github.com/optiscaler/fakenvapi" },
    MfgUnlocker: { license: "MIT", author: "dashdogy", url: "https://github.com/dashdogy/MFG-Unlocker" }
  };

  const DEFAULT_CONFIG = {
    proxyDllName: "auto",
    srMode: "fsr4_int8",
    dx12Upscaler: "ffx",
    dx11Upscaler: "ffx_12",
    vulkanUpscaler: "ffx_12",
    fgType: "xefg",
    fgInputMode: "auto",
    enableOptiPatcher: true,
    enableFakenvapi: true,
    enableCustomDlls: true,
    spoofDxgi: true,
    dxgiVramGb: 0,
    spoofedVendorId: "auto",
    spoofedDeviceId: "auto",
    spoofedGpuName: "",
    streamlineSpoofing: true,
    shortcutKeyHex: "0x2D",
    enableFsr4Int8Hint: true,
    fsr4Watermark: false,
    framerateLimit: 0,
    vsyncMode: "on",
    xeFgMultiplier: 2,
    xeFgDynamicMfg: false,
    xeFgDynamicTargetFps: 0
  };

  const GPD_BACK_GAMEPAD_OPTIONS = [
    { value: 0x800F, label: "手柄 L3" },
    { value: 0x8010, label: "手柄 R3" },
    { value: 0x8007, label: "手柄 A" },
    { value: 0x8008, label: "手柄 B" },
    { value: 0x8009, label: "手柄 X" },
    { value: 0x800A, label: "手柄 Y" },
    { value: 0x800B, label: "手柄 LB" },
    { value: 0x800C, label: "手柄 RB" },
    { value: 0x800D, label: "手柄 LT" },
    { value: 0x800E, label: "手柄 RT" },
    { value: 0x8000, label: "十字 ↑" },
    { value: 0x8001, label: "十字 ↓" },
    { value: 0x8002, label: "十字 ←" },
    { value: 0x8003, label: "十字 →" },
    { value: 0x8004, label: "Start" },
    { value: 0x8005, label: "Select" }
  ];

  const GPD_BACK_KEYBOARD_OPTIONS = [
    { value: 0x0000, label: "恢复原厂 / 清空背键 (NC)" },
    { value: 0x002C, label: "Space 跳跃" },
    { value: 0x00E1, label: "Shift 冲刺" },
    { value: 0x00E0, label: "Ctrl 下蹲" },
    { value: 0x0008, label: "E 互动" },
    { value: 0x0009, label: "F 互动" },
    { value: 0x0015, label: "R 换弹" },
    { value: 0x002B, label: "Tab" },
    { value: 0x0029, label: "Esc" },
    { value: 0x0068, label: "F13 (呼出侧栏)" },
    { value: 0x0069, label: "F14 (切换帧率窗)" },
    { value: 0x006A, label: "F15 (超分菜单)" },
    { value: 0x006B, label: "F16 (打开主界面)" },
    { value: 0x006C, label: "F17 (体感触发 · 零冲突)" },
    { value: 0x0049, label: "Insert (超分菜单)" }
  ];

  const GPD_FULL_KEYBOARD_GROUPS = (() => {
    const letters = [];
    for (let i = 0; i < 26; i++) {
      letters.push({ value: 0x0004 + i, label: String.fromCharCode(65 + i) });
    }
    const numbers = [];
    for (let i = 1; i <= 9; i++) {
      numbers.push({ value: 0x001E + (i - 1), label: String(i) });
    }
    numbers.push({ value: 0x0027, label: "0" });
    numbers.push({ value: 0x002D, label: "-" }, { value: 0x002E, label: "=" }, { value: 0x0035, label: "`" });

    const fnKeys = [];
    for (let i = 1; i <= 12; i++) {
      fnKeys.push({ value: 0x003A + (i - 1), label: `F${i}` });
    }
    fnKeys.push(
      { value: 0x0068, label: "F13 侧栏", special: true },
      { value: 0x0069, label: "F14 帧率窗", special: true },
      { value: 0x006A, label: "F15 超分", special: true },
      { value: 0x006B, label: "F16 主界面", special: true },
      { value: 0x006C, label: "F17 体感", special: true }
    );

    const modifiers = [
      { value: 0x00E0, label: "LCtrl" },
      { value: 0x00E1, label: "LShift" },
      { value: 0x00E2, label: "LAlt" },
      { value: 0x00E3, label: "LWin" },
      { value: 0x00E4, label: "RCtrl" },
      { value: 0x00E5, label: "RShift" },
      { value: 0x00E6, label: "RAlt" },
      { value: 0x00E7, label: "RWin" }
    ];

    const controls = [
      { value: 0x0029, label: "Esc" },
      { value: 0x002B, label: "Tab" },
      { value: 0x002C, label: "Space" },
      { value: 0x0028, label: "Enter" },
      { value: 0x002A, label: "Backspace" },
      { value: 0x0049, label: "Insert" },
      { value: 0x004C, label: "Delete" },
      { value: 0x004A, label: "Home" },
      { value: 0x004D, label: "End" },
      { value: 0x004B, label: "PgUp" },
      { value: 0x004E, label: "PgDn" },
      { value: 0x0046, label: "PrtSc" },
      { value: 0x0052, label: "↑" },
      { value: 0x0051, label: "↓" },
      { value: 0x0050, label: "←" },
      { value: 0x004F, label: "→" }
    ];

    return [
      { title: "字母键 (A–Z)", keys: letters },
      { title: "数字与符号", keys: numbers },
      { title: "功能键 (F1–F17)", keys: fnKeys },
      { title: "修饰键", keys: modifiers },
      { title: "控制与方向键", keys: controls }
    ];
  })();

  const CODE_TO_HID_MAP = (() => {
    const m = {
      ControlLeft: 0x00E0, ShiftLeft: 0x00E1, AltLeft: 0x00E2, MetaLeft: 0x00E3,
      ControlRight: 0x00E4, ShiftRight: 0x00E5, AltRight: 0x00E6, MetaRight: 0x00E7,
      Enter: 0x0028, Escape: 0x0029, Backspace: 0x002A, Tab: 0x002B, Space: 0x002C,
      Insert: 0x0049, Home: 0x004A, PageUp: 0x004B, Delete: 0x004C, End: 0x004D, PageDown: 0x004E,
      ArrowRight: 0x004F, ArrowLeft: 0x0050, ArrowDown: 0x0051, ArrowUp: 0x0052
    };
    for (let i = 0; i < 26; i++) {
      m[`Key${String.fromCharCode(65 + i)}`] = 0x0004 + i;
    }
    for (let i = 1; i <= 9; i++) {
      m[`Digit${i}`] = 0x001E + (i - 1);
    }
    m.Digit0 = 0x0027;
    for (let i = 1; i <= 12; i++) {
      m[`F${i}`] = 0x003A + (i - 1);
    }
    m.F13 = 0x0068;
    m.F14 = 0x0069;
    m.F15 = 0x006A;
    m.F16 = 0x006B;
    m.F17 = 0x006C;
    return m;
  })();

  const SHORT_HID_LABELS = (() => {
    const map = new Map([
      [0x8000, "↑"], [0x8001, "↓"], [0x8002, "←"], [0x8003, "→"],
      [0x8004, "Start"], [0x8005, "Select"], [0x8006, "Guide"],
      [0x8007, "A"], [0x8008, "B"], [0x8009, "X"], [0x800A, "Y"],
      [0x800B, "LB"], [0x800C, "RB"], [0x800D, "LT"], [0x800E, "RT"],
      [0x800F, "L3"], [0x8010, "R3"],
      [0x0028, "Enter"], [0x0029, "Esc"], [0x002A, "Backspace"], [0x002B, "Tab"], [0x002C, "Space"],
      [0x0049, "Insert"], [0x004A, "Home"], [0x004B, "PgUp"], [0x004C, "Del"], [0x004D, "End"], [0x004E, "PgDn"],
      [0x004F, "→"], [0x0050, "←"], [0x0051, "↓"], [0x0052, "↑"],
      [0x00E0, "Ctrl"], [0x00E1, "Shift"], [0x00E2, "Alt"], [0x00E3, "Win"],
      [0x00E4, "RCtrl"], [0x00E5, "RShift"], [0x00E6, "RAlt"], [0x00E7, "RWin"],
      [0x0068, "F13"], [0x0069, "F14"], [0x006A, "F15"], [0x006B, "F16"], [0x006C, "F17"]
    ]);
    for (let i = 0; i < 26; i++) map.set(0x0004 + i, String.fromCharCode(65 + i));
    for (let i = 1; i <= 9; i++) map.set(0x001E + (i - 1), String(i));
    map.set(0x0027, "0");
    for (let i = 1; i <= 12; i++) map.set(0x003A + (i - 1), `F${i}`);
    return map;
  })();

  function resolveShortHidLabel(code) {
    if (SHORT_HID_LABELS.has(code)) return SHORT_HID_LABELS.get(code);
    return `0x${Number(code || 0).toString(16).toUpperCase().padStart(4, "0")}`;
  }

  function resolveBackKeyLabel(code) {
    if (typeof code !== "number" || code < 0) return "保持现有多步宏";
    if (code === 0) return "未映射 (NC)";
    const match = GPD_BACK_GAMEPAD_OPTIONS.find((o) => o.value === code) ||
      GPD_BACK_KEYBOARD_OPTIONS.find((o) => o.value === code);
    if (match) return match.label;
    if (SHORT_HID_LABELS.has(code)) return SHORT_HID_LABELS.get(code);
    return `HID 0x${code.toString(16).toUpperCase().padStart(4, "0")}`;
  }

  function normalizeComboCodesList(codes) {
    const list = [];
    (codes || []).forEach((c) => {
      const n = Number(c);
      if (Number.isFinite(n) && n > 0 && !list.includes(n) && list.length < 4) {
        list.push(n);
      }
    });
    const mods = list.filter((c) => c >= 0x00E0 && c <= 0x00E7);
    const others = list.filter((c) => c < 0x00E0 || c > 0x00E7);
    return [...mods, ...others];
  }

  function resolveBackSlotLabel(singleCode, comboCodes) {
    if (Array.isArray(comboCodes) && comboCodes.length >= 2) {
      return comboCodes.map(resolveShortHidLabel).join(" + ");
    }
    if (Array.isArray(comboCodes) && comboCodes.length === 1) {
      return resolveBackKeyLabel(comboCodes[0]);
    }
    return resolveBackKeyLabel(singleCode);
  }

  const UI_THEMES = [
    { id: "aurora", shortLabel: "极光", label: "极光深色", desc: "冰蓝青绿沉浸暗色 · OLED 掌机护眼稳重" },
    { id: "frost", shortLabel: "凝霜", label: "凝霜浅色", desc: "陶瓷云母白昼质感 · 室内强光清晰高对比" },
    { id: "liquid-dark", shortLabel: "暗透", label: "液态暗玻璃", desc: "iOS 液态光学暗玻璃 · Win11 实时穿透毛玻璃" },
    { id: "liquid-light", shortLabel: "冰透", label: "液态冰晶", desc: "iOS 液态高透冰晶 · 镜面折光与实时穿透毛玻璃" }
  ];

  function normalizeUiTheme(raw) {
    const v = String(raw || "aurora").trim().toLowerCase();
    if (v === "frost") return "frost";
    if (v === "liquid-dark" || v === "liquid" || v === "glass" || v === "glass-dark") return "liquid-dark";
    if (v === "liquid-light" || v === "glass-light") return "liquid-light";
    return "aurora";
  }

  function isLightTheme(raw) {
    const n = normalizeUiTheme(raw);
    return n === "frost" || n === "liquid-light";
  }

  function isGlassTheme(raw) {
    const n = normalizeUiTheme(raw);
    return n === "liquid-dark" || n === "liquid-light";
  }

  const UI_LAYOUTS = [
    { id: "bento", shortLabel: "磁贴", label: "掌机大磁贴风", desc: "一屏零滚动 · 大触控胶囊滑条与情景磁贴" },
    { id: "cockpit", shortLabel: "仪表盘", label: "桌面仪表盘风", desc: "顶部实时遥测带 · 三栏高密度参数矩阵" }
  ];

  const UI_LANGUAGES = [
    { id: "auto", label: "跟随系统", desc: "按 Windows 系统语言自动选择", noI18nLabel: false },
    { id: "zh-CN", label: "简体中文", desc: "固定显示简体中文界面", noI18nLabel: true },
    { id: "en-US", label: "English", desc: "Display interface in English", noI18nLabel: true }
  ];

  function tr(text) {
    return window.HD_I18N ? window.HD_I18N.tr(text) : String(text ?? "");
  }

  function localizeSubtree(el, options) {
    if (el && window.HD_I18N) {
      window.HD_I18N.localizeElement(el, options);
    }
  }

  function syncLanguageDom(pref, sysLang) {
    if (!window.HD_I18N) return "zh-CN";
    return window.HD_I18N.setLanguage(
      pref !== undefined ? pref : (state.snapshot?.settings?.uiLanguage || "auto"),
      sysLang !== undefined ? sysLang : state.snapshot?.systemLanguage
    );
  }

  function resolveTdpSceneLabel(w) {
    if (w <= 12) return "长续航";
    if (w <= 20) return "省电模式";
    if (w <= 30) return "均衡模式";
    if (w <= 50) return "性能模式";
    if (w <= 75) return "满血模式";
    return "极速释放";
  }

  function getHwProfile() {
    return state.snapshot?.hardwareProfile || {};
  }

  function getDisplayModel() {
    return getHwProfile().displayModel || "GPD WIN 5";
  }

  function getShortGpuName() {
    return getHwProfile().shortGpuName || "8060S";
  }

  function supportsGpdBackKeysUi(gpd) {
    const hp = getHwProfile();
    return !!(gpd && gpd.connected) || hp.supportsGpdBackKeys !== false;
  }

  function isBiosAutoFanMode(hw) {
    const hp = getHwProfile();
    return !!hw?.serviceRunning && !hw?.ecReady && hp.supportsEcFan === false;
  }

  function stopLearnQamCountdown() {
    if (state.learnQamTimer) {
      clearInterval(state.learnQamTimer);
      state.learnQamTimer = null;
    }
    state.learningQamKey = false;
    state.learnQamSecLeft = 0;
  }

  const state = {
    tab: "handheld",
    optiSubTab: "tune",
    settingsSubTab: "gamepad",
    qamTab: IS_GAMEBAR ? "home" : "handheld",
    accAvailable: null,
    qamOptiSubView: "tune",
    libraryLayout: "posters",
    snapshot: null,
    activeGameId: null,
    selectedPresetId: "strix-halo-quality",
    _userModifiedConfig: false,
    config: { ...DEFAULT_CONFIG },
    advancedOpen: false,
    powerAdvancedOpen: false,
    fanNodesOpen: false,
    cpuAdvancedOpen: false,
    controlsAdvancedOpen: false,
    learningQamKey: false,
    learnQamSecLeft: 0,
    learnQamTimer: null,
    mirrorDropdownOpen: false,
    mirrorCustomOpen: false,
    mirrorCustomDraft: "",
    searchQuery: "",
    libraryFilter: "all",
    activePluginId: null,
    pluginReloadNonce: 0,
    pluginsSubTab: "installed",
    qamPluginSubTab: "enabled",
    pluginStoreData: null,
    pluginStoreLoading: false,
    pluginStoreSearch: "",
    pluginStoreCategory: "all",
    pluginCustomSourceDraft: "",
    pluginDirectUrlDraft: "",
    pluginMirrorDraft: null,
    pluginDownloadProgress: null,
    appUpdateChecking: false,
    appUpdateProgress: null,
    appUpdateIncludePrerelease: false,
    focusIndex: 0,
    lastInputModality: "pointer",
    isDraggingRange: false,
    activeSliderDrag: null,
    dragCooldownUntil: 0,
    pendingSnapshot: null,
    scrollPositions: {},
    lastScrollRouteKey: "",
    recordingTarget: null,
    recordingId: null,
    progressBySlot: {},
    busy: false,
    killArmed: false,
    killArmTimer: null,
    gpdLoaded: false,
    gpdFetching: false,
    gpdSaving: false,
    menuKeyDiagRunning: false,
    menuKeyDiagSecLeft: 0,
    menuKeyDiagReport: null,
    gyroLive: null,
    gyroCalibrating: false,
    gyroRecordingTrigger: false,
    gyroPollTimer: null,
    gyroSaveTimer: null,
    lastSyncedGpdSig: "",
    gpdDraft: {
      l4Key: -1,
      r4Key: -1,
      l4Combo: [],
      r4Combo: [],
      rumble: 1,
      leftDeadzone: 0,
      rightDeadzone: 0
    },
    backModal: {
      open: false,
      slot: "l4",
      tab: "single",
      recordingActive: false,
      recordedCodes: [],
      comboCodes: []
    }
  };

  // ---------------- WebView2 JSON-RPC ----------------
  // Browser preview iframe bridge (only active when WebView2 host is absent)
  if ((!window.chrome || !window.chrome.webview) && window.parent && window.parent !== window) {
    const mockListeners = [];
    window.addEventListener("message", (ev) => {
      if (ev.data && ev.data.__halodeckMockReply) {
        mockListeners.forEach((fn) => fn({ data: ev.data.payload }));
      }
    });
    window.chrome = window.chrome || {};
    window.chrome.webview = {
      postMessage(msg) {
        window.parent.postMessage({ __halodeckMockRpc: true, payload: msg }, "*");
      },
      addEventListener(type, fn) {
        if (type === "message") mockListeners.push(fn);
      }
    };
  }

  // MSIX 打包运行时安装目录只读：不显示“一键更新”，只保留“更新日志 / 前往 Release 页面”。
  function canSelfUpdateApp() {
    const snap = state.snapshot;
    if (!snap) return true;
    if (snap.selfUpdateSupported === false) return false;
    if (snap.latestUpdate && snap.latestUpdate.selfUpdateSupported === false) return false;
    return true;
  }

  let reqSeq = 0;
  const RPC_ERRORS = { GameBarMessageTooLarge: "回复超出 Game Bar 消息上限，请刷新后重试" };
  const pendingRpc = new Map();

  function rpc(method, payload = {}, timeoutMs = 0) {
    return new Promise((resolve, reject) => {
      if (!window.chrome || !window.chrome.webview) {
        reject(new Error("WebView2 通道尚未就绪"));
        return;
      }
      const id = `r_${++reqSeq}`;
      const timer = timeoutMs > 0
        ? setTimeout(() => {
            if (!pendingRpc.has(id)) return;
            pendingRpc.delete(id);
            reject(new Error(`请求超时 (${method})`));
          }, timeoutMs)
        : null;
      pendingRpc.set(id, { resolve, reject, timer });
      window.chrome.webview.postMessage({ id, method, payload });
    });
  }

  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.addEventListener("message", (event) => {
      const msg = event.data;
      if (!msg) return;
      if (msg.type === "response" && msg.id && pendingRpc.has(msg.id)) {
        const { resolve, reject, timer } = pendingRpc.get(msg.id);
        if (timer) clearTimeout(timer);
        pendingRpc.delete(msg.id);
        if (msg.ok) resolve(msg.result);
        else reject(new Error(RPC_ERRORS[msg.error] || msg.error || "操作失败"));
      } else if (msg.type === "event") {
        handleHostEvent(msg.eventName, msg.data);
      }
    });
  }

  function handleHostEvent(name, data) {
    if (name === "stateChanged") {
      applySnapshot(data);
      if (IS_GAMEBAR && state.qamTab === "home") msRefreshForeground();
    } else if (name === "losslessStatusChanged" && data) {
      applyLosslessStatus(data);
    } else if (name === "msDisplaysChanged") {
      if (IS_GAMEBAR) { if (data) msApplyDisplays(data); msReload(true); }
    } else if (name === "msForegroundChanged") {
      if (IS_GAMEBAR) msOnForegroundChanged(data);
    } else if (name === "msRuleApplied") {
      handleMsRuleApplied(data);
    } else if (name === "navigateConsoleTab" && data && !IS_QAM) {
      if (data.tab && CONSOLE_TABS.includes(data.tab)) {
        state.tab = data.tab;
        state.activePluginId = null;
        if (data.tab === "plugins" && data.subtab) {
          state.pluginsSubTab = data.subtab;
        } else if (data.tab === "controls" && data.subtab && SETTINGS_SUB_TABS.includes(data.subtab)) {
          state.settingsSubTab = data.subtab;
        }
        state.focusIndex = 0;
        render();
        if (state.tab === "plugins" && state.pluginsSubTab === "store" && !state.pluginStoreData) {
          ensurePluginStoreLoaded(false);
        }
      }
    } else if (name === "navigateQamTab" && data && IS_QAM) {
      if (data.tab && QAM_TABS.includes(data.tab)) {
        state.qamTab = data.tab;
        state.activePluginId = null;
        state.qamOptiSubView = "tune";
        state.focusIndex = 0;
        render();
      }
    } else if (name === "powerSettingsPatched" && data) {
      if (state.snapshot?.settings) {
        if (typeof data.currentTdpWatts === "number") state.snapshot.settings.currentTdpWatts = data.currentTdpWatts;
        if (typeof data.unlockThreeStagePower === "boolean") state.snapshot.settings.unlockThreeStagePower = data.unlockThreeStagePower;
        if (typeof data.slowPptWatts === "number") state.snapshot.settings.slowPptWatts = data.slowPptWatts;
        if (typeof data.fastPptWatts === "number") state.snapshot.settings.fastPptWatts = data.fastPptWatts;
      }
      if (state.snapshot?.systemControl?.hardwareService) {
        const hw = state.snapshot.systemControl.hardwareService;
        if (typeof data.appliedTdpWatts === "number") {
          hw.appliedTdpWatts = data.appliedTdpWatts;
          hw.hwStapmLimitWatts = data.appliedTdpWatts;
        }
        if (typeof data.appliedSlowWatts === "number") {
          hw.appliedSlowWatts = data.appliedSlowWatts;
          hw.hwSlowLimitWatts = data.appliedSlowWatts;
        }
        if (typeof data.appliedFastWatts === "number") {
          hw.appliedFastWatts = data.appliedFastWatts;
          hw.hwFastLimitWatts = data.appliedFastWatts;
        }
      }
      if (state.activeSliderDrag !== "tdp" && typeof data.currentTdpWatts === "number") {
        updateTdpUiImmediate(data.currentTdpWatts);
      }
    } else if (name === "controlValuePatched" && data) {
      if (state.snapshot?.systemControl) {
        const sys = state.snapshot.systemControl;
        if (typeof data.brightnessPercent === "number") sys.brightnessPercent = data.brightnessPercent;
        if (typeof data.volumePercent === "number") sys.volumePercent = data.volumePercent;
        if (typeof data.isMuted === "boolean") sys.isMuted = data.isMuted;
        if (typeof data.systemDrawWatts === "number") sys.systemDrawWatts = data.systemDrawWatts;
        if (data.estimatedStandbyMinutes !== undefined) sys.estimatedStandbyMinutes = data.estimatedStandbyMinutes;
        if (data.estimatedChargerWatts !== undefined) sys.estimatedChargerWatts = data.estimatedChargerWatts;
        if (typeof data.batteryEtaMinutes === "number") sys.batteryEtaMinutes = data.batteryEtaMinutes;
      }
      if (data.kind === "brightness" && state.activeSliderDrag !== "bright") {
        updateBrightnessUiImmediate(data.brightnessPercent);
        if (state.snapshot?.systemControl) patchLiveTelemetryDom(state.snapshot.systemControl);
      } else if (data.kind === "volume" && state.activeSliderDrag !== "vol") {
        updateVolumeUiImmediate(data.volumePercent, data.isMuted);
      }
    } else if (name === "backButtonGamepadRecorded" && Array.isArray(data?.codes)) {
      if (state.backModal.open && state.backModal.tab === "record" && data.codes.length > 0) {
        state.backModal.recordedCodes = normalizeComboCodesList(data.codes);
        state.backModal.recordingActive = false;
        if (typeof window.__hoRefreshBackModal === "function") window.__hoRefreshBackModal();
      }
    } else if (name === "componentProgress" && data?.slot) {
      state.progressBySlot[data.slot] = data.percent;
      if ((state.tab === "opti" && state.optiSubTab === "components") || (state.tab === "controls" && state.settingsSubTab === "components")) render();
    } else if (name === "gamepadStatus") {
      const count = typeof data?.connectedCount === "number" ? data.connectedCount : data?.connected;
      if (typeof count === "number") updateControllerChip(count);
    } else if (name === "gamepadComboRecorded" && data?.recordingId === state.recordingId) {
      finishGamepadComboRecord(data.buttons);
    } else if (name === "gyroTriggerRecorded" && data) {
      state.gyroRecordingTrigger = false;
      if (!data.cancelled && data.activation) {
        rpc("updateGyroSettings", { activation: data.activation }).then((res) => {
          if (res?.gyro && state.snapshot?.settings) state.snapshot.settings.gyro = res.gyro;
          if (res?.gyroStatus && state.snapshot) state.snapshot.gyroStatus = res.gyroStatus;
          showToast(`已绑定体感触发键：${data.label || data.activation}`, "success");
          render();
        }).catch((err) => {
          showToast(err.message || "绑定触发键失败", "error");
          render();
        });
      } else {
        showToast("已取消体感触发键录制", "info");
        render();
      }
    } else if (name === "qamKeyLearned" && data) {
      if (data.rejected) {
        showToast(data.reason || "该按键暂不可单独绑定，请换用功能键或组合键", "warn");
        return;
      }
      const silent = state.qamLearnSilentCancel && !data.learned;
      state.qamLearnSilentCancel = false;
      stopLearnQamCountdown();
      if (state.recordingTarget === "qam") cancelComboRecord();
      if (silent) {
        render();
        return;
      }
      if (data.learned && data.displayText) {
        if (state.snapshot?.settings) {
          state.snapshot.settings.qamHotkey = {
            modifiers: data.modifiers || 0,
            virtualKey: data.virtualKey || 0,
            displayText: data.displayText
          };
        }
        showToast(`已绑定本机侧栏快捷键：${data.displayText}`, "success");
      } else if (data.timedOut) {
        showToast("学习快捷键超时（6 秒内未检测到有效按键或手柄组合）", "info");
      } else {
        showToast("已取消侧栏快捷键学习", "info");
      }
      render();
    } else if (name === "gamepadAction" && data?.action) {
      // Game Bar 小组件的手柄导航由小组件自己发送（target "gamebar"），HaloDeck 发给 QAM 窗口的 "qam" 动作在小组件里忽略
      const expectedTarget = IS_GAMEBAR ? "gamebar" : IS_QAM ? "qam" : "console";
      if (!data.target || data.target === expectedTarget) {
        handleGamepadAction(data.action);
      }
    } else if (name === "systemTelemetry" && data) {
      if (state.snapshot) state.snapshot.systemControl = data;
      patchLiveTelemetryDom(data);
    } else if (name === "pluginEvent" && data?.pluginId) {
      forwardEventToPluginFrame(data.pluginId, data.eventName || "message", data.data);
    } else if (name === "pluginThemeUpdated") {
      if (state.snapshot) state.snapshot.activePluginTheme = data?.variables && Object.keys(data.variables).length ? data : null;
      applyPluginThemeOverride(state.snapshot?.activePluginTheme);
      pushThemeToActivePluginFrame();
    } else if (name === "pluginDownloadProgress" && data) {
      state.pluginDownloadProgress = data.status === "done" ? null : { label: data.label || "正在下载插件...", percent: data.percent || 0 };
      const bar = document.getElementById("pluginDlProgressBanner");
      if (bar) {
        if (data.status === "done") {
          bar.classList.add("hidden");
        } else {
          bar.classList.remove("hidden");
          bar.textContent = `正在下载：${data.label || "插件"} · ${Math.round(data.percent || 0)}%`;
        }
      }
    } else if (name === "appUpdateProgress" && data) {
      state.appUpdateProgress = data.status === "idle" ? null : { version: data.version || "", percent: data.percent || 0, status: data.status || "downloading" };
      syncTopAppVersionChip();
      const btn = document.getElementById("btnApplyAppUpdate");
      const modalBtn = document.getElementById("btnModalApplyAppUpdate");
      const modalProg = document.getElementById("appUpdateModalProg");
      if (data.status === "idle") {
        const latestVer = state.snapshot?.latestUpdate?.latestVersion;
        if (btn) {
          btn.textContent = latestVer ? `一键更新 v${latestVer}` : "一键更新";
          btn.disabled = false;
        }
        if (modalBtn) {
          modalBtn.textContent = latestVer ? `一键更新 v${latestVer}` : "一键更新";
          modalBtn.disabled = false;
        }
        if (modalProg) {
          modalProg.classList.add("hidden");
        }
      } else {
        const text = data.status === "applying"
          ? "校验通过，正在重启更新..."
          : `下载中 ${Math.round(data.percent || 0)}%`;
        if (btn) {
          btn.textContent = text;
          btn.disabled = true;
        }
        if (modalBtn) {
          modalBtn.textContent = text;
          modalBtn.disabled = true;
        }
        if (modalProg) {
          modalProg.classList.remove("hidden");
          modalProg.textContent = text;
        }
      }
    } else if (name === "toast" && data?.message) {
      showToast(data.message, data.kind || "info");
    }
  }

  // ---------------- Formatters & Live Telemetry ----------------
  function syncTopAppVersionChip() {
    if (IS_QAM) return;
    const topVerBtn = document.getElementById("btnTopAppVersion");
    if (!topVerBtn) return;
    const curVer = state.snapshot?.appVersion || "0.6.3";
    const upd = state.snapshot?.latestUpdate;
    const hasUpd = !!(upd && upd.hasUpdate);
    const prog = state.appUpdateProgress;
    if (prog) {
      topVerBtn.classList.add("has-update");
      const targetVer = prog.version || upd?.latestVersion || "";
      if (prog.status === "applying") {
        topVerBtn.textContent = "更新中…";
        topVerBtn.title = `正在校验并重启应用${targetVer ? ` v${targetVer}` : ""}，点击前往「设置 → 更新与诊断」`;
      } else {
        const pct = Math.max(0, Math.min(100, Math.round(prog.percent || 0)));
        topVerBtn.textContent = `↓ ${pct}%`;
        topVerBtn.title = `正在后台下载${targetVer ? ` v${targetVer}` : "更新"}（${pct}%），下载期间可自由切换页面，点击返回「设置 → 更新与诊断」`;
      }
      return;
    }
    topVerBtn.classList.toggle("has-update", hasUpd);
    topVerBtn.textContent = hasUpd ? `↑ v${upd.latestVersion}` : `v${curVer}`;
    topVerBtn.title = hasUpd
      ? `发现新版本 v${upd.latestVersion}，点击前往「设置 → 更新与诊断」`
      : `当前版本 v${curVer}，点击前往「设置 → 更新与诊断」`;
    localizeSubtree(topVerBtn, { cacheOriginal: true });
  }

  function formatRefreshTag(sys) {
    if (!sys) return "--Hz";
    if (sys.isDynamicRefreshRate) {
      const baseHz = sys.baseRefreshRateHz || Math.round((sys.refreshRateHz || 120) / 2);
      return `动态 ${baseHz}–${sys.refreshRateHz || 120}Hz`;
    }
    return `${sys.refreshRateHz || "--"}Hz`;
  }

  function buildRefreshOptions(sys) {
    const baseRates = (sys?.supportedRefreshRates && sys.supportedRefreshRates.length)
      ? sys.supportedRefreshRates.map((h) => ({ value: String(h), label: `${h}Hz` }))
      : [{ value: "60", label: "60Hz" }, { value: "120", label: "120Hz" }];
    if (sys?.dynamicRefreshSupported || sys?.isDynamicRefreshRate) {
      return [...baseRates, { value: "drr", label: "动态" }];
    }
    return baseRates;
  }

  function formatStandbyEta(sys) {
    if (!sys?.hasBattery) return "无电池";
    const mins = (typeof sys.estimatedStandbyMinutes === "number" && sys.estimatedStandbyMinutes > 0)
      ? sys.estimatedStandbyMinutes
      : (sys.batteryEtaMinutes > 0 ? sys.batteryEtaMinutes : 0);
    if (!mins) return "计算中...";
    const h = Math.floor(mins / 60);
    const m = mins % 60;
    return h > 0 ? `${h}h ${String(m).padStart(2, "0")}m` : `${m} 分钟`;
  }

  function computePowerFlowUi(sys, curTdp = 45) {
    if (!sys) {
      return {
        sysDrawNow: 0,
        modeText: "读取中",
        modeClass: "",
        sysVal: "-- W",
        sysSub: "读取电源传感器...",
        batVal: "--%",
        batSub: "--",
        batWarn: false,
        etaVal: "--",
        etaSub: "正在采样",
        badge: "--%",
        kpiBatSub: "整机功耗读取中"
      };
    }

    const apuPowerText = sys.apuPowerWatts != null ? `${sys.apuPowerWatts.toFixed(1)} W` : `目标 ${curTdp}W`;
    const fallbackApu = sys.apuPowerWatts != null ? Math.max(1.5, sys.apuPowerWatts) : 0;
    const sysDrawNow = typeof sys.systemDrawWatts === "number" && sys.systemDrawWatts > 0
      ? sys.systemDrawWatts
      : (fallbackApu > 0 ? fallbackApu * 1.18 + 3.4 + 5.2 * Math.max(0, Math.min(1, (fallbackApu - 9) / 14)) : 0);
    const sysValExact = sysDrawNow > 0 ? `${sysDrawNow.toFixed(1)} W` : "-- W";
    const sysValEst = sysDrawNow > 0 ? `≈${sysDrawNow.toFixed(1)} W` : "-- W";

    const mode = sys.powerRuntimeMode || (
      !sys.hasBattery
        ? "no_battery"
        : (sys.isAcOnline
          ? (sys.isBatteryDischarging && (sys.batteryDischargeWatts > 0.35 || sys.batteryPowerWatts > 0.35)
            ? "ac_discharging"
            : (sys.isCharging ? "charging" : "ac_sustained"))
          : "battery")
    );

    if (mode === "no_battery") {
      return {
        apuPowerText,
        sysDrawNow,
        modeText: "AC 直连 (无电池)",
        modeClass: "live",
        sysVal: sysValEst,
        sysSub: "AC 直供估算整机功耗",
        batVal: "无电池",
        batSub: "外接供电直连",
        batWarn: false,
        etaVal: "持续供电",
        etaSub: "未安装电池组",
        badge: "AC 直连 (无电池)",
        kpiBatSub: `整机 ≈${sysDrawNow.toFixed(1)}W · AC 无电池直连`
      };
    }

    if (mode === "charging") {
      const chgW = Math.max(0, Number(sys.batteryPowerWatts || 0));
      const estIn = sys.estimatedChargerWatts ?? (sysDrawNow + chgW);
      const chgEta = sys.chargeEtaMinutes > 0 ? formatEta(sys.chargeEtaMinutes) : "";
      return {
        apuPowerText,
        sysDrawNow,
        modeText: "正在充电",
        modeClass: "live",
        sysVal: sysValEst,
        sysSub: `不含充电估算 · 充电器 ≈${estIn.toFixed(1)}W`,
        batVal: chgW > 0 ? `+${chgW.toFixed(1)} W` : `${sys.batteryPercent}%`,
        batSub: `${sys.batteryPercent}% · 净充入电池${chgEta ? ` (${chgEta})` : ""}`,
        batWarn: false,
        etaVal: "正在充电",
        etaSub: chgEta ? `供电充足 · ${chgEta}充满` : "充电功率 > 整机功耗 · 持续供电",
        badge: `${sys.batteryPercent}% 正在充电${chgW > 0.5 ? ` (+${chgW.toFixed(0)}W)` : ""}`,
        kpiBatSub: `整机 ≈${sysDrawNow.toFixed(1)}W · 充电器 ≈${estIn.toFixed(1)}W`
      };
    }

    if (mode === "ac_sustained") {
      return {
        apuPowerText,
        sysDrawNow,
        modeText: sys.isBypassPower ? "AC 旁路直供" : "AC 持续供电",
        modeClass: "live",
        sysVal: sysValEst,
        sysSub: sys.isBypassPower ? "AC 旁路估算整机功耗" : "AC 外接估算整机功耗",
        batVal: `${sys.batteryPercent}%`,
        batSub: `电池未放电 · ${(sys.batteryRemainingWh || 0).toFixed(1)} Wh`,
        batWarn: false,
        etaVal: "插电长续航",
        etaSub: sys.isBypassPower ? "充电器功率充足 · 零损耗旁路" : "充电器功率充足 · 持续供电不掉电",
        badge: `${sys.batteryPercent}% ${sys.isBypassPower ? "旁路持续供电" : "插电长续航"}`,
        kpiBatSub: `整机 ≈${sysDrawNow.toFixed(1)}W · 充电器 ≈${(sys.estimatedChargerWatts ?? sysDrawNow).toFixed(1)}W`
      };
    }

    if (mode === "ac_discharging") {
      const disW = Number(sys.batteryDischargeWatts || sys.batteryPowerWatts || 0);
      const estIn = sys.estimatedChargerWatts ?? Math.max(0, sysDrawNow - disW);
      const eta = formatStandbyEta(sys);
      const etaPart = eta && eta !== "计算中..." ? ` · 续航${eta}` : "";
      return {
        apuPowerText,
        sysDrawNow,
        modeText: "供电不足 · 电池补电",
        modeClass: "warn",
        sysVal: sysValEst,
        sysSub: `充电器 ≈${estIn.toFixed(1)}W + 电池补电 ${disW.toFixed(1)}W`,
        batVal: `-${disW.toFixed(1)} W`,
        batSub: `${sys.batteryPercent}% · 充电器低于整机功耗，正在掉电`,
        batWarn: true,
        etaVal: eta,
        etaSub: `充电器不足 · 按电池净放电 ${disW.toFixed(1)}W 计算`,
        badge: `${sys.batteryPercent}% 补电-${disW.toFixed(1)}W${etaPart}`,
        kpiBatSub: `整机 ≈${sysDrawNow.toFixed(1)}W · 补电-${disW.toFixed(1)}W 续航${eta}`
      };
    }

    const disW = Number(sys.batteryDischargeWatts || sysDrawNow || 0);
    const batShownW = sys.batteryPowerWatts > 0 ? sys.batteryPowerWatts : disW;
    const eta = formatStandbyEta(sys);
    const etaPart = eta && eta !== "计算中..." ? ` · 续航${eta}` : "";
    return {
      apuPowerText,
      sysDrawNow,
      modeText: "便携电池供电",
      modeClass: "",
      sysVal: sysValExact,
      sysSub: "APU + 外围即时融合功耗",
      batVal: batShownW > 0 ? `-${batShownW.toFixed(1)} W` : `${sys.batteryPercent}%`,
      batSub: `${sys.batteryPercent}% · ${sys.voltageVolts > 0 ? `${sys.voltageVolts.toFixed(1)}V` : "离线放电"}`,
      batWarn: false,
      etaVal: eta,
      etaSub: `余电 ${(sys.batteryRemainingWh || 0).toFixed(1)} / ${(sys.batteryFullWh || 0).toFixed(1)} Wh`,
      badge: `${sys.batteryPercent}%${sysDrawNow > 0 ? ` -${sysDrawNow.toFixed(1)}W` : " 电池"}${etaPart}`,
      kpiBatSub: `整机 ${sysDrawNow.toFixed(1)}W · 预计续航 ${eta}`
    };
  }

  function formatPowerBadge(sys) {
    return computePowerFlowUi(sys, state.snapshot?.settings?.currentTdpWatts || 45).badge;
  }

  function formatResShort(resStr) {
    if (!resStr) return "1080p";
    if (resStr.startsWith("1920x")) return "1080p";
    if (resStr.startsWith("1600x")) return "900p";
    if (resStr.startsWith("1280x")) return "720p";
    return resStr;
  }

  function formatEta(minutes) {
    if (!minutes || minutes <= 0) return "";
    const h = Math.floor(minutes / 60);
    const m = minutes % 60;
    return h > 0 ? `约 ${h}h ${m}m` : `约 ${m} 分钟`;
  }

  function normalizeFanModeUi(mode) {
    const m = String(mode || "auto").toLowerCase();
    if (m === "manual") return "manual";
    if (m === "curve" || m === "silent" || m === "balanced" || m === "turbo") return "curve";
    return "auto";
  }

  function formatFanModeLabel(mode) {
    switch (normalizeFanModeUi(mode)) {
      case "manual": return "直接百分比";
      case "curve": return "温度曲线";
      default: return "EC 自动";
    }
  }

  function getDefaultFanCurves() {
    return [
      {
        id: "low_rpm",
        name: "低噪温控 (30–80%)",
        points: [
          { tempC: 40, fanPercent: 30 },
          { tempC: 55, fanPercent: 38 },
          { tempC: 68, fanPercent: 52 },
          { tempC: 76, fanPercent: 68 },
          { tempC: 82, fanPercent: 85 }
        ]
      },
      {
        id: "linear_60",
        name: "标准线性 (35–92%)",
        points: [
          { tempC: 40, fanPercent: 35 },
          { tempC: 55, fanPercent: 48 },
          { tempC: 65, fanPercent: 62 },
          { tempC: 75, fanPercent: 78 },
          { tempC: 82, fanPercent: 92 }
        ]
      },
      {
        id: "max_cool",
        name: "低温优先 (45–100%)",
        points: [
          { tempC: 35, fanPercent: 45 },
          { tempC: 50, fanPercent: 60 },
          { tempC: 62, fanPercent: 78 },
          { tempC: 72, fanPercent: 92 },
          { tempC: 80, fanPercent: 100 }
        ]
      }
    ];
  }

  function getActiveFanCurve(settings) {
    const curves = (settings?.fanCurves && settings.fanCurves.length) ? settings.fanCurves : getDefaultFanCurves();
    const id = settings?.activeFanCurveId;
    return curves.find((c) => c.id === id) || curves[0];
  }

  function evaluateFanCurvePct(tempC, points) {
    const pts = (points && points.length ? [...points] : getDefaultFanCurves()[1].points)
      .slice()
      .sort((a, b) => a.tempC - b.tempC);
    const t = Math.max(0, Math.min(115, Number(tempC) || 48));
    let pct;
    if (t <= pts[0].tempC) pct = pts[0].fanPercent;
    else if (t >= pts[pts.length - 1].tempC) pct = pts[pts.length - 1].fanPercent;
    else {
      pct = pts[pts.length - 1].fanPercent;
      for (let i = 0; i < pts.length - 1; i++) {
        const p0 = pts[i];
        const p1 = pts[i + 1];
        if (t >= p0.tempC && t <= p1.tempC) {
          const ratio = p1.tempC === p0.tempC ? 1 : (t - p0.tempC) / (p1.tempC - p0.tempC);
          pct = Math.round(p0.fanPercent + (p1.fanPercent - p0.fanPercent) * ratio);
          break;
        }
      }
    }
    pct = Math.max(20, Math.min(100, pct));
    if (t >= 86) pct = 100;
    else if (t >= 82 && pct < 80) pct = 80;
    return pct;
  }

  function renderFanCurveSvg(curve, curTempC, evalPct) {
    const W = 360;
    const H = 148;
    const padL = 32;
    const padR = 14;
    const padT = 14;
    const padB = 22;
    const iw = W - padL - padR;
    const ih = H - padT - padB;
    const minT = 30;
    const maxT = 95;
    const minF = 20;
    const maxF = 100;

    const mapX = (t) => padL + ((Math.max(minT, Math.min(maxT, t)) - minT) / (maxT - minT)) * iw;
    const mapY = (f) => padT + (1 - (Math.max(minF, Math.min(maxF, f)) - minF) / (maxF - minF)) * ih;

    const pts = (curve?.points || getDefaultFanCurves()[1].points)
      .slice()
      .sort((a, b) => a.tempC - b.tempC);
    const coordStr = pts.map((p) => `${mapX(p.tempC).toFixed(1)},${mapY(p.fanPercent).toFixed(1)}`).join(" ");
    const areaStr = pts.length
      ? `${mapX(pts[0].tempC).toFixed(1)},${(padT + ih).toFixed(1)} ${coordStr} ${mapX(pts[pts.length - 1].tempC).toFixed(1)},${(padT + ih).toFixed(1)}`
      : "";

    const safetyX = mapX(82).toFixed(1);
    const safetyY = mapY(80).toFixed(1);
    const liveX = mapX(curTempC || 48).toFixed(1);
    const liveY = mapY(evalPct).toFixed(1);

    const isFrost = isLightTheme(document.body.dataset.theme || "aurora");
    const gridStroke = isFrost ? "rgba(15,23,42,0.09)" : "rgba(255,255,255,0.08)";
    const axisFill = isFrost ? "#475569" : "#7f8da3";
    const nodeLabelFill = isFrost ? "#0f172a" : "#cbd5e1";
    const nodeCenterFill = isFrost ? "#ffffff" : "#0f1722";
    const curveColor = isFrost ? "#2563eb" : "#2dd4bf";

    return `
      <svg class="fan-curve-svg" viewBox="0 0 ${W} ${H}" role="img" aria-label="温度与风扇占空比曲线图">
        <defs>
          <linearGradient id="fanCurveArea" x1="0" y1="0" x2="0" y2="1">
            <stop offset="0%" stop-color="${curveColor}" stop-opacity="0.28" />
            <stop offset="100%" stop-color="${curveColor}" stop-opacity="0.02" />
          </linearGradient>
        </defs>
        ${[40, 60, 80, 100].map((f) => {
          const y = mapY(f).toFixed(1);
          return `<line x1="${padL}" y1="${y}" x2="${W - padR}" y2="${y}" stroke="${gridStroke}" stroke-width="1" />
                  <text x="4" y="${Number(y) + 3}" fill="${axisFill}" font-size="9">${f}%</text>`;
        }).join("")}
        ${[40, 55, 70, 82].map((t) => {
          const x = mapX(t).toFixed(1);
          return `<line x1="${x}" y1="${padT}" x2="${x}" y2="${padT + ih}" stroke="${gridStroke}" stroke-width="1" />
                  <text x="${Number(x) - 9}" y="${H - 6}" fill="${t >= 82 ? "#d97706" : axisFill}" font-size="9">${t}°</text>`;
        }).join("")}
        <rect x="${safetyX}" y="${padT}" width="${(W - padR - Number(safetyX)).toFixed(1)}" height="${(Number(safetyY) - padT).toFixed(1)}" fill="rgba(245,158,11,0.12)" stroke="rgba(245,158,11,0.4)" stroke-dasharray="3,3" stroke-width="1" />
        ${areaStr ? `<polygon points="${areaStr}" fill="url(#fanCurveArea)" />` : ""}
        ${coordStr ? `<polyline points="${coordStr}" fill="none" stroke="${curveColor}" stroke-width="2.2" stroke-linejoin="round" />` : ""}
        ${pts.map((p) => `
          <circle cx="${mapX(p.tempC).toFixed(1)}" cy="${mapY(p.fanPercent).toFixed(1)}" r="4.2" fill="${nodeCenterFill}" stroke="${curveColor}" stroke-width="2" />
          <text x="${mapX(p.tempC).toFixed(1)}" y="${Math.max(11, mapY(p.fanPercent) - 7).toFixed(1)}" text-anchor="middle" fill="${nodeLabelFill}" font-size="8.5" font-weight="600">${p.fanPercent}%</text>
        `).join("")}
        <circle cx="${liveX}" cy="${liveY}" r="5" fill="#f59e0b" stroke="#111827" stroke-width="1.5" />
      </svg>
    `;
  }

  function buildSvgChart(seriesA, seriesB, maxA, maxB, colorA, colorB, labelA, labelB) {
    const W = 360;
    const H = 110;
    const padX = 8;
    const padY = 12;
    const innerW = W - padX * 2;
    const innerH = H - padY * 2;

    const toPts = (arr, cap) => {
      if (!Array.isArray(arr) || arr.length === 0) return "";
      const list = arr.length === 1 ? [arr[0], arr[0]] : arr;
      const safeCap = Math.max(1, cap || 100);
      return list.map((v, idx) => {
        const x = padX + (idx / (list.length - 1)) * innerW;
        const clamped = Math.max(0, Math.min(safeCap, Number(v) || 0));
        const y = padY + innerH - (clamped / safeCap) * innerH;
        return `${x.toFixed(1)},${y.toFixed(1)}`;
      }).join(" ");
    };

    const ptsA = toPts(seriesA, maxA);
    const ptsB = seriesB ? toPts(seriesB, maxB) : "";
    const lastA = Array.isArray(seriesA) && seriesA.length ? seriesA[seriesA.length - 1] : 0;
    const lastB = Array.isArray(seriesB) && seriesB.length ? seriesB[seriesB.length - 1] : 0;

    const isFrost = isLightTheme(document.body.dataset.theme || "aurora");
    const gridDash = isFrost ? "rgba(15,23,42,0.09)" : "rgba(255,255,255,0.07)";
    const gridBase = isFrost ? "rgba(15,23,42,0.14)" : "rgba(255,255,255,0.09)";
    const safeColorA = isFrost && colorA === "#2dd4bf" ? "#0d9488" : (isFrost && colorA === "#38bdf8" ? "#2563eb" : colorA);
    const safeColorB = isFrost && colorB === "#fbbf24" ? "#d97706" : colorB;

    const areaA = ptsA
      ? `<polygon points="${padX},${padY + innerH} ${ptsA} ${W - padX},${padY + innerH}" fill="${safeColorA}" fill-opacity="0.14" />`
      : "";

    return `
      <svg class="sparkline-svg" viewBox="0 0 ${W} ${H}" preserveAspectRatio="none" aria-hidden="true">
        <line x1="${padX}" y1="${padY}" x2="${W - padX}" y2="${padY}" stroke="${gridDash}" stroke-dasharray="3 3" />
        <line x1="${padX}" y1="${padY + innerH / 2}" x2="${W - padX}" y2="${padY + innerH / 2}" stroke="${gridDash}" stroke-dasharray="3 3" />
        <line x1="${padX}" y1="${padY + innerH}" x2="${W - padX}" y2="${padY + innerH}" stroke="${gridBase}" />
        ${areaA}
        ${ptsA ? `<polyline fill="none" stroke="${safeColorA}" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round" points="${ptsA}" />` : ""}
        ${ptsB ? `<polyline fill="none" stroke="${safeColorB}" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round" stroke-dasharray="4 2" points="${ptsB}" />` : ""}
        <text x="${padX + 2}" y="11" fill="${safeColorA}" font-size="9.5" font-weight="600">${esc(labelA)}: ${esc(Math.round(lastA))}</text>
        ${seriesB ? `<text x="${W - padX - 2}" y="11" text-anchor="end" fill="${safeColorB}" font-size="9.5" font-weight="600">${esc(labelB)}: ${esc(Math.round(lastB))}</text>` : ""}
      </svg>
    `;
  }

  function formatSteadyBadge(sys, settings) {
    const mode = String(settings?.steadyEcoMode || "off").toLowerCase();
    if (sys?.steadyEcoActive) {
      const cnt = sys.isolatedProcessCount || 0;
      return {
        text: cnt > 0 ? `生效中 · 已收敛 ${cnt} 项后台` : "优化生效中",
        live: true
      };
    }
    if (mode === "auto") {
      return { text: "待命中", live: false };
    }
    return { text: "已关闭", live: false };
  }

  function patchLiveTelemetryDom(sys) {
    if (!sys) return;
    const hw = sys.hardwareService || {};
    const maxTemp = Math.max(sys.gpuTempC || 0, sys.cpuTempC || 0);
    const apuText = sys.apuPowerWatts != null ? `${sys.apuPowerWatts.toFixed(1)}W` : "--W";
    const vramUsedGb = ((sys.vramUsedMb || 0) / 1024).toFixed(1);
    const vramTotalGb = sys.vramTotalMb > 0 ? (sys.vramTotalMb / 1024).toFixed(0) : "16";
    const sharedGb = ((sys.sharedVramUsedMb || 0) / 1024).toFixed(1);
    const fpsText = sys.currentFps > 0 ? `${sys.currentFps} FPS` : "待检测游戏";
    const frameTimeText = sys.frameTimeMs > 0
      ? `${sys.frameTimeMs.toFixed(1)} ms · ETW 无钩子`
      : ((hw.daemonVersion || 0) >= 3 ? "DX11 / DX12 / Vulkan 就绪" : "升级硬件服务 v3 解锁");

    const topApuLabel = document.getElementById("topApuLabel");
    if (topApuLabel) {
      const fpsPrefix = sys.currentFps > 0 ? `${sys.currentFps}FPS · ` : "";
      topApuLabel.textContent = `${fpsPrefix}${apuText} · C${sys.cpuTempC || "--"}°/G${sys.gpuTempC || "--"}°`;
    }

    const curTdp = state.snapshot?.settings?.currentTdpWatts || 45;
    const pfUi = computePowerFlowUi(sys, curTdp);

    const topSysLabel = document.getElementById("topSysLabel");
    if (topSysLabel) {
      const hzShort = sys.isDynamicRefreshRate ? `动态${sys.refreshRateHz || 120}Hz` : `${sys.refreshRateHz || "--"}Hz`;
      topSysLabel.textContent = `${hzShort} · ${sys.hasBattery ? `${sys.batteryPercent}%` : "AC直供"}`;
      localizeSubtree(topSysLabel, { cacheOriginal: true });
    }

    const dispRefreshSub = document.getElementById("dispRefreshSub");
    if (dispRefreshSub) {
      dispRefreshSub.textContent = tr(`${formatRefreshTag(sys)}${sys.dynamicRefreshSupported ? " · VRR 自适应" : ""}`);
    }

    const ckFps = document.getElementById("ckFps");
    if (ckFps) ckFps.textContent = tr(sys.currentFps > 0 ? `${sys.currentFps} FPS` : "待机");
    const ckFpsSub = document.getElementById("ckFpsSub");
    if (ckFpsSub) ckFpsSub.textContent = tr(sys.frameTimeMs > 0 ? `${sys.frameTimeMs.toFixed(1)} ms` : "DX12/VK 就绪");
    const ckTemp = document.getElementById("ckTemp");
    if (ckTemp) ckTemp.textContent = `C ${sys.cpuTempC || "--"}° · G ${sys.gpuTempC || "--"}°`;
    const ckCpuSub = document.getElementById("ckCpuSub");
    if (ckCpuSub) ckCpuSub.textContent = `CPU ${sys.cpuUsagePercent || 0}% · ${sys.cpuClockMhz || "--"}MHz`;
    const ckGpuClk = document.getElementById("ckGpuClk");
    if (ckGpuClk) ckGpuClk.textContent = `${sys.gpuUsagePercent || 0}% · ${sys.gfxClockMhz || 0}MHz`;
    const ckVramSub = document.getElementById("ckVramSub");
    if (ckVramSub) ckVramSub.textContent = tr(`显存 ${vramUsedGb}/${vramTotalGb}G`);
    const ckApuBar = document.getElementById("ckApuBar");
    if (ckApuBar) ckApuBar.style.width = `${Math.max(4, Math.min(100, ((sys.apuPowerWatts || 0) / Math.max(15, curTdp)) * 100)).toFixed(0)}%`;
    const ckGpuBar = document.getElementById("ckGpuBar");
    if (ckGpuBar) ckGpuBar.style.width = `${Math.max(4, Math.min(100, sys.gpuUsagePercent || 0))}%`;
    const ckTempBar = document.getElementById("ckTempBar");
    if (ckTempBar) ckTempBar.style.width = `${Math.max(8, Math.min(100, ((maxTemp || 35) / 95) * 100)).toFixed(0)}%`;
    const ckFanBar = document.getElementById("ckFanBar");
    if (ckFanBar) {
      const pwmP = hw.appliedFanPwm > 0 ? Math.round((hw.appliedFanPwm / 244) * 100) : (hw.fanRpm > 0 ? Math.min(100, Math.round((hw.fanRpm / 5200) * 100)) : 12);
      ckFanBar.style.width = `${Math.max(6, pwmP)}%`;
    }

    const qamDispSummary = document.getElementById("qamDispSummary");
    if (qamDispSummary) {
      qamDispSummary.textContent = tr(`${formatRefreshTag(sys)} · ${formatResShort(`${sys.screenWidth}x${sys.screenHeight}`)}`);
    }

    const pfModeBadge = document.getElementById("pfModeBadge");
    if (pfModeBadge) {
      pfModeBadge.textContent = tr(pfUi.modeText);
      pfModeBadge.className = `hh-card-badge ${pfUi.modeClass}`.trim();
    }

    const pfApuVal = document.getElementById("pfApuVal");
    if (pfApuVal) pfApuVal.textContent = tr(pfUi.apuPowerText);

    const pfApuSub = document.getElementById("pfApuSub");
    if (pfApuSub) pfApuSub.textContent = `GPU ${sys.gpuUsagePercent || 0}% · CPU ${sys.cpuTempC || "--"}° / GPU ${sys.gpuTempC || "--"}°C`;

    const pfSysVal = document.getElementById("pfSysVal");
    if (pfSysVal) pfSysVal.textContent = tr(pfUi.sysVal);

    const pfSysSub = document.getElementById("pfSysSub");
    if (pfSysSub) pfSysSub.textContent = tr(pfUi.sysSub);

    const pfBatVal = document.getElementById("pfBatVal");
    if (pfBatVal) {
      pfBatVal.textContent = tr(pfUi.batVal);
      pfBatVal.classList.toggle("warn-amber", !!pfUi.batWarn);
    }

    const pfBatSub = document.getElementById("pfBatSub");
    if (pfBatSub) pfBatSub.textContent = tr(pfUi.batSub);

    const pfEtaVal = document.getElementById("pfEtaVal");
    if (pfEtaVal) pfEtaVal.textContent = tr(pfUi.etaVal);

    const pfEtaSub = document.getElementById("pfEtaSub");
    if (pfEtaSub) pfEtaSub.textContent = tr(pfUi.etaSub);

    const biosAutoFan = isBiosAutoFanMode(hw);
    const fanRpmBadge = document.getElementById("fanRpmBadge");
    if (fanRpmBadge) {
      const pwmPct = hw.appliedFanPwm > 0 ? Math.round((hw.appliedFanPwm / 244) * 100) : 0;
      fanRpmBadge.textContent = tr(hw.ecReady && hw.fanRpm > 0
        ? `${hw.fanRpm} RPM · PWM ${pwmPct}%`
        : (biosAutoFan ? "BIOS 自动温控" : (hw.serviceRunning ? "仅 SMU 就绪" : "EC 未授权")));
    }

    const pmReadback = document.getElementById("pmReadbackLine");
    if (pmReadback) {
      if (hw.hwStapmLimitWatts != null) {
        const sStr = hw.hwSlowLimitWatts != null ? hw.hwSlowLimitWatts.toFixed(1) : "--";
        const fStr = hw.hwFastLimitWatts != null ? hw.hwFastLimitWatts.toFixed(1) : "--";
        pmReadback.textContent = tr(`PM 实读 (${hw.pmTableVersion || "SMU"})：SPL ${hw.hwStapmLimitWatts.toFixed(1)}W · sPPT ${sStr}W · fPPT ${fStr}W`);
      }
    }

    const steadyUi = formatSteadyBadge(sys, state.snapshot?.settings);
    const steadyBadge = document.getElementById("steadyStatusBadge");
    if (steadyBadge) {
      steadyBadge.textContent = steadyUi.text;
      steadyBadge.classList.toggle("live", steadyUi.live);
    }
    const qamSteadyBadge = document.getElementById("qamSteadyBadge");
    if (qamSteadyBadge) {
      qamSteadyBadge.textContent = steadyUi.text;
      qamSteadyBadge.classList.toggle("live", steadyUi.live);
    }

    const setEl = (id, text) => {
      const el = document.getElementById(id);
      if (el) el.textContent = tr(text);
    };

    setEl("kpiFps", fpsText);
    setEl("kpiFpsSub", frameTimeText);
    setEl("kpiApuW", sys.apuPowerWatts != null ? `${sys.apuPowerWatts.toFixed(1)} W` : "-- W");
    setEl("kpiApuSub", isPowerControlEnabled()
      ? `设定 ${state.snapshot?.settings?.currentTdpWatts || 40}W · ${sys.adlAvailable ? "ADL2 采样" : "待命"}`
      : (hw.hwStapmLimitWatts != null ? `PM ${hw.hwStapmLimitWatts.toFixed(0)}W` : (sys.adlAvailable ? "ADL2 采样" : "待命")));
    setEl("kpiGpuLoad", `${sys.gpuUsagePercent || 0}%`);
    setEl("kpiGpuSub", `${sys.gfxClockMhz || 0} MHz · 显存频率 ${sys.memClockMhz || 0} MHz`);
    setEl("kpiVram", `${vramUsedGb} / ${vramTotalGb} GB`);
    setEl("kpiVramSub", `专用 ${sys.vramUsedMb || 0}MB · 共享 ${sys.sharedVramUsedMb || 0}MB (${sharedGb}G)`);
    setEl("kpiCpuLoad", `${sys.cpuUsagePercent || 0}%`);
    setEl("kpiCpuSub", sys.cpuClockMhz > 0 ? `${sys.cpuClockMhz} MHz` : (sys.cpuName || "AMD Ryzen"));
    setEl("kpiCpuTemp", `CPU ${sys.cpuTempC || "--"}°C`);
    setEl("kpiGpuTempSub", `GPU ${sys.gpuTempC || "--"}°C · 风扇 ${hw.fanRpm || 0} RPM`);
    setEl("kpiMem", sys.totalRamGb > 0 ? `${sys.usedRamGb} / ${sys.totalRamGb} GB` : "-- GB");
    setEl("kpiBat", pfUi.badge);
    setEl("kpiBatSub", pfUi.kpiBatSub);

    // Bento live telemetry strip
    setEl("bentoLiveFps", sys.currentFps > 0 ? `${sys.currentFps} FPS` : "桌面待命");
    setEl("bentoLiveTemp", `C ${sys.cpuTempC || "--"}° · G ${sys.gpuTempC || "--"}°`);
    setEl("bentoLiveGpu", `${sys.gpuUsagePercent || 0}% · ${sys.gfxClockMhz || 0}MHz`);
    setEl("bentoLiveFan", hw.ecReady && hw.fanRpm > 0 ? `${hw.fanRpm} RPM` : (biosAutoFan ? "BIOS 自动温控" : (hw.serviceRunning ? "自动温控" : "待授权")));

    // QAM live tiles & monitor grid
    setEl("qamStripApu", sys.apuPowerWatts != null
      ? (isPowerControlEnabled()
        ? `${sys.apuPowerWatts.toFixed(1)}W / ${state.snapshot?.settings?.currentTdpWatts || 40}W`
        : `${sys.apuPowerWatts.toFixed(1)}W${hw.hwStapmLimitWatts != null ? ` / ${hw.hwStapmLimitWatts.toFixed(0)}W` : ""}`)
      : "--W");
    setEl("qamStripBat", formatPowerBadge(sys));
    setEl("qamStripTherm", `C${sys.cpuTempC || "--"}° G${sys.gpuTempC || "--"}° · ${hw.fanRpm || 0}R`);
    if (state.activeSliderDrag !== "bright" && typeof sys.brightnessPercent === "number" && sys.brightnessSupported) {
      updateBrightnessUiImmediate(sys.brightnessPercent);
    }
    if (state.activeSliderDrag !== "vol" && typeof sys.volumePercent === "number") {
      updateVolumeUiImmediate(sys.volumePercent, !!sys.isMuted);
    }
    setEl("qamKpiFps", sys.currentFps > 0 ? `${sys.currentFps} FPS` : "-- FPS");
    setEl("qamKpiApu", sys.apuPowerWatts != null ? `${sys.apuPowerWatts.toFixed(1)} W` : "-- W");
    setEl("qamKpiGpu", `${sys.gpuUsagePercent || 0}% · ${sys.gfxClockMhz || 0}M`);
    setEl("qamKpiTemp", `C ${sys.cpuTempC || "--"}° / G ${sys.gpuTempC || "--"}°`);
    setEl("qamKpiVram", `${vramUsedGb}/${vramTotalGb}G (+${sharedGb}G)`);
    setEl("qamKpiMem", `${sys.usedRamGb || "--"}G · ${hw.fanRpm || 0}RPM`);

    const chartPower = document.getElementById("svgChartPowerTemp");
    if (chartPower) {
      chartPower.innerHTML = buildSvgChart(sys.apuWattsHistory || [], sys.tempHistory || [], 120, 100, "#2dd4bf", "#fbbf24", "APU W", "Temp °C");
    }
    const ckChartPower = document.getElementById("ckChartPowerTemp");
    if (ckChartPower) {
      ckChartPower.innerHTML = buildSvgChart(sys.apuWattsHistory || [], sys.tempHistory || [], 100, 95, "#2dd4bf", "#fbbf24", "APU W", "Temp °C");
    }
    const chartLoad = document.getElementById("svgChartGpuCpu");
    if (chartLoad) {
      chartLoad.innerHTML = buildSvgChart(sys.gpuUsageHistory || [], sys.cpuUsageHistory || [], 100, 100, "#38bdf8", "#a78bfa", "GPU %", "CPU %");
    }
    const qamSpark = document.getElementById("qamOsdSparkline");
    if (qamSpark) {
      qamSpark.innerHTML = buildSvgChart(sys.apuWattsHistory || [], sys.gpuUsageHistory || [], 85, 100, "#2dd4bf", "#38bdf8", "APU W", "GPU %");
    }
    const qamSpark2 = document.getElementById("qamOsdSparkline2");
    if (qamSpark2) {
      qamSpark2.innerHTML = buildSvgChart(sys.cpuUsageHistory || [], sys.tempHistory || [], 100, 100, "#a78bfa", "#fbbf24", "CPU %", "Temp °C");
    }
    const qamPowerChip = document.getElementById("qamPowerChip");
    if (qamPowerChip) {
      const fpsBadge = sys.currentFps > 0 ? `${sys.currentFps} FPS · ` : "";
      qamPowerChip.textContent = `${fpsBadge}APU ${apuText}`;
    }
    const qamRibbonLeft = document.getElementById("qamRibbonLeft");
    if (qamRibbonLeft) {
      const fpsBadge = sys.currentFps > 0 ? `${sys.currentFps} FPS · ` : "";
      const hwSpl = state.snapshot?.systemControl?.hardwareService?.hwStapmLimitWatts;
      const targetText = isPowerControlEnabled()
        ? ` / ${curTdp}W`
        : (hwSpl != null ? ` / ${Math.round(hwSpl)}W` : "");
      qamRibbonLeft.textContent = `${fpsBadge}APU ${apuText}${targetText}`;
    }
    const qamRibbonRight = document.getElementById("qamRibbonRight");
    if (qamRibbonRight) {
      const rpm = hw.fanRpm || 0;
      qamRibbonRight.textContent = `C${sys.cpuTempC || "--"}°/G${sys.gpuTempC || "--"}° · ${rpm}R`;
    }
  }

  function formatConfigSummary(cfg, compact = false) {
    if (!cfg) return compact ? "已注入" : "OptiScaler 已生效";
    const srLabels = compact
      ? { native: "原生", fsr4_int8: "FSR4", fsr4_int8_lite: "4 Lite", xess: "XeSS", fsr31: "FSR3.1", fsr3: "FSR3.1" }
      : { native: "原生分辨率", fsr4_int8: "FSR 4.1.2", fsr4_int8_lite: "FSR 4.1.2 Lite", xess: "XeSS 2.0", fsr31: "FSR 3.1", fsr3: "FSR 3.1" };
    const fgLabels = { xefg: "XeFG", optifg: "OptiFG", nukems: "Nukem", nofg: "无插帧" };
    const sr = srLabels[cfg.srMode] || cfg.srMode || "FSR";
    let fg = fgLabels[cfg.fgType] || cfg.fgType || "XeFG";
    if ((cfg.fgType || "xefg") === "xefg") {
      const mult = Math.min(4, Math.max(2, Number(cfg.xeFgMultiplier) || 2));
      const dmfg = !!cfg.xeFgDynamicMfg;
      const dmfgTarget = dmfg && (Number(cfg.xeFgDynamicTargetFps) || 0) >= 10 ? Number(cfg.xeFgDynamicTargetFps) : 0;
      if (compact) {
        if (dmfg) fg = `XeFG ${mult}X·DMFG`;
        else if (mult > 2) fg = `XeFG ${mult}X`;
      } else {
        if (dmfg) fg = dmfgTarget >= 10 ? `XeFG ${mult}X · DMFG ${dmfgTarget}帧` : `XeFG ${mult}X · DMFG`;
        else if (mult > 2) fg = `XeFG ${mult}X`;
      }
    }
    if (compact) {
      const cap = cfg.framerateLimit > 0 ? `·${cfg.framerateLimit}` : "";
      return `${sr}+${fg}${cap}`;
    }
    const parts = [sr, fg];
    if (cfg.framerateLimit > 0) parts.push(`${cfg.framerateLimit}帧`);
    if (cfg.vsyncMode === "on") parts.push("防撕裂");
    else if (cfg.vsyncMode === "off") parts.push("关垂直同步");
    return parts.join(" · ");
  }

  function syncConfigFromActiveGame(snap) {
    const active = snap?.activeInspectGame || snap?.runningGame || (snap?.games || [])[0] || null;
    const nextGameId = active?.id || null;
    const gameChanged = nextGameId !== state.activeGameId;

    if (gameChanged) {
      state.activeGameId = nextGameId;
      state._userModifiedConfig = false;
    }

    if (!gameChanged && state._userModifiedConfig) {
      return;
    }

    if (active?.injection?.isInjected && active.injection.appliedConfig) {
      state.config = { ...DEFAULT_CONFIG, ...active.injection.appliedConfig };
      state.selectedPresetId = active.injection.presetId || "custom";
    } else {
      const presets = snap?.presets || [];
      const defaultId = snap?.settings?.defaultPresetId;
      const preset = presets.find((x) => x.id === defaultId) || presets[0];
      if (preset) {
        state.selectedPresetId = preset.id;
        state.config = { ...DEFAULT_CONFIG, ...preset.config };
      } else {
        state.selectedPresetId = "strix-halo-quality";
        state.config = { ...DEFAULT_CONFIG };
      }
    }
  }

  function resolveGpdSlotState(mode, slots, keyCode, comboCodes) {
    const isMacroMode = mode === 2 || mode === 6;
    const combo = isMacroMode && Array.isArray(comboCodes) && comboCodes.length >= 2
      ? normalizeComboCodesList(comboCodes)
      : [];
    const safeSlots = typeof slots === "number" ? slots : 0;
    const safeKey = typeof keyCode === "number" ? keyCode : 0;
    if (combo.length >= 2) {
      return { key: 0, combo, legacyMode0: false };
    }
    if (isMacroMode) {
      if (safeSlots <= 0 || safeKey === 0) {
        return { key: 0, combo: [], legacyMode0: false };
      }
      if (safeSlots === 1) {
        return { key: safeKey, combo: [], legacyMode0: false };
      }
      // Multi-slot custom/factory macro with gaps or pauses: preserve unless user explicitly edits
      return { key: -1, combo: [], legacyMode0: false };
    }
    // Legacy v0.5.x AllyDeck wrote mode=0; show its key so user can re-apply in fixed V2 mode=2 format
    return { key: safeKey, combo: [], legacyMode0: mode === 0 && safeKey > 0 };
  }

  function syncGpdDraft(gpd) {
    if (!gpd) return;
    if (!gpd.connected) {
      state.gpdDraft = {
        l4Key: -1,
        r4Key: -1,
        l4Combo: [],
        r4Combo: [],
        rumble: typeof gpd.rumbleLevel === "number" ? gpd.rumbleLevel : 1,
        leftDeadzone: typeof gpd.leftDeadzone === "number" ? gpd.leftDeadzone : 0,
        rightDeadzone: typeof gpd.rightDeadzone === "number" ? gpd.rightDeadzone : 0
      };
      return;
    }
    const l4 = resolveGpdSlotState(gpd.l4Mode, gpd.l4Slots, gpd.l4KeyCode, gpd.l4ComboCodes);
    const r4 = resolveGpdSlotState(gpd.r4Mode, gpd.r4Slots, gpd.r4KeyCode, gpd.r4ComboCodes);
    state.gpdDraft = {
      l4Key: l4.key,
      r4Key: r4.key,
      l4Combo: l4.combo,
      r4Combo: r4.combo,
      rumble: typeof gpd.rumbleLevel === "number" ? gpd.rumbleLevel : 1,
      leftDeadzone: typeof gpd.leftDeadzone === "number" ? gpd.leftDeadzone : 0,
      rightDeadzone: typeof gpd.rightDeadzone === "number" ? gpd.rightDeadzone : 0
    };
  }

  function syncThemeDom(rawTheme) {
    const norm = normalizeUiTheme(rawTheme);
    const light = isLightTheme(norm);
    const glass = isGlassTheme(norm);
    const nativeWin11 = !!(state.snapshot?.win11BackdropSupported && glass);
    document.body.dataset.theme = norm;
    document.body.dataset.tone = light ? "light" : "dark";
    document.body.dataset.glass = glass ? "true" : "false";
    document.body.dataset.nativeBackdrop = nativeWin11 ? "true" : "false";
    const found = UI_THEMES.find((t) => t.id === norm) || UI_THEMES[0];
    const lbl = document.getElementById("topThemeLabel");
    if (lbl) {
      lbl.textContent = found.shortLabel;
      localizeSubtree(lbl, { cacheOriginal: true });
    }
  }

  function syncLayoutDom(rawLayout) {
    const norm = rawLayout === "cockpit" ? "cockpit" : "bento";
    document.body.dataset.layout = norm;
    const found = UI_LAYOUTS.find((l) => l.id === norm) || UI_LAYOUTS[0];
    const lbl = document.getElementById("topLayoutLabel");
    if (lbl) {
      lbl.textContent = found.shortLabel;
      localizeSubtree(lbl, { cacheOriginal: true });
    }
  }

  const PLUGIN_THEME_VAR_ALLOWLIST = [
    "--bg-base", "--bg-elevated", "--bg-card", "--bg-card-solid", "--bg-subtile", "--bg-row", "--bg-well",
    "--text-primary", "--text-secondary", "--text-muted",
    "--border", "--border-strong",
    "--accent", "--accent-hover", "--accent-soft", "--accent-glow", "--accent-grad",
    "--radius-sm", "--radius-md", "--radius-lg", "--radius-card", "--radius-inner",
    "--hd-window-backdrop",
    "--bg-app", "--bg-panel", "--surface-subtle"
  ];

  function detectColorBrightness(colorStr) {
    if (typeof colorStr !== "string") return null;
    const s = colorStr.trim();
    const hex = /^#([a-f\d]{2})([a-f\d]{2})([a-f\d]{2})$/i.exec(s);
    if (hex) {
      return 0.299 * parseInt(hex[1], 16) + 0.587 * parseInt(hex[2], 16) + 0.114 * parseInt(hex[3], 16);
    }
    const rgb = /^rgba?\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)/i.exec(s);
    if (rgb) {
      return 0.299 * Number(rgb[1]) + 0.587 * Number(rgb[2]) + 0.114 * Number(rgb[3]);
    }
    return null;
  }

  function applyPluginThemeOverride(themeObj) {
    const target = document.body.style;
    for (const k of PLUGIN_THEME_VAR_ALLOWLIST) {
      target.removeProperty(k);
    }
    const vars = themeObj?.variables;
    if (!vars || typeof vars !== "object") {
      document.body.classList.remove("has-plugin-theme");
      // Restore user's base Aurora/Frost mode when plugin theme is cleared
      syncThemeDom(state.snapshot?.settings?.uiTheme || "aurora");
      return;
    }
    document.body.classList.add("has-plugin-theme");
    // Automatically align surface contrast & glass backdrop with the plugin skin's base luminance / backdrop request
    const backdropReq = String(vars["--hd-window-backdrop"] || "").trim().toLowerCase();
    const wantsGlass = backdropReq && backdropReq !== "none" && backdropReq !== "solid" && backdropReq !== "off";
    const bgSample = vars["--bg-base"] || vars["--bg-app"];
    const luma = detectColorBrightness(bgSample);
    if (wantsGlass) {
      const lightGlass = backdropReq.includes("light") || (luma !== null && luma > 145);
      document.body.dataset.theme = lightGlass ? "liquid-light" : "liquid-dark";
      document.body.dataset.tone = lightGlass ? "light" : "dark";
      document.body.dataset.glass = "true";
      document.body.dataset.nativeBackdrop = state.snapshot?.win11BackdropSupported ? "true" : "false";
    } else if (luma !== null) {
      const lightSolid = luma > 145;
      document.body.dataset.theme = lightSolid ? "frost" : "aurora";
      document.body.dataset.tone = lightSolid ? "light" : "dark";
      document.body.dataset.glass = "false";
      document.body.dataset.nativeBackdrop = "false";
    }
    for (const k of PLUGIN_THEME_VAR_ALLOWLIST) {
      if (typeof vars[k] === "string" && vars[k].trim()) {
        target.setProperty(k, vars[k].trim());
      }
    }
    // Keep --accent-grad synced with custom --accent so active pills/tabs never stay hardcoded blue
    if (vars["--accent"] && !vars["--accent-grad"]) {
      target.setProperty("--accent-grad", vars["--accent"].trim());
    }
  }

  function buildGpdHardwareSig(gpd) {
    if (!gpd) return "";
    return JSON.stringify([
      !!gpd.connected, gpd.l4Mode, gpd.l4Slots, gpd.l4KeyCode, gpd.l4ComboCodes || [],
      gpd.r4Mode, gpd.r4Slots, gpd.r4KeyCode, gpd.r4ComboCodes || [],
      gpd.rumbleLevel, gpd.leftDeadzone, gpd.rightDeadzone
    ]);
  }

  function applySnapshot(snap) {
    state.snapshot = snap;
    syncLanguageDom(snap?.settings?.uiLanguage || "auto", snap?.systemLanguage);
    syncThemeDom(snap?.settings?.uiTheme || "aurora");
    applyPluginThemeOverride(snap?.activePluginTheme || null);
    syncLayoutDom(snap?.settings?.uiLayout || "bento");
    syncConfigFromActiveGame(snap);
    if (snap?.gpdController) {
      const sig = buildGpdHardwareSig(snap.gpdController);
      if (!state.gpdLoaded || (snap.gpdController.connected && sig !== state.lastSyncedGpdSig)) {
        syncGpdDraft(snap.gpdController);
        state.lastSyncedGpdSig = sig;
        if (snap.gpdController.connected) state.gpdLoaded = true;
      }
    }
    updateControllerChip(snap?.connectedControllers || 0);
    patchLiveTelemetryDom(snap?.systemControl);
    if (snap?.hardwareProfile) {
      const el = document.getElementById("deviceTag");
      const subtitle = snap.hardwareProfile.headerSubtitle || `${getDisplayModel()} · ${getShortGpuName()}`;
      if (el) el.textContent = subtitle;
    }
    if (state.isDraggingRange || Date.now() < state.dragCooldownUntil) {
      state.pendingSnapshot = snap;
      return;
    }
    render();
  }

  function updateControllerChip(count) {
    const chip = document.getElementById("controllerChip");
    const label = document.getElementById("controllerLabel");
    if (!chip || !label) return;
    chip.classList.toggle("connected", count > 0);
    label.textContent = count > 0 ? `已连接手柄 (${count})` : "键鼠 / 触摸";
    localizeSubtree(label, { cacheOriginal: true });
  }

  function showToast(message, kind = "info") {
    const stack = document.getElementById("toastStack");
    if (!stack) return;
    if (IS_GAMEBAR) stack.innerHTML = "";
    const el = document.createElement("div");
    el.className = `toast-item ${kind}`;
    el.textContent = tr(message);
    stack.appendChild(el);
    setTimeout(() => el.remove(), 3400);
  }

  // ---------------- Helpers ----------------
  function esc(str) {
    return String(str ?? "")
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  function getRunningGame() {
    const g = state.snapshot?.runningGame;
    return g && g.isCurrentlyRunning ? g : null;
  }

  function getActiveGame() {
    const snap = state.snapshot;
    if (!snap) return null;
    if (snap.activeInspectGame) return snap.activeInspectGame;
    if (snap.runningGame && snap.runningGame.isCurrentlyRunning) return snap.runningGame;
    return (snap.games || [])[0] || null;
  }

  function syncAmbientBackdrop(game) {
    const img = document.getElementById("ambientHeroImg");
    if (!img) return;
    const src = game?.heroBlurImageUrl || game?.heroImageUrl || game?.coverImageUrl || "";
    if (!src) {
      img.classList.add("is-empty");
      img.removeAttribute("src");
      return;
    }
    if (img.getAttribute("src") !== src) {
      img.src = src;
    }
    img.classList.remove("is-empty");
  }

  function getActiveKernelInfo() {
    const slot = state.snapshot?.settings?.activeOptiScalerSlot || "OptiScalerNightly";
    const comps = state.snapshot?.components || [];
    return comps.find((c) => c.slot === slot) || { slot, displayName: slot, installedVersion: "" };
  }

  function isMfgUnlockerInstalled() {
    const comps = state.snapshot?.components || [];
    return comps.some((c) => c.slot === "MfgUnlocker" && c.isInstalled);
  }

  function getMissingComponentsForConfig(cfg) {
    const comps = state.snapshot?.components || [];
    const activeSlot = state.snapshot?.settings?.activeOptiScalerSlot || "OptiScalerNightly";
    const isInstalled = (slot) => comps.some((c) => c.slot === slot && c.isInstalled);

    const hasNightly = isInstalled("OptiScalerNightly");
    const hasStable = isInstalled("OptiScalerStable");
    const hasAnyOpti = hasNightly || hasStable;

    const xeFgMult = Math.min(4, Math.max(2, Number(cfg?.xeFgMultiplier) || 2));
    const xeFgDmfg = !!cfg?.xeFgDynamicMfg;
    const needsMfgUnlocker = cfg?.fgType === "xefg" && (xeFgMult > 2 || xeFgDmfg);

    const items = [];
    const installSlots = [];
    let needsNightlySwitch = false;
    let hasMissingCore = false;

    const addInstall = (slot, severity, name, desc) => {
      items.push({ kind: "install", severity, slot, name, desc });
      if (!installSlots.includes(slot)) installSlots.push(slot);
    };

    if (!hasAnyOpti) {
      hasMissingCore = true;
      const targetCoreSlot = needsMfgUnlocker
        ? "OptiScalerNightly"
        : (activeSlot === "OptiScalerStable" ? "OptiScalerStable" : "OptiScalerNightly");
      addInstall(
        targetCoreSlot,
        "required",
        "OptiScaler 超分内核",
        "新装机需先下载主内核后才能部署 FSR 4 / XeFG"
      );
      if (needsMfgUnlocker && activeSlot === "OptiScalerStable") {
        needsNightlySwitch = true;
      }
    } else if (needsMfgUnlocker && !hasNightly) {
      needsNightlySwitch = true;
      addInstall(
        "OptiScalerNightly",
        "feature",
        "OptiScaler Nightly v10+",
        "XeFG 3X / 4X 多帧与动态多帧 (DMFG) 需安装 Nightly v10+ 主内核"
      );
    } else if (needsMfgUnlocker && activeSlot === "OptiScalerStable") {
      needsNightlySwitch = true;
      items.push({
        kind: "switch_kernel",
        severity: "feature",
        slot: "OptiScalerNightly",
        name: "切换至 Nightly v10+ 内核",
        desc: "XeFG 3X / 4X 多帧与动态多帧 (DMFG) 需使用 Nightly v10+ 主内核"
      });
    }

    if (needsMfgUnlocker && !isInstalled("MfgUnlocker")) {
      addInstall(
        "MfgUnlocker",
        "feature",
        "MFG Unlocker (by dashdogy)",
        "解锁 XeFG 3X / 4X 多帧与动态多帧 (DMFG)"
      );
    }

    if (cfg?.enableOptiPatcher && !isInstalled("OptiPatcher")) {
      addInstall(
        "OptiPatcher",
        "recommended",
        "OptiPatcher",
        "免显卡伪装直接解锁游戏内置 DLSS / DLSS-G 选项"
      );
    }

    if (cfg?.enableFakenvapi && !isInstalled("Fakenvapi")) {
      addInstall(
        "Fakenvapi",
        "recommended",
        "Fakenvapi",
        "提供 AMD Anti-Lag 2 低延迟与 Reflex 桥接"
      );
    }

    return { items, installSlots, needsNightlySwitch, hasMissingCore };
  }

  function renderMissingComponentsCard(cfg, compact = false) {
    const missing = getMissingComponentsForConfig(cfg);
    if (!missing.items.length) return "";

    const installing = !!state.installingMissingComps;
    const isRequired = missing.hasMissingCore;
    const primaryLabel = installing
      ? (compact ? "补齐中..." : "正在补齐安装...")
      : (missing.installSlots.length > 0
        ? (compact ? "一键补齐" : "一键补齐安装")
        : "切换至 Nightly");

    if (compact) {
      const namesLine = missing.items.map((item) => item.name).join(" · ");
      return `
        <div class="comp-missing-card is-qam ${isRequired ? "is-required" : "is-warn"}">
          <div class="comp-missing-head">
            <div class="comp-missing-title-wrap">
              <span class="comp-missing-dot" aria-hidden="true"></span>
              <strong class="comp-missing-title">${isRequired ? "缺少超分主内核，暂无法注入" : `当前方案缺少 ${missing.items.length} 项组件`}</strong>
            </div>
          </div>
          <div class="comp-missing-qam-names">${esc(namesLine)}</div>
          <div class="comp-missing-actions">
            <button id="btnInstallMissingComps" class="btn btn-sm btn-primary" style="flex:1;" data-focusable="true" ${installing || state.busy ? "disabled" : ""}>${primaryLabel}</button>
            <button id="btnQamGoMissingComps" class="btn btn-sm" data-focusable="true">前往安装</button>
          </div>
        </div>
      `;
    }

    return `
      <div class="comp-missing-card ${isRequired ? "is-required" : "is-warn"}">
        <div class="comp-missing-head">
          <div class="comp-missing-title-wrap">
            <span class="comp-missing-dot" aria-hidden="true"></span>
            <strong class="comp-missing-title">${isRequired ? "尚未安装超分主内核，暂无法注入" : `当前方案缺少 ${missing.items.length} 项所需组件`}</strong>
          </div>
          <div class="comp-missing-actions">
            <button id="btnInstallMissingComps" class="btn btn-sm btn-primary" data-focusable="true" ${installing || state.busy ? "disabled" : ""}>${primaryLabel}</button>
            <button id="btnGoMissingComps" class="btn btn-sm" data-focusable="true">前往组件与许可 ▸</button>
          </div>
        </div>
        <div class="comp-missing-list">
          ${missing.items.map((item) => `
            <div class="comp-missing-item">
              <span class="comp-missing-name">${esc(item.name)}</span>
              <span class="comp-missing-desc">${esc(item.desc)}</span>
            </div>
          `).join("")}
        </div>
      </div>
    `;
  }

  async function installMissingComponentsForCurrentConfig() {
    if (state.installingMissingComps || state.busy) return;
    const missing = getMissingComponentsForConfig(state.config);
    if (!missing.items.length) return;

    state.installingMissingComps = true;
    render();
    try {
      for (let i = 0; i < missing.installSlots.length; i += 1) {
        const slot = missing.installSlots[i];
        showToast(`正在下载并安装 ${slot} (${i + 1}/${missing.installSlots.length})...`, "info");
        await rpc("installComponent", { slot });
      }
      if (missing.needsNightlySwitch && state.snapshot?.settings) {
        await rpc("saveSettings", {
          ...state.snapshot.settings,
          activeOptiScalerSlot: "OptiScalerNightly"
        });
      }
      const snap = await rpc("getSnapshot");
      if (snap) applySnapshot(snap);
      showToast(
        missing.installSlots.length > 0 ? "所需超分组件已全部补齐就绪" : "已切换至 OptiScaler Nightly v10+ 内核",
        "success"
      );
    } catch (err) {
      showToast(err?.message || "补齐安装组件失败，请检查下载加速线路后重试", "error");
    } finally {
      state.installingMissingComps = false;
      render();
    }
  }

  function syncSrModeConfig(srMode) {
    state.selectedPresetId = "custom";
    state._userModifiedConfig = true;
    state.config.srMode = srMode;
    switch (srMode) {
      case "native":
        // 关闭超分：保留现有上游缩放器字段，由后端按 srMode=native 处理
        break;
      case "fsr4_int8":
      case "fsr4_int8_lite":
        state.config.dx12Upscaler = "ffx";
        state.config.dx11Upscaler = "ffx_12";
        state.config.vulkanUpscaler = "ffx_12";
        state.config.enableFsr4Int8Hint = true;
        break;
      case "xess":
        state.config.dx12Upscaler = "xess";
        state.config.dx11Upscaler = "xess_12";
        state.config.vulkanUpscaler = "xess_12";
        state.config.enableFsr4Int8Hint = false;
        break;
      case "fsr31":
        state.config.dx12Upscaler = "ffx";
        state.config.dx11Upscaler = "ffx_12";
        state.config.vulkanUpscaler = "ffx_12";
        state.config.enableFsr4Int8Hint = false;
        break;
    }
  }

  function applyPreset(presetId) {
    const preset = (state.snapshot?.presets || []).find((p) => p.id === presetId);
    if (!preset) return;
    state.selectedPresetId = preset.id;
    state._userModifiedConfig = true;
    state.config = { ...state.config, ...preset.config };
    render();
  }

  function svgIcon(kind) {
    switch (kind) {
      case "bolt":
        return `<svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polygon points="13 2 3 14 12 14 11 22 21 10 12 10 13 2"></polygon></svg>`;
      case "play":
        return `<svg viewBox="0 0 24 24" width="13" height="13" fill="currentColor"><polygon points="6 4 20 12 6 20 6 4"></polygon></svg>`;
      case "restart":
        return `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="23 4 23 10 17 10"></polyline><path d="M20.49 15a9 9 0 1 1-2.12-9.36L23 10"></path></svg>`;
      case "undo":
        return `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M3 7v6h6"></path><path d="M21 17a9 9 0 0 0-9-9 9 9 0 0 0-6 2.3L3 13"></path></svg>`;
      case "folder":
        return `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><path d="M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z"></path></svg>`;
      case "doc":
        return `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"></path><polyline points="14 2 14 8 20 8"></polyline><line x1="8" y1="13" x2="16" y2="13"></line><line x1="8" y1="17" x2="13" y2="17"></line></svg>`;
      case "search":
        return `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="11" cy="11" r="7"></circle><line x1="21" y1="21" x2="16.65" y2="16.65"></line></svg>`;
      case "menu":
        return `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="4" width="18" height="16" rx="2"></rect><line x1="7" y1="9" x2="17" y2="9"></line><line x1="7" y1="14" x2="13" y2="14"></line></svg>`;
      case "chevron":
        return `<svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="6 9 12 15 18 9"></polyline></svg>`;
      case "fridge":
        return `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><line x1="12" y1="2" x2="12" y2="22"></line><line x1="2" y1="12" x2="22" y2="12"></line><line x1="4.93" y1="4.93" x2="19.07" y2="19.07"></line><line x1="19.07" y1="4.93" x2="4.93" y2="19.07"></line></svg>`;
      case "osk":
        return `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><rect x="2" y="5" width="20" height="14" rx="2"></rect><line x1="6" y1="9" x2="6.01" y2="9"></line><line x1="10" y1="9" x2="10.01" y2="9"></line><line x1="14" y1="9" x2="14.01" y2="9"></line><line x1="18" y1="9" x2="18.01" y2="9"></line><line x1="8" y1="15" x2="16" y2="15"></line></svg>`;
      case "mouse":
        return `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><rect x="6" y="2" width="12" height="20" rx="6"></rect><line x1="12" y1="6" x2="12" y2="10"></line></svg>`;
      case "shot":
        return `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><path d="M23 19a2 2 0 0 1-2 2H3a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h4l2-3h6l2 3h4a2 2 0 0 1 2 2z"></path><circle cx="12" cy="13" r="4"></circle></svg>`;
      case "switchwin":
        return `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="3" width="11" height="11" rx="2"></rect><path d="M10 17v2a2 2 0 0 0 2 2h7a2 2 0 0 0 2-2v-7a2 2 0 0 0-2-2h-2"></path></svg>`;
      case "desktop":
        return `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><rect x="2" y="3" width="20" height="14" rx="2"></rect><line x1="8" y1="21" x2="16" y2="21"></line><line x1="12" y1="17" x2="12" y2="21"></line></svg>`;
      case "wifi":
        return `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><path d="M5 12.55a11 11 0 0 1 14.08 0"></path><path d="M1.42 9a16 16 0 0 1 21.16 0"></path><path d="M8.53 16.11a6 6 0 0 1 6.95 0"></path><line x1="12" y1="20" x2="12.01" y2="20"></line></svg>`;
      case "closegame":
        return `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="9"></circle><line x1="9" y1="9" x2="15" y2="15"></line><line x1="15" y1="9" x2="9" y2="15"></line></svg>`;
      case "taskmgr":
        return `<svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="4" width="18" height="16" rx="2"></rect><polyline points="6 14 9 14 11 9 13.5 16 15.5 12 18 12"></polyline></svg>`;
      case "customapp":
        return `<svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="3" width="7" height="7" rx="1.5"></rect><rect x="14" y="3" width="7" height="7" rx="1.5"></rect><rect x="3" y="14" width="7" height="7" rx="1.5"></rect><path d="M17.5 14v7M14 17.5h7"></path></svg>`;
      default:
        return "";
    }
  }

  function renderCapabilities(game) {
    const caps = game?.nativeUpscalers || {};
    const tags = [];
    if (caps.hasDlss) tags.push(`<span class="pill-badge blue">DLSS</span>`);
    if (caps.hasDlssG) tags.push(`<span class="pill-badge blue">DLSS-G</span>`);
    if (caps.hasXeSs) tags.push(`<span class="pill-badge">XeSS</span>`);
    if (caps.hasFsr) tags.push(`<span class="pill-badge">FSR</span>`);
    const ac = game?.antiCheat;
    if (ac && ac.riskLevel === "HighRisk") {
      tags.push(`<span class="pill-badge danger">反作弊拦截 · ${esc(ac.detectedSystems?.[0] || "AC")}</span>`);
    } else if (ac && ac.riskLevel === "Warning") {
      tags.push(`<span class="pill-badge warn">存在风控提示</span>`);
    } else {
      tags.push(`<span class="pill-badge">离线可注入</span>`);
    }
    return tags.join("");
  }

  function renderSegmented(attrName, options, currentVal, extraClass = "") {
    return `
      <div class="seg-group ${extraClass}">
        ${options.map((opt) => `
          <button class="seg-btn ${currentVal === opt.value ? "active" : ""}"
                  ${attrName}="${esc(opt.value)}"
                  data-focusable="true">${esc(opt.label)}</button>
        `).join("")}
      </div>
    `;
  }

  // AllyDeck：“由 AllyDeck 管理功耗与风扇”开关（settings.enablePowerAndFanControl，默认关闭）。
  // 关闭时 TDP / 风扇 / 稳帧省电入口隐藏，原位置显示一行说明和“在设置中开启”；打开后恢复 HaloDeck 原有界面。
  function isPowerControlEnabled() {
    return state.snapshot?.powerControlEnabled === true;
  }

  function renderPowerManagedNote(extraClass = "") {
    return `
      <div class="power-managed-note ${extraClass}">
        <span class="power-managed-note-text">功耗与风扇由 Armoury Crate 管理</span>
        <button class="bento-link-pill" data-open-power-control-setting="true" data-focusable="true">在设置中开启 ▸</button>
      </div>
    `;
  }

  function renderPowerControlSwitchRow(compact = false) {
    const on = isPowerControlEnabled();
    const seg = `
      <div class="seg-group compact ${compact ? "full" : ""}">
        <button class="seg-btn ${!on ? "active" : ""}" data-power-owner="armoury" data-focusable="true">Armoury Crate 官方</button>
        <button class="seg-btn ${on ? "active" : ""}" data-power-owner="allydeck" data-focusable="true">AllyDeck 接管</button>
      </div>`;
    if (compact) {
      return `
        <div class="cw-row qam-compact-row gb-power-owner-row">
          <div class="gb-power-owner-head">
            <span class="cw-row-title">功耗与风扇管理</span>
            <span class="cw-row-sub">${on ? "TDP/风扇/睿频由 AllyDeck 接管" : "交给官方程序，AllyDeck 仅读数"}</span>
          </div>
          ${seg}
        </div>
      `;
    }
    return `
      <div class="cw-row" style="min-height:46px;padding:9px 12px;">
        <div class="cw-row-copy">
          <span class="cw-row-title">功耗与风扇管理</span>
          <span class="cw-row-sub">${on
            ? "已由 AllyDeck 接管：TDP、风扇、CPU 睿频、稳帧省电由 AllyDeck 调节，可能与 Armoury Crate 冲突"
            : "当前由 Armoury Crate 官方管理：AllyDeck 隐藏功耗/风扇/睿频调节，仅显示实时读数"}</span>
        </div>
        ${seg}
      </div>
    `;
  }

  function renderSwitch(id, checked) {
    return `
      <button id="${id}" class="cw-switch ${checked ? "on" : ""}" role="switch" aria-checked="${checked}" data-focusable="true">
        <span class="cw-switch-thumb"></span>
      </button>
    `;
  }

  function renderStepSlider({ idPrefix, value, min = 0, displayText = null, disabled = false, muted = false, muteBtnId = null, iconHtml = "" }) {
    const pct = Math.max(min, Math.min(100, Number(value) || 0));
    const text = displayText || (muted ? "静音" : `${pct}%`);
    return `
      <div class="step-slider cc-slider-wrap">
        <button id="${idPrefix}Dec" class="step-btn cc-step-btn" data-focusable="true" ${disabled ? "disabled" : ""} aria-label="减小">−</button>
        <div class="step-track cc-track" data-slider-track="${esc(idPrefix)}">
          <div id="${idPrefix}Fill" class="step-fill cc-fill" style="width:${muted ? 0 : pct}%;"></div>
          ${iconHtml ? `<span class="cc-track-icon" aria-hidden="true">${iconHtml}</span>` : ""}
          <span id="${idPrefix}Val" class="step-val cc-val">${esc(text)}</span>
          <input id="${idPrefix}Range" class="step-range-input" type="range" min="${min}" max="100" step="1" value="${pct}" ${disabled ? "disabled" : ""} aria-label="${esc(idPrefix)}" />
        </div>
        <button id="${idPrefix}Inc" class="step-btn cc-step-btn" data-focusable="true" ${disabled ? "disabled" : ""} aria-label="增大">+</button>
        ${muteBtnId ? `<button id="${muteBtnId}" class="step-btn cc-mute-btn ${muted ? "active" : ""}" data-focusable="true" title="静音切换">${muted ? "静音" : "🔊"}</button>` : ""}
      </div>
    `;
  }

  function renderKeycaps(items) {
    if (!items || !items.length) return `<span class="keycap-pill">未设置</span>`;
    return `<div class="keycap-combo">${items.map((k) => `<span class="keycap-pill">${esc(k)}</span>`).join(`<span class="keycap-plus">+</span>`)}</div>`;
  }

  // ---------------- Console View 1: Quick Control Center (Bento Tile Mode vs Desktop Cockpit Mode) ----------------
  function renderHandheldView() {
    const snap = state.snapshot || {};
    const sys = snap.systemControl || {};
    const hw = sys.hardwareService || {};
    const settings = snap.settings || {};
    const frozen = snap.frozenGames || [];
    const active = getRunningGame();
    const layoutMode = settings.uiLayout === "cockpit" ? "cockpit" : "bento";
    const powerCtl = isPowerControlEnabled();
    const hwSplWatts = hw.hwStapmLimitWatts != null ? Math.round(hw.hwStapmLimitWatts) : 0;

    const curTdp = settings.currentTdpWatts || 40;
    const customPresets = (settings.customTdpPresets && settings.customTdpPresets.length)
      ? settings.customTdpPresets
      : [10, 15, 20, 25, 30, 45, 60];
    const flatLock = !!settings.flatPowerLock;
    const tdpFillPct = Math.max(0, Math.min(100, ((curTdp - 8) / (120 - 8)) * 100));

    const fanMode = normalizeFanModeUi(settings.fanMode);
    const manualFanPct = settings.manualFanPercent || 55;

    const hzOptions = buildRefreshOptions(sys);
    const activeRefreshVal = sys.isDynamicRefreshRate ? "drr" : String(sys.refreshRateHz || 120);
    const resOptions = (sys.supportedResolutions && sys.supportedResolutions.length)
      ? sys.supportedResolutions.slice(0, 3).map((r) => ({ value: r, label: formatResShort(r) }))
      : [{ value: "1920x1080", label: "1080p" }, { value: "1600x900", label: "900p" }, { value: "1280x720", label: "720p" }];
    const curRes = `${sys.screenWidth || 1920}x${sys.screenHeight || 1080}`;

    const pfUi = computePowerFlowUi(sys, curTdp);
    const osdLevel = settings.overlayLevel ?? 0;
    const osdPos = settings.overlayPosition || "top-center";
    const osdPosLabel = osdPos === "top-left" ? "左上" : osdPos === "top-right" ? "右上" : "顶中";
    const rtssLimit = sys.rtssInstalled ? (sys.rtssFpsLimit ?? settings.rtssFpsLimit ?? 0) : (settings.rtssFpsLimit ?? 0);
    const rtssInstalled = !!sys.rtssInstalled;
    const customApps = Array.isArray(settings.customQuickActions) ? settings.customQuickActions : [];

    const perGameProfiles = settings.perGameProfiles || {};
    const gamePerf = active ? (perGameProfiles[active.id] || {
      gameId: active.id,
      gameName: active.title,
      enabled: false,
      tdpWatts: curTdp,
      refreshRateHz: 0,
      cpuMaxFreqMhz: 0
    }) : null;

    const daemonVer = hw.daemonVersion || 0;
    const hwDriverMissing = hw.serviceRunning && !hw.smuReady;
    const showSvcAlert = !hw.serviceRunning || hwDriverMissing || daemonVer < 5;
    const svcAlertText = !hw.serviceRunning
      ? (powerCtl ? "当前普通用户态运行（开启硬件服务可免 UAC 直控 8–120W 功耗与双风扇）" : "当前普通用户态运行（开启硬件服务可读取 APU 功耗与风扇转速）")
      : hwDriverMissing
        ? (hw.lastError || "PawnIO 内核驱动未就绪，请先安装或启动官方 PawnIO 驱动后重试")
        : (powerCtl ? "检测到新版 PawnIO 硬件协议 v5（支持休眠唤醒自动锁功耗），点击右侧可热升级" : "检测到新版 PawnIO 硬件协议 v5，点击右侧可热升级");
    const svcAlertHtml = !showSvcAlert ? "" : `
      <div class="bento-svc-strip">
        <span>${esc(svcAlertText)}</span>
        <div style="display:flex;gap:6px;flex-shrink:0;">
          ${hwDriverMissing ? `<button id="btnOpenPawnIo" class="btn btn-sm" data-focusable="true">下载 PawnIO</button>` : ""}
          <button id="btnInstallHwSvc" class="btn btn-sm btn-primary" data-focusable="true">${!hw.serviceRunning ? (powerCtl ? "一键启用直控" : "启用硬件读数") : (hwDriverMissing ? "重试启动驱动" : "热升级 v5")}</button>
        </div>
      </div>
    `;

    const hp = getHwProfile();
    const shortGpu = getShortGpuName();
    const biosAutoFan = isBiosAutoFanMode(hw);
    const dmiBoard = hp.dmiBoard || "";
    const biosFanNoteText = dmiBoard
      ? `当前主板（${dmiBoard}）已安全保持 BIOS 自动温控，可复制诊断提交适配`
      : "当前主板已安全保持 BIOS 自动温控，可复制诊断提交适配";
    const pwmPctNow = hw.appliedFanPwm > 0 ? Math.round((hw.appliedFanPwm / 244) * 100) : 0;
    const fanBadgeText = hw.ecReady && hw.fanRpm > 0
      ? `${hw.fanRpm} RPM`
      : (biosAutoFan ? "BIOS 自动温控" : (hw.serviceRunning ? "SMU 就绪" : "待授权"));
    const boostMode = sys.cpuBoostMode || "off";
    const boostBadgeText = boostMode === "off" ? "已关睿频" : (boostMode === "efficient" ? "智能平衡" : "积极满血");
    const savedProfileCount = Object.values(perGameProfiles).filter((p) => p && p.enabled).length;

    const sunSvg = `<svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="2"><circle cx="12" cy="12" r="4"></circle><path d="M12 2v2M12 20v2M4.93 4.93l1.41 1.41M17.66 17.66l1.41 1.41M2 12h2M20 12h2M6.34 17.66l-1.41 1.41M19.07 4.93l-1.41 1.41"></path></svg>`;
    const volSvg = `<svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="2"><polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"></polygon><path d="M15.54 8.46a5 5 0 0 1 0 7.07"></path></svg>`;

    if (layoutMode === "cockpit") {
      const fanCurves = (settings.fanCurves && settings.fanCurves.length) ? settings.fanCurves : getDefaultFanCurves();
      const activeCurve = getActiveFanCurve(settings);
      const maxTemp = Math.max(sys.gpuTempC || 0, sys.cpuTempC || 0);
      const curTempEval = maxTemp > 0 ? maxTemp : 42;
      const curveEvalPct = evaluateFanCurvePct(curTempEval, activeCurve.points);
      const vramUsedGb = ((sys.vramUsedMb || 0) / 1024).toFixed(1);
      const vramTotalGb = sys.vramTotalMb > 0 ? (sys.vramTotalMb / 1024).toFixed(0) : "16";
      const apuBarPct = Math.max(5, Math.min(100, ((sys.apuPowerWatts || 0) / Math.max(15, powerCtl ? curTdp : (hwSplWatts || 30))) * 100));
      const sysBarPct = Math.max(6, Math.min(100, ((pfUi.sysDrawNow || 0) / 110) * 100));
      const gpuBarPct = Math.max(5, Math.min(100, sys.gpuUsagePercent || 0));
      const tempBarPct = Math.max(8, Math.min(100, ((maxTemp || 35) / 95) * 100));
      const fanBarPct = Math.max(8, pwmPctNow > 0 ? pwmPctNow : (hw.fanRpm > 0 ? Math.min(100, Math.round((hw.fanRpm / 5200) * 100)) : 18));
      const inj = active?.injection;

      return `
        <div class="cockpit-home-shell">
          ${svcAlertHtml}
          <div class="cockpit-telemetry-ribbon">
            <div class="ck-cell">
              <div class="ck-cell-top">
                <span class="ck-label">实时帧率</span>
                <span id="ckFpsSub" class="ck-mini-sub">${sys.frameTimeMs > 0 ? `${sys.frameTimeMs.toFixed(1)} ms` : "DX12/VK 就绪"}</span>
              </div>
              <strong id="ckFps" class="ck-val accent-blue">${sys.currentFps > 0 ? `${sys.currentFps} FPS` : "待机"}</strong>
              <div class="ck-meter"><div class="ck-meter-fill blue" style="width:${sys.currentFps > 0 ? Math.min(100, Math.round((sys.currentFps / 120) * 100)) : 12}%;"></div></div>
            </div>

            <div class="ck-cell">
              <div class="ck-cell-top">
                <span class="ck-label">APU 封装功耗</span>
                <span class="ck-mini-sub">${powerCtl ? `上限 ${curTdp}W` : (hwSplWatts > 0 ? `SPL ${hwSplWatts}W` : "Armoury Crate")}</span>
              </div>
              <strong id="pfApuVal" class="ck-val">${esc(pfUi.apuPowerText || "-- W")}</strong>
              <div class="ck-meter"><div id="ckApuBar" class="ck-meter-fill teal" style="width:${apuBarPct.toFixed(0)}%;"></div></div>
            </div>

            <div class="ck-cell">
              <div class="ck-cell-top">
                <span class="ck-label">整机功耗</span>
                <span id="pfEtaVal" class="ck-mini-sub accent-teal">${esc(pfUi.etaVal)}</span>
              </div>
              <strong id="pfSysVal" class="ck-val">${esc(pfUi.sysVal)}</strong>
              <span id="pfBatVal" style="display:none;">${esc(pfUi.batVal)}</span>
              <span id="pfModeBadge" class="hh-card-badge ${pfUi.modeClass}" style="display:none;">${esc(pfUi.modeText)}</span>
              <div class="ck-meter"><div class="ck-meter-fill teal" style="width:${sysBarPct.toFixed(0)}%;"></div></div>
            </div>

            <div class="ck-cell">
              <div class="ck-cell-top">
                <span class="ck-label">${esc(shortGpu)} 核显频率</span>
                <span id="ckVramSub" class="ck-mini-sub">显存 ${vramUsedGb}/${vramTotalGb}G</span>
              </div>
              <strong id="ckGpuClk" class="ck-val">${sys.gpuUsagePercent || 0}% · ${sys.gfxClockMhz || 0}MHz</strong>
              <div class="ck-meter"><div id="ckGpuBar" class="ck-meter-fill blue" style="width:${gpuBarPct}%;"></div></div>
            </div>

            <div class="ck-cell">
              <div class="ck-cell-top">
                <span class="ck-label">核心温度 / CPU</span>
                <span id="ckCpuSub" class="ck-mini-sub">CPU ${sys.cpuUsagePercent || 0}%</span>
              </div>
              <strong id="ckTemp" class="ck-val">C ${sys.cpuTempC || "--"}° · G ${sys.gpuTempC || "--"}°</strong>
              <div class="ck-meter"><div id="ckTempBar" class="ck-meter-fill amber" style="width:${tempBarPct.toFixed(0)}%;"></div></div>
            </div>

            <div class="ck-cell">
              <div class="ck-cell-top">
                <span class="ck-label">双风扇转速</span>
                <span class="ck-mini-sub">${esc(biosAutoFan ? "BIOS 自动温控" : formatFanModeLabel(settings.fanMode))}</span>
              </div>
              <strong id="fanRpmBadge" class="ck-val">${hw.ecReady && hw.fanRpm > 0 ? `${hw.fanRpm} RPM` : fanBadgeText}</strong>
              <div class="ck-meter"><div id="ckFanBar" class="ck-meter-fill teal" style="width:${fanBarPct}%;"></div></div>
            </div>
          </div>

          <div class="cockpit-matrix-3">
            <!-- Col 1: Power Engine, CPU Boost & Live 60s Power/Temp Sparkline -->
            <section class="hh-card ck-panel">
              <div class="hh-card-head" style="margin-bottom:0;">
                <span class="hh-card-title">功耗与睿频</span>
                <span id="consoleTdpBadge" class="hh-card-badge live">${hw.hwStapmLimitWatts != null ? `PM实读 ${hw.hwStapmLimitWatts.toFixed(0)}W` : (powerCtl ? `目标 ${curTdp}W` : "Armoury Crate")}</span>
              </div>

${powerCtl ? `
              <div class="tdp-chip-grid compact">
                ${customPresets.map((w) => `
                  <button class="tdp-chip-btn ${curTdp === w ? "active" : ""}" data-tdp-watt="${w}" data-focusable="true">${w}W</button>
                `).join("")}
              </div>

              <div class="ck-tdp-bar">
                <button id="btnTdpDec" class="step-btn ck-step-h" data-focusable="true">−1W</button>
                <div class="bento-tdp-track-wrap ck-tdp-track">
                  <div id="tdpTrackFill" class="bento-tdp-track-fill" style="width:${tdpFillPct.toFixed(1)}%;"></div>
                  <span class="bento-tdp-track-hint">滑动直调 8–120W</span>
                  <input id="tdpRangeInput" class="bento-tdp-range-overlay" type="range" min="8" max="120" step="1" value="${curTdp}" aria-label="目标 TDP 滑块" />
                </div>
                <input id="tdpNumberInput" class="num-mini-input ck-num-h" type="number" min="8" max="120" value="${curTdp}" aria-label="目标瓦数" />
                <button id="btnTdpInc" class="step-btn ck-step-h" data-focusable="true">+1W</button>
              </div>
` : renderPowerManagedNote("ck-note")}

${powerCtl ? `
              <div class="ck-group-box">
                <div class="ck-group-row">
                  <span class="ck-seg-label">CPU 睿频模式</span>
                  ${renderSegmented("data-cpu-boost", [
                    { value: "off", label: "关睿频" },
                    { value: "efficient", label: "平衡" },
                    { value: "aggressive", label: "满血" }
                  ], boostMode, "compact")}
                </div>
                <div class="ck-group-row">
                  <div>
                    <span class="ck-seg-label">插拔电自动切功耗</span>
                    <button id="btnEditPowerLinkage" class="ck-muted link-inline-btn" style="margin-left:5px;" data-focusable="true" title="点击前往设置调整离电与插电两档瓦数">电池 ${settings.batteryTdpWatts || 25}W / 插电 ${settings.acTdpWatts || 55}W ▸</button>
                  </div>
                  ${renderSwitch("swPowerLinkage", !!settings.powerLinkageEnabled)}
                </div>
                <div class="ck-group-row">
                  <div>
                    <span class="ck-seg-label">稳态功耗锁</span>
                    <span class="ck-muted" style="margin-left:5px;">SPL = sPPT = fPPT</span>
                  </div>
                  ${renderSwitch("swFlatLock", flatLock)}
                </div>
              </div>
` : ""}

              <div class="ck-chart-widget">
                <div class="ck-widget-head">
                  <span>60s APU 功耗与核心温度趋势</span>
                  <span id="pmReadbackLine" class="ck-muted">${hw.hwStapmLimitWatts != null ? `SPL ${hw.hwStapmLimitWatts.toFixed(0)}W · fPPT ${(hw.hwFastLimitWatts ?? curTdp).toFixed(0)}W` : (powerCtl ? `目标 ${curTdp}W` : "SPL --")}</span>
                </div>
                <div id="ckChartPowerTemp" class="ck-spark-wrap">
                  ${buildSvgChart(sys.apuWattsHistory || [], sys.tempHistory || [], 100, 95, "#2dd4bf", "#fbbf24", "APU W", "Temp °C")}
                </div>
              </div>
            </section>

            <!-- Col 2: Display, Audio, OSD & Live Dual-Fan Curve Preview -->
            <section class="hh-card ck-panel">
              <div class="hh-card-head" style="margin-bottom:0;">
                <span class="hh-card-title">${powerCtl ? "显示、音量与风扇" : "显示与音量"}</span>
                <span id="dispRefreshSub" class="ck-muted">${esc(formatRefreshTag(sys))}</span>
              </div>

              <div class="ck-group-box">
                <div class="ck-group-row">
                  <span class="ck-seg-label">刷新率</span>
                  ${renderSegmented("data-refresh-hz", hzOptions, activeRefreshVal, "compact")}
                </div>
                <div class="ck-group-row">
                  <span class="ck-seg-label">分辨率</span>
                  ${renderSegmented("data-res-mode", resOptions, curRes, "compact")}
                </div>
                <div class="ck-group-row">
                  <div style="display:flex;align-items:center;gap:5px;">
                    <span class="ck-seg-label">悬浮窗</span>
                    <button id="btnCycleOsdPos" class="bento-link-pill" data-focusable="true">${osdPosLabel} ▸</button>
                  </div>
                  <div class="seg-group compact">
                    ${[
                      { v: 0, label: "关闭" },
                      { v: 1, label: "极简" },
                      { v: 2, label: "紧凑" },
                      { v: 3, label: "详细" },
                      { v: 4, label: "图表" }
                    ].map((o) => `
                      <button class="seg-btn ${osdLevel === o.v ? "active" : ""}" data-osd-level="${o.v}" data-focusable="true">${o.label}</button>
                    `).join("")}
                  </div>
                </div>
                <div class="ck-group-row">
                  <div style="display:flex;align-items:center;gap:5px;">
                    <span class="ck-seg-label">RTSS 锁帧</span>
                    ${!rtssInstalled
                      ? `<button class="bento-link-pill" data-rtss-install="true" data-focusable="true">装 RTSS</button>`
                      : (rtssLimit > 0 ? `<button class="hh-card-badge live rtss-badge-btn" data-rtss-custom="true" data-focusable="true" title="点击自定义帧率上限">${rtssLimit} FPS</button>` : "")}
                  </div>
                  <div class="seg-group compact">
                    ${[0, 40, 60, 90, 116].map((v) => `
                      <button class="seg-btn ${rtssLimit === v ? "active" : ""}" data-rtss-limit="${v}" data-focusable="true">${v === 0 ? "不限" : v}</button>
                    `).join("")}
                    ${(() => {
                      const isCustom = rtssLimit > 0 && ![40, 60, 90, 116].includes(rtssLimit);
                      return `<button class="seg-btn ${isCustom ? "active" : ""}" data-rtss-custom="true" data-focusable="true" title="自定义任意锁帧上限 (15-300)">${isCustom ? `${rtssLimit}✎` : "自定义"}</button>`;
                    })()}
                  </div>
                </div>
              </div>

              <div class="ck-sliders-pair">
                ${renderStepSlider({
                  idPrefix: "bright",
                  value: sys.brightnessPercent ?? 70,
                  min: 5,
                  displayText: sys.brightnessSupported ? `亮度 ${sys.brightnessPercent}%` : "外接屏",
                  disabled: !sys.brightnessSupported,
                  iconHtml: sunSvg
                })}
                ${renderStepSlider({
                  idPrefix: "vol",
                  value: sys.volumePercent ?? 50,
                  min: 0,
                  muted: !!sys.isMuted,
                  muteBtnId: "btnToggleMute",
                  iconHtml: volSvg
                })}
              </div>

${powerCtl ? `
              <div class="ck-fan-widget">
                <div class="ck-widget-head">
                  <div style="display:flex;align-items:center;gap:6px;">
                    <span>风扇控制</span>
                    <span class="hh-card-badge ${biosAutoFan ? "" : "live"}">${biosAutoFan ? "BIOS 自动温控" : `${curTempEval}°C → ${fanMode === "manual" ? `${manualFanPct}%` : `${curveEvalPct}%`}`}</span>
                  </div>
                  <div class="seg-group compact">
                    ${[
                      { value: "auto", label: "自动静音" },
                      { value: "curve", label: "温控曲线" },
                      { value: "manual", label: "手动定速" }
                    ].map((opt) => {
                      const activeOpt = biosAutoFan ? opt.value === "auto" : fanMode === opt.value;
                      const softDis = biosAutoFan && opt.value !== "auto";
                      return `
                        <button class="seg-btn ${activeOpt ? "active" : ""} ${softDis ? "is-soft-disabled" : ""}" data-fan-mode="${opt.value}" data-focusable="true">${opt.label}</button>
                      `;
                    }).join("")}
                  </div>
                </div>

                ${biosAutoFan ? `
                  <div class="bios-fan-note">${esc(biosFanNoteText)}</div>
                ` : (fanMode === "manual" ? `
                  <div class="ck-fan-manual-body">
                    <div style="display:flex;align-items:center;gap:6px;">
                      <button id="btnFanPctDec" class="step-btn" data-focusable="true">−5%</button>
                      <input id="fanManualRange" class="hh-range" type="range" min="20" max="100" step="1" value="${manualFanPct}" style="flex:1;" />
                      <strong id="fanManualVal" style="min-width:36px;text-align:right;">${manualFanPct}%</strong>
                      <button id="btnFanPctInc" class="step-btn" data-focusable="true">+5%</button>
                    </div>
                    <div style="display:grid;grid-template-columns:repeat(6,1fr);gap:5px;">
                      ${[30, 45, 60, 75, 90, 100].map((p) => `
                        <button class="pill-btn small ${manualFanPct === p ? "active" : ""}" data-fan-quick-pct="${p}" data-focusable="true">${p}%</button>
                      `).join("")}
                    </div>
                  </div>
                ` : `
                  <div class="ck-fan-curve-body">
                    <div class="ck-curve-pills">
                      ${fanCurves.map((c) => `
                        <button class="bento-link-pill ${activeCurve.id === c.id ? "is-sel" : ""}" data-select-fan-curve="${esc(c.id)}" data-focusable="true">${esc(c.name.split(" ")[0])}</button>
                      `).join("")}
                    </div>
                    <div class="ck-fan-svg-wrap">
                      ${renderFanCurveSvg(activeCurve, curTempEval, curveEvalPct)}
                    </div>
                  </div>
                `)}
              </div>
` : ""}
            </section>

            <!-- Col 3: Running Game Status & 2x4 Quick Actions -->
            <section class="hh-card ck-panel">
              <div class="hh-card-head" style="margin-bottom:0;">
                <span class="hh-card-title">游戏与快捷操作</span>
                <span class="hh-card-badge ${active ? "live" : ""}">${active ? "游戏运行中" : "桌面待命"}</span>
              </div>

              ${active && gamePerf ? `
                <div class="ck-game-hero-box">
                  <div class="ck-game-hero-top">
                    ${active.coverImageUrl
                      ? `<img class="ck-game-poster" src="${esc(active.coverImageUrl)}" alt="" onerror="this.style.display='none'" />`
                      : `<div class="ck-game-poster placeholder">🎮</div>`}
                    <div class="ck-game-hero-meta">
                      <strong class="ck-game-title">${esc(active.title)}</strong>
                      <span class="ck-muted">${inj?.isInjected ? `已注入 ${formatConfigSummary(inj.appliedConfig || state.config, true)}` : `${active.platform} · 原生未注入`}</span>
                    </div>
                    <div style="display:flex;align-items:center;gap:5px;flex-shrink:0;">
                      <button id="btnHomeGoOpti" class="pill-btn small active" data-focusable="true">超分 ▸</button>
                      ${renderSwitch("swGamePerfEnabled", !!gamePerf.enabled)}
                    </div>
                  </div>
                  <div class="ck-game-hero-ctrl">
                    ${powerCtl ? `
                    <div class="bento-inline-stepper">
                      <button id="btnGamePerfTdpDec" class="step-btn" data-focusable="true">−</button>
                      <span>${gamePerf.tdpWatts || curTdp}W</span>
                      <button id="btnGamePerfTdpInc" class="step-btn" data-focusable="true">+</button>
                    </div>
                    ` : ""}
                    ${renderSegmented("data-game-perf-hz", [
                      { value: "0", label: "跟随全局" },
                      { value: "60", label: "60Hz" },
                      { value: "120", label: "120Hz" },
                      { value: "-1", label: "动态" }
                    ], String(gamePerf.refreshRateHz || 0), "compact")}
                  </div>
                </div>
              ` : `
                <div class="ck-game-hero-box" style="justify-content:center;gap:6px;">
                  <div style="display:flex;align-items:center;justify-content:space-between;gap:8px;">
                    <div>
                      <strong style="font-size:13px;">当前处于桌面待命状态</strong>
                      <span class="ck-muted" style="display:block;margin-top:2px;">启动游戏后可在此绑定独立功耗与刷新率${savedProfileCount > 0 ? `（已保存 ${savedProfileCount} 款专属方案）` : ""}</span>
                    </div>
                    <button id="btnHomeGoOpti" class="pill-btn small active" data-focusable="true">游戏与超分 ▸</button>
                  </div>
                </div>
              `}

              <div class="ck-tools-widget">
                <div class="ck-widget-head">
                  <span>掌机快捷操作</span>
                  <button class="bento-link-pill" data-open-custom-apps="true" data-focusable="true">自定义程序 (${customApps.length}/4) ⚙</button>
                </div>
                <div class="ck-tools-grid-4">
                  <button class="toolbox-tile compact ${frozen.length > 0 ? "active" : ""}" data-toolbox="toggle_fridge" data-focusable="true">${svgIcon("fridge")}<span>${frozen.length > 0 ? `解冻(${frozen.length})` : "游戏冰箱"}</span></button>
                  <button class="toolbox-tile compact" data-toolbox="osk" data-focusable="true">${svgIcon("osk")}<span>屏幕键盘</span></button>
                  <button class="toolbox-tile compact" data-toolbox="screenshot" data-focusable="true">${svgIcon("shot")}<span>区域截屏</span></button>
                  <button id="btnToolboxMouse" class="toolbox-tile compact ${settings.gamepadMouseModeEnabled ? "active" : ""}" data-focusable="true">${svgIcon("mouse")}<span>手柄鼠标</span></button>
                  <button class="toolbox-tile compact" data-toolbox="taskmgr" data-focusable="true">${svgIcon("taskmgr")}<span>任务管理</span></button>
                  <button class="toolbox-tile compact" data-toolbox="task_view" data-focusable="true">${svgIcon("switchwin")}<span>切换窗口</span></button>
                  <button class="toolbox-tile compact" data-toolbox="show_desktop" data-focusable="true">${svgIcon("desktop")}<span>返回桌面</span></button>
                  <button id="btnToggleOfflineWifi" class="toolbox-tile compact ${sys.wifiRadioOff ? "active" : ""}" data-focusable="true" ${sys.wifiRadioSupported === false ? "disabled" : ""}>${svgIcon("wifi")}<span>${sys.wifiRadioOff ? "开 Wi-Fi" : "关 Wi-Fi"}</span></button>
                  <button id="btnKillGame" class="toolbox-tile compact ${state.killArmed ? "armed" : ""}" data-focusable="true">${svgIcon("closegame")}<span>${state.killArmed ? "确认关闭" : "关闭游戏"}</span></button>
                  ${customApps.length > 0
                    ? `<button class="toolbox-tile compact custom-app-tile" data-custom-app="${esc(customApps[0].id)}" data-focusable="true" title="${esc(customApps[0].path)}">${svgIcon("customapp")}<span>${esc(customApps[0].name)}</span></button>`
                    : `<button class="toolbox-tile compact" data-open-custom-apps="true" data-focusable="true">${svgIcon("customapp")}<span>自定义</span></button>`}
                </div>
                ${customApps.length > 1 ? `
                  <div class="custom-apps-strip">
                    ${customApps.slice(1).map((a) => `
                      <button class="custom-app-chip" data-custom-app="${esc(a.id)}" data-focusable="true" title="${esc(a.path)}">${svgIcon("customapp")}<span>${esc(a.name)}</span></button>
                    `).join("")}
                  </div>
                ` : ""}
              </div>
            </section>
          </div>
        </div>
      `;
    }

    // Default Layout: Handheld Bento Tile Deck
    return `
      <div class="bento-home-shell">
        ${svcAlertHtml}

        <div class="bento-balanced-grid">
          <!-- Left Column: Power Deck + Dedicated Running Game Card -->
          <div class="bento-col-left">
            <section class="hh-card bento-power-card">
              <div class="bento-power-top">
                <div class="bento-tdp-hero">
                  <span class="bento-eyebrow">${powerCtl ? "TDP 目标封装功耗" : "当前功耗上限"}</span>
                  <div class="bento-tdp-hero-line">
                    <strong id="bentoTdpHeroVal" class="bento-big-watts">${powerCtl ? curTdp : (hwSplWatts > 0 ? hwSplWatts : "--")}</strong>
                    <span class="bento-big-unit">W</span>
                    <span id="consoleTdpBadge" class="hh-card-badge live">${powerCtl ? esc(resolveTdpSceneLabel(curTdp)) : "Armoury Crate"}</span>
                  </div>
                </div>

                <div class="bento-live-metrics">
                  <div class="bento-metric">
                    <span class="bento-metric-label">APU 实测</span>
                    <strong id="pfApuVal" class="bento-metric-val">${esc(pfUi.apuPowerText || "-- W")}</strong>
                  </div>
                  <div class="bento-metric">
                    <span class="bento-metric-label">整机功耗</span>
                    <strong id="pfSysVal" class="bento-metric-val">${esc(pfUi.sysVal)}</strong>
                  </div>
                  <div class="bento-metric">
                    <span class="bento-metric-label">供电状态</span>
                    <strong id="pfEtaVal" class="bento-metric-val accent-teal">${esc(pfUi.etaVal)}</strong>
                    <span id="pfBatVal" style="display:none;">${esc(pfUi.batVal)}</span>
                    <span id="pfModeBadge" class="hh-card-badge ${pfUi.modeClass}" style="display:none;">${esc(pfUi.modeText)}</span>
                  </div>
                </div>
              </div>

${powerCtl ? `
              <div class="bento-watt-row">
                ${customPresets.map((w) => `
                  <button class="bento-watt-chip tdp-chip-btn ${curTdp === w ? "active" : ""}" data-tdp-watt="${w}" data-focusable="true">${w}W</button>
                `).join("")}
              </div>

              <div class="bento-tdp-slider-bar">
                <button id="btnTdpDec" class="step-btn bento-step-lg" data-focusable="true" title="降低 1W">−1W</button>
                <div class="bento-tdp-track-wrap">
                  <div id="tdpTrackFill" class="bento-tdp-track-fill" style="width:${tdpFillPct.toFixed(1)}%;"></div>
                  <span class="bento-tdp-track-hint">滑动调节功耗 (8–120W)</span>
                  <input id="tdpRangeInput" class="bento-tdp-range-overlay" type="range" min="8" max="120" step="1" value="${curTdp}" aria-label="目标 TDP 滑块" />
                </div>
                <button id="btnTdpInc" class="step-btn bento-step-lg" data-focusable="true" title="提高 1W">+1W</button>
              </div>

              <div class="bento-power-subbar">
                <div class="bento-subbar-item">
                  <button id="btnEditPowerLinkage" class="bento-subbar-label link-inline-btn" data-focusable="true" title="点击前往设置修改离电与插电两档固定瓦数">插拔电自动切 (${settings.batteryTdpWatts || 25}W/${settings.acTdpWatts || 55}W) ▸</button>
                  ${renderSwitch("swPowerLinkage", !!settings.powerLinkageEnabled)}
                </div>
                <div class="bento-subbar-divider"></div>
                <div class="bento-subbar-item">
                  <span class="bento-subbar-label" title="锁定 SPL = sPPT = fPPT">稳态功耗锁</span>
                  ${renderSwitch("swFlatLock", flatLock)}
                </div>
              </div>
` : renderPowerManagedNote("bento-note")}

              <div class="bento-telemetry-strip">
                <div class="bento-tele-cell">
                  <span class="bento-tele-label">实时帧率</span>
                  <strong id="bentoLiveFps" class="bento-tele-val accent-blue">${sys.currentFps > 0 ? `${sys.currentFps} FPS` : "桌面待命"}</strong>
                </div>
                <div class="bento-tele-cell">
                  <span class="bento-tele-label">核心温度</span>
                  <strong id="bentoLiveTemp" class="bento-tele-val">C ${sys.cpuTempC || "--"}° · G ${sys.gpuTempC || "--"}°</strong>
                </div>
                <div class="bento-tele-cell">
                  <span class="bento-tele-label">${esc(shortGpu)} 核显</span>
                  <strong id="bentoLiveGpu" class="bento-tele-val">${sys.gpuUsagePercent || 0}% · ${sys.gfxClockMhz || 0}MHz</strong>
                </div>
                <div class="bento-tele-cell">
                  <span class="bento-tele-label">双风扇转速</span>
                  <strong id="bentoLiveFan" class="bento-tele-val">${hw.ecReady && hw.fanRpm > 0 ? `${hw.fanRpm} RPM` : (biosAutoFan ? "BIOS 自动温控" : (hw.serviceRunning ? "自动温控" : "待授权"))}</strong>
                </div>
              </div>
            </section>

            <section class="hh-card bento-game-card ${active && gamePerf ? "" : "bento-quicklaunch-card"}">
              ${active && gamePerf ? `
                <div class="bento-game-card-top">
                  ${active.coverImageUrl
                    ? `<img class="bento-game-poster" src="${esc(active.coverImageUrl)}" alt="" onerror="this.style.display='none'" />`
                    : `<div class="bento-game-poster placeholder">🎮</div>`}
                  <div class="bento-game-meta">
                    <div class="bento-game-title-row">
                      <strong class="bento-game-fulltitle">${esc(active.title)}</strong>
                      <span class="hh-card-badge live">正在运行</span>
                    </div>
                    <span class="bento-game-desc">${active.injection?.isInjected
                      ? `已启用超分：${formatConfigSummary(active.injection.appliedConfig || state.config, true)}`
                      : `${active.platform} · ${active.engine || "原生渲染"}`}</span>
                    <span class="bento-game-desc">${gamePerf.enabled
                      ? `专属硬件档已开启（${powerCtl ? `${gamePerf.tdpWatts}W` : ""}${gamePerf.refreshRateHz === -1 ? " · 动态刷新率" : (gamePerf.refreshRateHz > 0 ? ` · ${gamePerf.refreshRateHz}Hz` : "")}），退出自动恢复全局`
                      : "开启右侧开关或调整瓦数，即可自动保存当前游戏专属性能档"}</span>
                  </div>
                  <div class="bento-game-top-actions">
                    <button id="btnHomeGoOpti" class="pill-btn small active" data-focusable="true">超分与插帧 ▸</button>
                    ${renderSwitch("swGamePerfEnabled", !!gamePerf.enabled)}
                  </div>
                </div>

                <div class="bento-game-card-controls">
                  <div class="bento-game-ctrl-left">
                    <span class="bento-ctrl-tag">专属档位</span>
                    ${powerCtl ? `
                    <div class="bento-inline-stepper">
                      <button id="btnGamePerfTdpDec" class="step-btn" data-focusable="true">−</button>
                      <span>${gamePerf.tdpWatts || curTdp}W</span>
                      <button id="btnGamePerfTdpInc" class="step-btn" data-focusable="true">+</button>
                    </div>
                    ` : ""}
                    ${renderSegmented("data-game-perf-hz", [
                      { value: "0", label: "跟随全局" },
                      { value: "60", label: "60Hz" },
                      { value: "120", label: "120Hz" },
                      { value: "-1", label: "动态" }
                    ], String(gamePerf.refreshRateHz || 0), "compact")}
                  </div>
                </div>
              ` : (() => {
                const allGames = snap.games || [];
                const topGames = allGames.slice(0, 3);
                return `
                  <div class="bento-ql-head">
                    <div class="bento-standby-title-group">
                      <span class="hh-card-title">快速启动</span>
                      <span class="bento-inline-sub" style="margin-left:0;">${allGames.length > 0 ? `游戏库 ${allGames.length} 款` : "尚未扫描游戏"}</span>
                    </div>
                    <button id="btnHomeGoLibrary" class="bento-link-pill" data-focusable="true">全部游戏 →</button>
                  </div>
                  ${topGames.length === 0 ? `
                    <div class="bento-ql-empty">
                      <span class="bento-game-desc">暂未发现本地游戏，点击右侧扫描 Steam 与本地游戏库</span>
                      <button id="btnHomeScanGames" class="btn btn-sm btn-primary" data-focusable="true">扫描 Steam 游戏库</button>
                    </div>
                  ` : `
                    <div class="bento-ql-list">
                      ${topGames.map((g) => {
                        const isInj = !!g.injection?.isInjected;
                        return `
                          <div class="bento-ql-row">
                            ${g.coverImageUrl
                              ? `<img class="bento-ql-thumb" src="${esc(g.coverImageUrl)}" alt="" onerror="this.style.display='none'" />`
                              : `<div class="bento-ql-thumb placeholder">🎮</div>`}
                            <div class="bento-ql-meta">
                              <strong class="bento-ql-title">${esc(g.title)}</strong>
                              <span class="pill-badge ${isInj ? "blue" : ""}">${isInj ? "已注入" : "原生"}</span>
                            </div>
                            <div class="bento-ql-actions">
                              <button class="btn btn-sm btn-primary" data-ql-launch="${esc(g.id)}" data-focusable="true">启动</button>
                              <button class="btn btn-sm" data-open-game="${esc(g.id)}" data-focusable="true">超分 ▸</button>
                            </div>
                          </div>
                        `;
                      }).join("")}
                    </div>
                  `}
                `;
              })()}
            </section>
          </div>

          <!-- Right Column: Display & Audio + Clean Horizontal Modes Card (OSD + CPU Boost + Fan) + 2x4 Handheld Toolbox -->
          <div class="bento-col-right">
            <section class="hh-card bento-av-card">
              <div class="bento-av-head">
                <div>
                  <span class="hh-card-title">显示与音量</span>
                  <span id="dispRefreshSub" class="bento-inline-sub">${esc(formatRefreshTag(sys))}${sys.dynamicRefreshSupported ? " · VRR" : ""}</span>
                </div>
                ${renderSegmented("data-refresh-hz", hzOptions, activeRefreshVal, "compact")}
              </div>

              <div class="bento-sliders-pair">
                ${renderStepSlider({
                  idPrefix: "bright",
                  value: sys.brightnessPercent ?? 70,
                  min: 5,
                  displayText: sys.brightnessSupported ? `亮度 ${sys.brightnessPercent}%` : "外接屏",
                  disabled: !sys.brightnessSupported,
                  iconHtml: sunSvg
                })}
                ${renderStepSlider({
                  idPrefix: "vol",
                  value: sys.volumePercent ?? 50,
                  min: 0,
                  muted: !!sys.isMuted,
                  muteBtnId: "btnToggleMute",
                  iconHtml: volSvg
                })}
              </div>
            </section>

            <section class="hh-card bento-modes-card">
              <div class="bento-ctrl-row">
                <div class="bento-ctrl-meta">
                  <span class="bento-ctrl-title">性能悬浮窗</span>
                  <button id="btnCycleOsdPos" class="bento-link-pill" data-focusable="true">停靠: ${osdPosLabel} ▸</button>
                </div>
                <div class="seg-group compact">
                  ${[
                    { v: 0, label: "关闭" },
                    { v: 1, label: "极简" },
                    { v: 2, label: "紧凑" },
                    { v: 3, label: "详细" },
                    { v: 4, label: "图表" }
                  ].map((o) => `
                    <button class="seg-btn ${osdLevel === o.v ? "active" : ""}" data-osd-level="${o.v}" data-focusable="true">${o.label}</button>
                  `).join("")}
                </div>
              </div>

              <div class="bento-ctrl-row">
                <div class="bento-ctrl-meta">
                  <span class="bento-ctrl-title">RTSS 锁帧</span>
                  ${!rtssInstalled
                    ? `<button class="bento-link-pill" data-rtss-install="true" data-focusable="true">安装 RTSS ▸</button>`
                    : `<button class="hh-card-badge ${rtssLimit > 0 ? "live" : ""} rtss-badge-btn" data-rtss-custom="true" data-focusable="true" title="点击自定义帧率上限">${rtssLimit > 0 ? `${rtssLimit} FPS` : "不限帧"}</button>`}
                </div>
                <div class="seg-group compact">
                  ${[0, 40, 45, 60, 90, 116].map((v) => `
                    <button class="seg-btn ${rtssLimit === v ? "active" : ""}" data-rtss-limit="${v}" data-focusable="true">${v === 0 ? "不限" : v}</button>
                  `).join("")}
                  ${(() => {
                    const isCustom = rtssLimit > 0 && ![40, 45, 60, 90, 116].includes(rtssLimit);
                    return `<button class="seg-btn ${isCustom ? "active" : ""}" data-rtss-custom="true" data-focusable="true" title="自定义任意锁帧上限 (15-300)">${isCustom ? `${rtssLimit}✎` : "自定义"}</button>`;
                  })()}
                </div>
              </div>

${powerCtl ? `
              <div class="bento-ctrl-row">
                <div class="bento-ctrl-meta">
                  <span class="bento-ctrl-title">CPU 睿频</span>
                  <span class="hh-card-badge ${boostMode !== "off" ? "live" : ""}">${boostBadgeText}</span>
                </div>
                ${renderSegmented("data-cpu-boost", [
                  { value: "off", label: "关闭睿频" },
                  { value: "efficient", label: "智能平衡" },
                  { value: "aggressive", label: "积极满血" }
                ], boostMode, "compact")}
              </div>

              <div class="bento-ctrl-row ${biosAutoFan || fanMode === "manual" ? "has-subnote" : ""}">
                <div class="bento-ctrl-meta">
                  <span class="bento-ctrl-title">风扇控制</span>
                  <span id="fanRpmBadge" class="hh-card-badge ${hw.ecReady ? "live" : ""}">${fanBadgeText}</span>
                </div>
                <div class="seg-group compact">
                  ${[
                    { value: "auto", label: "自动静音" },
                    { value: "curve", label: "温控曲线" },
                    { value: "manual", label: "手动定速" }
                  ].map((opt) => {
                    const activeOpt = biosAutoFan ? opt.value === "auto" : fanMode === opt.value;
                    const softDis = biosAutoFan && opt.value !== "auto";
                    return `
                      <button class="seg-btn ${activeOpt ? "active" : ""} ${softDis ? "is-soft-disabled" : ""}" data-fan-mode="${opt.value}" data-focusable="true">${opt.label}</button>
                    `;
                  }).join("")}
                </div>
                ${biosAutoFan ? `
                  <div class="bios-fan-note">${esc(biosFanNoteText)}</div>
                ` : (fanMode === "manual" ? `
                  <div style="display:flex;align-items:center;gap:6px;margin-top:6px;">
                    <button id="btnFanPctDec" class="step-btn" data-focusable="true">−5%</button>
                    <input id="fanManualRange" class="hh-range" type="range" min="20" max="100" step="1" value="${manualFanPct}" style="flex:1;" />
                    <strong id="fanManualVal" style="font-size:12px;min-width:34px;text-align:right;">${manualFanPct}%</strong>
                    <button id="btnFanPctInc" class="step-btn" data-focusable="true">+5%</button>
                  </div>
                ` : "")}
              </div>
` : ""}
            </section>

            <section class="hh-card bento-toolbox-card">
              <div class="bento-toolbox-head">
                <span class="hh-card-title">掌机快捷操作</span>
                <button class="bento-link-pill" data-open-custom-apps="true" data-focusable="true">自定义程序 (${customApps.length}/4) ⚙</button>
              </div>
              <div class="bento-toolbox-grid">
                <button class="toolbox-tile bento-action-btn ${frozen.length > 0 ? "active" : ""}" data-toolbox="toggle_fridge" data-focusable="true">${svgIcon("fridge")}<span>${frozen.length > 0 ? `解冻(${frozen.length})` : "游戏冰箱"}</span></button>
                <button class="toolbox-tile bento-action-btn" data-toolbox="osk" data-focusable="true">${svgIcon("osk")}<span>屏幕键盘</span></button>
                <button class="toolbox-tile bento-action-btn" data-toolbox="screenshot" data-focusable="true">${svgIcon("shot")}<span>区域截屏</span></button>
                <button id="btnToolboxMouse" class="toolbox-tile bento-action-btn ${settings.gamepadMouseModeEnabled ? "active" : ""}" data-focusable="true">${svgIcon("mouse")}<span>手柄鼠标</span></button>
                <button class="toolbox-tile bento-action-btn" data-toolbox="taskmgr" data-focusable="true">${svgIcon("taskmgr")}<span>任务管理</span></button>
                <button class="toolbox-tile bento-action-btn" data-toolbox="task_view" data-focusable="true">${svgIcon("switchwin")}<span>切换窗口</span></button>
                <button class="toolbox-tile bento-action-btn" data-toolbox="show_desktop" data-focusable="true">${svgIcon("desktop")}<span>返回桌面</span></button>
                <button id="btnToggleOfflineWifi" class="toolbox-tile bento-action-btn ${sys.wifiRadioOff ? "active" : ""}" data-focusable="true" ${sys.wifiRadioSupported === false ? "disabled" : ""}>${svgIcon("wifi")}<span>${sys.wifiRadioOff ? "开启 Wi-Fi" : "关闭 Wi-Fi"}</span></button>
                <button id="btnKillGame" class="toolbox-tile bento-action-btn ${state.killArmed ? "armed" : ""}" data-focusable="true">${svgIcon("closegame")}<span>${state.killArmed ? "确认关闭" : "关闭游戏"}</span></button>
                ${customApps.length > 0
                  ? `<button class="toolbox-tile bento-action-btn custom-app-tile" data-custom-app="${esc(customApps[0].id)}" data-focusable="true" title="${esc(customApps[0].path)}">${svgIcon("customapp")}<span>${esc(customApps[0].name)}</span></button>`
                  : `<button class="toolbox-tile bento-action-btn" data-open-custom-apps="true" data-focusable="true">${svgIcon("customapp")}<span>自定义</span></button>`}
              </div>
              ${customApps.length > 1 ? `
                <div class="custom-apps-strip">
                  ${customApps.slice(1).map((a) => `
                    <button class="custom-app-chip" data-custom-app="${esc(a.id)}" data-focusable="true" title="${esc(a.path)}">${svgIcon("customapp")}<span>${esc(a.name)}</span></button>
                  `).join("")}
                </div>
              ` : ""}
            </section>
          </div>
        </div>
      </div>
    `;
  }

  // ---------------- Console View 3: Deep Hardware Tuning & Live Sensor Monitor ----------------
  function renderMonitorView() {
    const snap = state.snapshot || {};
    const sys = snap.systemControl || {};
    const hw = sys.hardwareService || {};
    const settings = snap.settings || {};
    const level = settings.overlayLevel ?? 0;
    const pos = settings.overlayPosition || "top-center";
    const opacity = settings.overlayOpacity ?? 0.86;
    const osdRenderer = settings.overlayRenderer || "native";
    const rtssInstalled = !!sys.rtssInstalled;
    const rtssRunning = !!sys.rtssRunning;
    const activeBackend = sys.activeOverlayBackend || "native";
    const daemonVer = hw.daemonVersion || 0;
    const vramUsedGb = ((sys.vramUsedMb || 0) / 1024).toFixed(1);
    const vramTotalGb = sys.vramTotalMb > 0 ? (sys.vramTotalMb / 1024).toFixed(0) : "16";
    const sharedGb = ((sys.sharedVramUsedMb || 0) / 1024).toFixed(1);
    const fpsText = sys.currentFps > 0 ? `${sys.currentFps} FPS` : "待检测游戏";
    const fpsSubText = sys.frameTimeMs > 0
      ? `${sys.frameTimeMs.toFixed(1)} ms · ETW 无钩子`
      : (daemonVer >= 3 ? "DX11 / DX12 / Vulkan 就绪" : "升级硬件服务 v4 解锁");

    const hp = getHwProfile();
    const shortGpu = getShortGpuName();
    const biosAutoFan = isBiosAutoFanMode(hw);
    const dmiBoard = hp.dmiBoard || "";
    const biosFanNoteText = dmiBoard
      ? `当前主板（${dmiBoard}）已安全保持 BIOS 自动温控，可复制诊断提交适配`
      : "当前主板已安全保持 BIOS 自动温控，可复制诊断提交适配";
    const powerCtl = isPowerControlEnabled();
    const curTdp = settings.currentTdpWatts || 40;
    const fanMode = normalizeFanModeUi(settings.fanMode);
    const manualFanPct = settings.manualFanPercent || 55;
    const fanCurves = (settings.fanCurves && settings.fanCurves.length) ? settings.fanCurves : getDefaultFanCurves();
    const activeCurve = getActiveFanCurve(settings);
    const maxTemp = Math.max(sys.gpuTempC || 0, sys.cpuTempC || 0);
    const curTempEval = maxTemp > 0 ? maxTemp : 48;
    const curveEvalPct = evaluateFanCurvePct(curTempEval, activeCurve.points);
    const pwmPctNow = hw.appliedFanPwm > 0 ? Math.round((hw.appliedFanPwm / 244) * 100) : 0;

    const steadyMode = String(settings.steadyEcoMode || "off").toLowerCase();
    const steadyCpuOn = settings.steadyEcoCpuEnabled !== false;
    const steadyBgOn = settings.steadyEcoBackgroundEnabled !== false;
    const steadyPerOn = settings.steadyEcoPeripheralEnabled !== false;
    const steadyEpp = settings.steadyEcoCpuEpp || 70;
    const steadyEppSnap = steadyEpp <= 66 ? "65" : (steadyEpp >= 77 ? "80" : "70");
    const unlockThreeStage = !!settings.unlockThreeStagePower;
    const flatLock = !!settings.flatPowerLock;
    const slowPpt = settings.slowPptWatts || curTdp;
    const fastPpt = settings.fastPptWatts || (flatLock ? curTdp : Math.min(140, curTdp + 2));

    const previewLines = level === 0
      ? ["悬浮窗已关闭（开启后鼠标点击完全穿透）"]
      : level === 1
        ? [`${sys.currentFps > 0 ? `${sys.currentFps} FPS · ` : ""}APU ${sys.apuPowerWatts?.toFixed(1) || "--"}W · C${sys.cpuTempC || "--"}°/G${sys.gpuTempC || "--"}° · ${sys.hasBattery ? `${sys.batteryPercent}%` : "AC"}`]
        : [
            `${getActiveGame()?.title || "AllyDeck"} · ${fpsText}`,
            `APU ${sys.apuPowerWatts?.toFixed(1) || "--"}W · GPU ${sys.gpuUsagePercent || 0}% (${sys.gpuTempC || "--"}°C) · CPU ${sys.cpuUsagePercent || 0}% (${sys.cpuTempC || "--"}°C)`,
            `VRAM ${vramUsedGb}/${vramTotalGb}G (共享${sharedGb}G) · ${formatPowerBadge(sys)}`
          ];

    return `
      <div class="page-scroll">
        <!-- Top Row: Fan 5-Point Curve Studio + CPU Sub-Base & 3-Stage Power Precision -->
        <div class="mon-top-grid">
${powerCtl ? `
          <div class="hh-card">
            <div class="hh-card-head">
              <span class="hh-card-title">风扇温控曲线</span>
              <span id="fanRpmBadge" class="hh-card-badge ${hw.ecReady ? "live" : ""}">${hw.ecReady && hw.fanRpm > 0 ? `${hw.fanRpm} RPM · PWM ${pwmPctNow}%` : (biosAutoFan ? "BIOS 自动温控" : "EC 待命")}</span>
            </div>

            <div class="fan-mode-pills" style="grid-template-columns:repeat(3,minmax(0,1fr));margin-bottom:8px;">
              ${[
                { value: "auto", label: "EC 自动静音" },
                { value: "curve", label: "温度曲线" },
                { value: "manual", label: "手动定速 %" }
              ].map((opt) => {
                const activeOpt = biosAutoFan ? opt.value === "auto" : fanMode === opt.value;
                const softDis = biosAutoFan && opt.value !== "auto";
                return `
                  <button class="pill-btn ${activeOpt ? "active" : ""} ${softDis ? "is-soft-disabled" : ""}" data-fan-mode="${opt.value}" data-focusable="true">${opt.label}</button>
                `;
              }).join("")}
            </div>
            ${biosAutoFan ? `<div class="bios-fan-note" style="margin-bottom:8px;">${esc(biosFanNoteText)}</div>` : ""}

            ${fanMode === "manual" ? `
              <div class="fan-direct-box is-active">
                <div class="slider-header">
                  <span>定速风扇占空比</span>
                  <div style="display:flex;align-items:center;gap:6px;">
                    <button id="btnFanPctDec" class="step-btn" data-focusable="true">−5%</button>
                    <strong id="fanManualVal">${manualFanPct}%</strong>
                    <button id="btnFanPctInc" class="step-btn" data-focusable="true">+5%</button>
                  </div>
                </div>
                <input id="fanManualRange" class="hh-range" type="range" min="20" max="100" step="1" value="${manualFanPct}" />
                <div class="fan-quick-grid">
                  ${[30, 45, 60, 75, 90, 100].map((p) => `
                    <button class="pill-btn small ${manualFanPct === p ? "active" : ""}" data-fan-quick-pct="${p}" data-focusable="true">${p}%</button>
                  `).join("")}
                </div>
              </div>
            ` : `
              <div class="fan-curve-box is-active" style="margin-bottom:0;">
                <div class="fan-curve-head">
                  <div class="fan-curve-selector" style="margin:0;">
                    ${fanCurves.map((c) => `
                      <button class="pill-btn small ${activeCurve.id === c.id ? "active" : ""}" data-select-fan-curve="${esc(c.id)}" data-focusable="true">${esc(c.name.split(" ")[0])}</button>
                    `).join("")}
                  </div>
                  <div style="display:flex;align-items:center;gap:5px;">
                    <span class="hh-card-badge live">${curTempEval}°C → ${curveEvalPct}%</span>
                    <button id="btnToggleCurveNodes" class="pill-btn small" data-focusable="true">${state.fanNodesOpen ? "收起节点 ▴" : "编辑5点 ▾"}</button>
                  </div>
                </div>
                ${renderFanCurveSvg(activeCurve, curTempEval, curveEvalPct)}
                ${state.fanNodesOpen ? `
                  <div style="display:flex;justify-content:flex-end;gap:6px;margin:6px 0;">
                    <button id="btnAddFanCurve" class="pill-btn small" data-focusable="true">+ 新建曲线</button>
                    ${fanCurves.length > 1 ? `<button id="btnDelFanCurve" class="pill-btn small" data-focusable="true">删除当前</button>` : ""}
                  </div>
                  <div class="fan-node-list">
                    ${(activeCurve.points || []).map((pt, idx) => `
                      <div class="fan-node-row">
                        <span class="fan-node-idx">P${idx + 1}</span>
                        <div class="fan-node-ctrl">
                          <button class="step-btn" data-curve-node-adj="${idx}:tempC:-2" data-focusable="true">−2°</button>
                          <strong>${pt.tempC}°C</strong>
                          <button class="step-btn" data-curve-node-adj="${idx}:tempC:2" data-focusable="true">+2°</button>
                        </div>
                        <span style="color:var(--text-muted);font-size:11px;">→</span>
                        <div class="fan-node-ctrl">
                          <button class="step-btn" data-curve-node-adj="${idx}:fanPercent:-5" data-focusable="true">−5%</button>
                          <strong>${pt.fanPercent}%</strong>
                          <button class="step-btn" data-curve-node-adj="${idx}:fanPercent:5" data-focusable="true">+5%</button>
                        </div>
                      </div>
                    `).join("")}
                  </div>
                ` : ""}
              </div>
            `}
          </div>

` : ""}
          <div class="hh-card mon-cpu-card" ${powerCtl ? "" : `style="grid-column:1 / -1;"`}>
            <div class="hh-card-head">
              <span class="hh-card-title">${powerCtl ? "CPU 睿频与功耗上限" : "功耗与性能读数"}</span>
              <span class="hh-card-badge">${esc(sys.cpuTopologyBadge || "单CCD 8核 · 32MB L3")}</span>
            </div>

            <div class="cw-group">
${powerCtl ? `
              <div class="cw-row" style="min-height:46px;padding:9px 12px;">
                <div class="cw-row-copy">
                  <span class="cw-row-title">CPU 睿频模式</span>
                  <span class="cw-row-sub">掌机游玩建议关闭睿频，降低发热并将功耗预算优先分配给 ${esc(shortGpu)} 核显</span>
                </div>
                ${renderSegmented("data-cpu-boost", [
                  { value: "off", label: "关闭睿频" },
                  { value: "efficient", label: "智能平衡" },
                  { value: "aggressive", label: "积极满血" }
                ], sys.cpuBoostMode || "off", "compact")}
              </div>

              <div class="cw-row" style="min-height:46px;padding:9px 12px;">
                <div class="cw-row-copy">
                  <span class="cw-row-title">独立三段功耗调节 (SPL / sPPT / fPPT)</span>
                  <span class="cw-row-sub">${unlockThreeStage ? `独立精调：SPL ${curTdp}W · sPPT ${slowPpt}W · fPPT ${fastPpt}W` : `默认联动：SPL ${curTdp}W · sPPT ${slowPpt}W · fPPT ${fastPpt}W`}</span>
                </div>
                ${renderSwitch("swUnlockThreeStage", unlockThreeStage)}
              </div>

              ${unlockThreeStage ? `
                <div class="cw-disclosure-body" style="padding:9px 12px;">
                  <div class="tdp-three-stage">
                    <div class="stage-row">
                      <span>sPPT 慢速升压</span>
                      <div style="display:flex;align-items:center;gap:6px;">
                        <button class="step-btn" data-stage-step="slow:-1" data-focusable="true">−1</button>
                        <strong id="slowPptVal">${slowPpt} W</strong>
                        <button class="step-btn" data-stage-step="slow:1" data-focusable="true">+1</button>
                      </div>
                    </div>
                    <input id="slowPptRange" class="hh-range" type="range" min="8" max="130" step="1" value="${slowPpt}" />
                    <div class="stage-row" style="margin-top:4px;">
                      <span>fPPT 瞬时峰值</span>
                      <div style="display:flex;align-items:center;gap:6px;">
                        <button class="step-btn" data-stage-step="fast:-1" data-focusable="true">−1</button>
                        <strong id="fastPptVal">${fastPpt} W</strong>
                        <button class="step-btn" data-stage-step="fast:1" data-focusable="true">+1</button>
                      </div>
                    </div>
                    <input id="fastPptRange" class="hh-range" type="range" min="8" max="140" step="1" value="${fastPpt}" />
                  </div>
                </div>
              ` : ""}
` : `<div class="cw-row" style="min-height:40px;padding:9px 12px;">${renderPowerManagedNote("cw-note")}</div>`}
            </div>

            <div class="mon-smu-readback">
              <div class="mon-smu-pill">
                <span>PM 实读 SPL</span>
                <strong>${hw.hwStapmLimitWatts != null ? `${hw.hwStapmLimitWatts.toFixed(0)}W` : (powerCtl ? `${curTdp}W` : "--")}</strong>
              </div>
              <div class="mon-smu-pill">
                <span>慢速 sPPT</span>
                <strong>${hw.hwSlowLimitWatts != null ? `${hw.hwSlowLimitWatts.toFixed(0)}W` : (powerCtl ? `${slowPpt}W` : "--")}</strong>
              </div>
              <div class="mon-smu-pill">
                <span>瞬时 fPPT</span>
                <strong>${hw.hwFastLimitWatts != null ? `${hw.hwFastLimitWatts.toFixed(0)}W` : (powerCtl ? `${fastPpt}W` : "--")}</strong>
              </div>
              <div class="mon-smu-pill">
                <span>硬件通道</span>
                <strong>${hw.serviceRunning ? `PawnIO v${daemonVer || 5}` : "待授权"}</strong>
              </div>
            </div>
          </div>
        </div>

        <!-- 8-KPI Live Hardware Sensor Matrix -->
        <div class="mon-kpi-grid">
          <div class="mon-kpi-card">
            <span class="pf-label">当前游戏帧率</span>
            <span id="kpiFps" class="mon-kpi-val accent-blue">${esc(fpsText)}</span>
            <span id="kpiFpsSub" class="mon-kpi-sub">${esc(fpsSubText)}</span>
          </div>
          <div class="mon-kpi-card">
            <span class="pf-label">APU 封装功耗</span>
            <span id="kpiApuW" class="mon-kpi-val">${sys.apuPowerWatts != null ? `${sys.apuPowerWatts.toFixed(1)} W` : "-- W"}</span>
            <span id="kpiApuSub" class="mon-kpi-sub">${powerCtl ? `设定 ${curTdp}W · ` : ""}${hw.hwStapmLimitWatts != null ? `PM ${hw.hwStapmLimitWatts.toFixed(0)}W` : "ADL2"}</span>
          </div>
          <div class="mon-kpi-card">
            <span class="pf-label">${esc(shortGpu)} 负载与频率</span>
            <span id="kpiGpuLoad" class="mon-kpi-val">${sys.gpuUsagePercent || 0}%</span>
            <span id="kpiGpuSub" class="mon-kpi-sub">${sys.gfxClockMhz || 0} MHz · 显存 ${sys.memClockMhz || 0} MHz</span>
          </div>
          <div class="mon-kpi-card">
            <span class="pf-label">显存占用 (专+享)</span>
            <span id="kpiVram" class="mon-kpi-val">${vramUsedGb} / ${vramTotalGb} GB</span>
            <span id="kpiVramSub" class="mon-kpi-sub">专用 ${sys.vramUsedMb || 0}MB · 共享 ${sharedGb}G</span>
          </div>
          <div class="mon-kpi-card">
            <span class="pf-label">CPU 占用与主频</span>
            <span id="kpiCpuLoad" class="mon-kpi-val">${sys.cpuUsagePercent || 0}%</span>
            <span id="kpiCpuSub" class="mon-kpi-sub">${sys.cpuClockMhz > 0 ? `${sys.cpuClockMhz} MHz` : "Zen 5"}</span>
          </div>
          <div class="mon-kpi-card">
            <span class="pf-label">CPU / GPU 温度</span>
            <span id="kpiCpuTemp" class="mon-kpi-val">CPU ${sys.cpuTempC || "--"}°C</span>
            <span id="kpiGpuTempSub" class="mon-kpi-sub">GPU ${sys.gpuTempC || "--"}°C · ${hw.fanRpm || 0} RPM</span>
          </div>
          <div class="mon-kpi-card">
            <span class="pf-label">系统内存 (UMA)</span>
            <span id="kpiMem" class="mon-kpi-val">${sys.totalRamGb > 0 ? `${sys.usedRamGb} / ${sys.totalRamGb} GB` : "-- GB"}</span>
            <span class="mon-kpi-sub">提交上限 ${snap.memoryHealth?.commitLimitGb || "--"} GB</span>
          </div>
          <div class="mon-kpi-card">
            <span class="pf-label">整机电源状态</span>
            <span id="kpiBat" class="mon-kpi-val" style="font-size:15px;">${esc(formatPowerBadge(sys))}</span>
            <span id="kpiBatSub" class="mon-kpi-sub">${sys.estimatedChargerWatts != null ? `外接输入 ≈ ${sys.estimatedChargerWatts.toFixed(1)}W` : "实时电源估算"}</span>
          </div>
        </div>

        <!-- 60s Live Sparklines -->
        <div class="charts-grid">
          <div class="chart-card">
            <div class="hh-card-head" style="margin-bottom:4px;"><span class="hh-card-title">60s APU 功耗 (W) & 温度 (°C)</span></div>
            <div id="svgChartPowerTemp">
              ${buildSvgChart(sys.apuWattsHistory || [], sys.tempHistory || [], 120, 100, "#2dd4bf", "#fbbf24", "APU W", "Temp °C")}
            </div>
          </div>
          <div class="chart-card">
            <div class="hh-card-head" style="margin-bottom:4px;"><span class="hh-card-title">60s GPU (%) & CPU (%) 利用率</span></div>
            <div id="svgChartGpuCpu">
              ${buildSvgChart(sys.gpuUsageHistory || [], sys.cpuUsageHistory || [], 100, 100, "#38bdf8", "#a78bfa", "GPU %", "CPU %")}
            </div>
          </div>
        </div>

        <!-- OSD Overlay Position, Opacity & Live Preview -->
        <div class="mon-top-grid">
          <div class="hh-card">
            <div class="hh-card-head">
              <span class="hh-card-title">悬浮窗样式</span>
              <span class="hh-card-badge ${level > 0 ? "live" : ""}">${level === 0 ? "已关闭" : `档位 ${level}${activeBackend === "rtss" ? " · RTSS" : ""}`}</span>
            </div>
            <div class="osd-level-pills" style="margin-bottom:8px;">
              ${[
                { v: 0, label: "关闭" },
                { v: 1, label: "极简" },
                { v: 2, label: "紧凑" },
                { v: 3, label: "详细" },
                { v: 4, label: "图表" }
              ].map((o) => `
                <button class="pill-btn ${level === o.v ? "active" : ""}" data-osd-level="${o.v}" data-focusable="true">${o.label}</button>
              `).join("")}
            </div>
            <div class="cw-group">
              <div class="cw-row" style="min-height:42px;padding:7px 12px;">
                <div class="cw-row-copy">
                  <span class="cw-row-title">悬浮窗显示方式</span>
                  <span class="cw-row-sub">${rtssRunning ? "RTSS 运行中 · 支持独占全屏穿透" : (rtssInstalled ? "已安装 RTSS（未启动）· 点击下方模式自动启动" : "未安装 RTSS · 点击穿透模式将自动安装并启动")}</span>
                </div>
                <div style="display:flex;align-items:center;gap:6px;">
                  ${!rtssRunning && osdRenderer !== "native" ? `<button id="btnEnsureRtss" class="btn btn-sm btn-primary" data-focusable="true">${rtssInstalled ? "启动 RTSS" : "安装 RTSS"}</button>` : ""}
                  ${renderSegmented("data-osd-renderer", [
                    { value: "native", label: "原生悬浮窗" },
                    { value: "auto_rtss", label: "智能回退" },
                    { value: "rtss", label: "RTSS 穿透" }
                  ], osdRenderer, "compact")}
                </div>
              </div>
              <div class="cw-row" style="min-height:40px;padding:7px 12px;">
                <span class="cw-row-title">停靠位置</span>
                ${renderSegmented("data-osd-pos", [
                  { value: "top-left", label: "左上角" },
                  { value: "top-center", label: "顶部居中" },
                  { value: "top-right", label: "右上角" }
                ], pos, "compact")}
              </div>
              <div class="cw-row" style="min-height:40px;padding:7px 12px;">
                <span class="cw-row-title">背景不透明度</span>
                ${renderSegmented("data-osd-opacity", [
                  { value: "0.55", label: "55%" },
                  { value: "0.75", label: "75%" },
                  { value: "0.88", label: "88%" },
                  { value: "1", label: "100%" }
                ], String(opacity >= 0.95 ? 1 : opacity >= 0.82 ? 0.88 : opacity >= 0.65 ? 0.75 : 0.55), "compact")}
              </div>
            </div>
          </div>

          <div class="hh-card">
            <div class="hh-card-head">
              <span class="hh-card-title">悬浮窗实时预览</span>
              <span class="hh-card-badge">${esc(pos)} · ${Math.round(opacity * 100)}%</span>
            </div>
            <div class="osd-preview-box pos-${esc(pos)}">
              <div class="osd-preview-hud" style="opacity:${opacity};">
                ${previewLines.map((line) => `<span>${esc(line)}</span>`).join("")}
              </div>
            </div>
          </div>
        </div>
      </div>
    `;
  }

  function ensureGpdControllerLoaded() {
    if (state.gpdLoaded || state.gpdFetching) return;
    state.gpdFetching = true;
    setTimeout(async () => {
      try {
        const res = await rpc("getGpdController", { forceRefresh: false });
        if (state.snapshot && res) {
          state.snapshot.gpdController = res;
          syncGpdDraft(res);
        }
      } catch {
        // Non-fatal when device disconnected
      } finally {
        state.gpdLoaded = true;
        state.gpdFetching = false;
        if ((!IS_QAM && state.tab === "controls") || (IS_QAM && state.qamTab === "controls")) {
          render();
        }
      }
    }, 30);
  }

  // ---------------- Console View 4: Controller Mapping, Appearance Studio & System Settings ----------------
  function hasPendingGpdChanges(gpd, draft) {
    if (!gpd?.connected) return false;
    const origL4 = resolveGpdSlotState(gpd.l4Mode, gpd.l4Slots, gpd.l4KeyCode, gpd.l4ComboCodes);
    const origR4 = resolveGpdSlotState(gpd.r4Mode, gpd.r4Slots, gpd.r4KeyCode, gpd.r4ComboCodes);
    const comboEq = (a, b) => JSON.stringify(normalizeComboCodesList(a || [])) === JSON.stringify(b || []);
    return (
      origL4.legacyMode0 ||
      origR4.legacyMode0 ||
      draft.l4Key !== origL4.key ||
      draft.r4Key !== origR4.key ||
      !comboEq(draft.l4Combo, origL4.combo) ||
      !comboEq(draft.r4Combo, origR4.combo) ||
      draft.rumble !== (gpd.rumbleLevel ?? 1) ||
      draft.leftDeadzone !== (gpd.leftDeadzone ?? 0) ||
      draft.rightDeadzone !== (gpd.rightDeadzone ?? 0)
    );
  }

  function resolveMirrorInfo(prefix) {
    const clean = String(prefix || "").trim();
    if (!clean) return { id: "direct", label: "GitHub 官方直连", shortLabel: "GitHub 官方直连", prefix: "" };
    const matched = MIRROR_PRESETS.find((p) => p.prefix && p.prefix.toLowerCase() === clean.toLowerCase());
    if (matched) return { id: matched.id, label: matched.label, shortLabel: matched.label, prefix: matched.prefix };
    const host = clean.replace(/^https?:\/\//i, "").replace(/\/.*$/, "");
    return { id: "custom", label: `自定义镜像 · ${host || clean}`, shortLabel: host || clean, prefix: clean };
  }

  function getParentDirPath(filePath, fallback = "%LocalAppData%\\AllyDeck") {
    const raw = String(filePath || "").trim();
    if (!raw) return fallback;
    const idx = Math.max(raw.lastIndexOf("\\"), raw.lastIndexOf("/"));
    return idx > 0 ? raw.slice(0, idx) : fallback;
  }

  function navigateToSettings(subTab = "gamepad") {
    state.tab = "controls";
    state.settingsSubTab = SETTINGS_SUB_TABS.includes(subTab) ? subTab : "gamepad";
    state.activePluginId = null;
    state.mirrorDropdownOpen = false;
    state.focusIndex = 0;
    render();
  }

  async function copyTextToClipboard(text) {
    if (navigator.clipboard?.writeText) {
      await navigator.clipboard.writeText(text);
      return;
    }
    const ta = document.createElement("textarea");
    ta.value = text;
    ta.style.position = "fixed";
    ta.style.opacity = "0";
    document.body.appendChild(ta);
    ta.select();
    document.execCommand("copy");
    ta.remove();
  }

  function buildDiagnosticSummaryText() {
    const snap = state.snapshot || {};
    const sys = snap.systemControl || {};
    const hw = sys.hardwareService || {};
    const settings = snap.settings || {};
    const gpd = snap.gpdController || {};
    const comps = snap.components || [];
    const plugins = snap.plugins || [];
    const installedComps = comps.filter((c) => c.isInstalled).map((c) => `${c.slot}@${c.installedVersion || "ok"}`);
    const enabledPlugins = plugins.filter((p) => p.enabled && p.isValid).map((p) => `${p.id}@${p.version || "?"}`);
    const mirror = resolveMirrorInfo(settings.pluginDownloadMirrorPrefix);
    const vramMb = snap.dedicatedVramMb > 0 ? snap.dedicatedVramMb : (sys.vramTotalMb || 16384);
    const vramTotalGb = (vramMb / 1024).toFixed(0);
    return [
      "=== AllyDeck 环境诊断报告 ===",
      `版本与权限: AllyDeck v${snap.appVersion || "0.6.3"} (${snap.isElevated ? "管理员权限" : "标准用户权限"})`,
      `硬件守护与驱动: HaloDeckHardwareSvc running=${!!hw.serviceRunning} v${hw.daemonVersion || 0} | PawnIO/SMU=${!!hw.smuReady} | EC=${!!hw.ecReady}`,
      `功耗与散热: TDP=${settings.currentTdpWatts || 40}W (PM SPL=${hw.hwStapmLimitWatts ?? "--"}W) | Fan=${settings.fanMode || "auto"} (${hw.fanRpm || 0} RPM)`,
      `显示与显存: ${sys.screenWidth || 1920}x${sys.screenHeight || 1080}@${sys.refreshRateHz || 120}Hz${sys.isDynamicRefreshRate ? " DRR" : ""} | VRAM=${vramTotalGb}GB | RAM=${sys.totalRamGb || "--"}GB`,
      `手柄与菜单键: connected=${!!gpd.connected} FW=X${gpd.firmwareX || "?"}/K${gpd.firmwareK || "?"} | 0xFF00/F13=${settings.interceptPhysicalMenuButton !== false} | Guide=${settings.interceptGuideMenuButton === true}`,
      `核心组件 (${installedComps.length}/${comps.length}, 默认 ${settings.activeOptiScalerSlot || "OptiScalerNightly"}): ${installedComps.join(", ") || "无"}`,
      `社区插件 (${enabledPlugins.length}/${plugins.length} 已启用): ${enabledPlugins.join(", ") || "无"}`,
      `全局下载线路: ${mirror.prefix || "GitHub 官方直连"}`
    ].join("\n");
  }

  function getGyroSettings() {
    const raw = state.snapshot?.settings?.gyro || {};
    const mode = String(raw.mode || "off").toLowerCase();
    let activation = String(raw.activation || "lt").trim();
    let triggerBehavior = String(raw.triggerBehavior || "hold").toLowerCase();
    if (activation.toLowerCase() === "lt_pause") {
      activation = "lt";
      triggerBehavior = "hold_pause";
    }
    if (!activation.toLowerCase().startsWith("vk:")) {
      activation = activation.toLowerCase();
    } else {
      const hex = activation.slice(3).replace(/^0x/i, "").toUpperCase();
      activation = `vk:0x${hex.padStart(2, "0")}`;
    }
    if (!["hold", "hold_pause", "toggle"].includes(triggerBehavior)) triggerBehavior = "hold";
    const sensX = Math.max(0.1, Math.min(5.0, Number(raw.sensitivityX ?? 1.0) || 1.0));
    const sensY = Math.max(0.1, Math.min(5.0, Number(raw.sensitivityY ?? sensX) || sensX));
    return {
      mode,
      mouseEnabled: mode === "mouse" || mode === "both",
      dsuEnabled: mode === "dsu" || mode === "both",
      triggerBehavior,
      activation,
      horizontalAxis: String(raw.horizontalAxis || "yaw").toLowerCase(),
      sensitivityX: sensX,
      sensitivityY: sensY,
      deadzoneDegPerSec: Math.max(0, Math.min(5.0, Number(raw.deadzoneDegPerSec ?? 0.8) || 0)),
      smoothing: Math.max(0, Math.min(0.85, Number(raw.smoothing ?? 0.25) || 0)),
      invertX: !!raw.invertX,
      invertY: !!raw.invertY,
      swapXY: raw.swapXY !== false,
      dsuPort: Math.max(1024, Math.min(65535, Number(raw.dsuPort || 26760) || 26760)),
      biasX: Number(raw.biasX || 0),
      biasY: Number(raw.biasY || 0),
      biasZ: Number(raw.biasZ || 0)
    };
  }

  function composeGyroMode(mouseEnabled, dsuEnabled) {
    if (mouseEnabled && dsuEnabled) return "both";
    if (mouseEnabled) return "mouse";
    if (dsuEnabled) return "dsu";
    return "off";
  }

  function formatGyroTriggerLabel(activation) {
    const act = String(activation || "lt").trim();
    if (/^vk:/i.test(act)) {
      const vk = parseInt(act.slice(3), 16);
      if (!Number.isFinite(vk)) return act;
      if (vk === 0x80) return "F17 (背键)";
      if (vk >= 0x70 && vk <= 0x87) return `F${vk - 0x6F}`;
      if (vk >= 0x41 && vk <= 0x5A) return String.fromCharCode(vk);
      if (vk >= 0x30 && vk <= 0x39) return String.fromCharCode(vk);
      const vkMap = {
        0x08: "Backspace", 0x09: "Tab", 0x0D: "Enter", 0x14: "CapsLock",
        0x20: "Space", 0x21: "PgUp", 0x22: "PgDn", 0x23: "End", 0x24: "Home",
        0x25: "←", 0x26: "↑", 0x27: "→", 0x28: "↓", 0x2C: "PrtSc",
        0x2D: "Insert", 0x2E: "Delete", 0x5B: "LWin", 0x5C: "RWin",
        0xA0: "LShift", 0xA1: "RShift", 0xA2: "LCtrl", 0xA3: "RCtrl",
        0xA4: "LAlt", 0xA5: "RAlt"
      };
      return vkMap[vk] || `VK 0x${vk.toString(16).toUpperCase().padStart(2, "0")}`;
    }
    const padMap = {
      always: "常开", lt: "LT", rt: "RT", lb: "LB", rb: "RB",
      ls: "L3", rs: "R3", a: "手柄 A", b: "手柄 B", x: "手柄 X", y: "手柄 Y",
      start: "Start", back: "Back", dpad_up: "十字 ↑", dpad_down: "十字 ↓",
      dpad_left: "十字 ←", dpad_right: "十字 →"
    };
    return padMap[act.toLowerCase()] || act.toUpperCase();
  }

  function formatGyroBehaviorLabel(behavior, compact = false) {
    if (behavior === "hold_pause") return compact ? "按住暂停" : "按住暂停";
    if (behavior === "toggle") return compact ? "单按开关" : "单按开关";
    return compact ? "按住开启" : "按住开启";
  }

  function detectBackButtonF17Slot(gpd, draft) {
    const l4 = (draft?.l4Key != null && draft.l4Key >= 0 ? draft.l4Key : (gpd?.l4KeyCode ?? gpd?.l4Key)) || 0;
    const r4 = (draft?.r4Key != null && draft.r4Key >= 0 ? draft.r4Key : (gpd?.r4KeyCode ?? gpd?.r4Key)) || 0;
    if (l4 === 0x006C && r4 === 0x006C) return "L4/R4";
    if (l4 === 0x006C) return "L4";
    if (r4 === 0x006C) return "R4";
    return null;
  }

  function formatGyroSensorBadge(status) {
    if (!status?.sensorAvailable) return { text: "未检测到传感器", live: false };
    const name = String(status.sensorName || "");
    const model = /BMI260/i.test(name) ? "BMI260" : (/BMI160/i.test(name) ? "BMI160" : "IMU");
    return { text: `${model} · 就绪`, live: true };
  }

  function formatSignedDegPerSec(val) {
    const num = Number(val) || 0;
    const absText = Math.abs(num).toFixed(1);
    return `${num >= 0 ? "+" : "−"}${absText}°/s`;
  }

  function resolveGyroLiveSummary(gyro, live, st) {
    const isCal = !!(live?.isCalibrating || st?.isCalibrating || state.gyroCalibrating);
    if (isCal) {
      const pct = Math.round(((live?.calibrationProgress ?? st?.calibrationProgress ?? 0) || 0) * 100);
      return { text: `校准中 ${pct}%`, live: true, warn: false };
    }
    if (!gyro.mouseEnabled && gyro.dsuEnabled) {
      const listening = !!(live?.dsuListening ?? st?.dsuListening);
      return { text: listening ? "DSU 广播中" : "DSU 待命", live: listening, warn: false };
    }
    if (live?.pausedByUiFocus) {
      return { text: "界面聚焦已暂停 · 切回游戏/桌面生效", live: false, warn: true };
    }
    if (live?.mouseOutputActive) {
      return { text: gyro.triggerBehavior === "toggle" ? "单按已激活" : "体感瞄准激活", live: true, warn: false };
    }
    if (gyro.activation === "always") return { text: "常开输出中", live: true, warn: false };
    if (gyro.triggerBehavior === "toggle") return { text: "待单按切换", live: false, warn: false };
    if (gyro.triggerBehavior === "hold_pause") return { text: "已暂停输出", live: false, warn: false };
    return { text: "待触发键按下", live: false, warn: false };
  }

  function patchGyroLiveDom(live) {
    if (!live) return;
    const yawEl = document.getElementById("gyroLiveYaw");
    const pitchEl = document.getElementById("gyroLivePitch");
    const rollEl = document.getElementById("gyroLiveRoll");
    if (yawEl) yawEl.textContent = formatSignedDegPerSec(live.yawDegPerSec);
    if (pitchEl) pitchEl.textContent = formatSignedDegPerSec(live.pitchDegPerSec);
    if (rollEl) rollEl.textContent = formatSignedDegPerSec(live.rollDegPerSec);

    const gyro = getGyroSettings();
    const actBadge = document.getElementById("gyroLiveActBadge");
    if (actBadge) {
      const info = resolveGyroLiveSummary(gyro, live, state.snapshot?.gyroStatus);
      actBadge.textContent = tr(info.text);
      actBadge.classList.toggle("live", info.live);
      actBadge.classList.toggle("warn", !!info.warn);
    }

    const dsuLine = document.getElementById("gyroDsuLineText");
    if (dsuLine) {
      const port = live.dsuPort || gyro.dsuPort || 26760;
      const clients = live.dsuClientCount || 0;
      dsuLine.textContent = tr(live.dsuError
        ? `端口异常：${live.dsuError}`
        : `UDP 127.0.0.1:${port} · ${live.dsuListening ? "已监听" : "待命"} · ${clients} 客户端`);
    }

    const calBtn = document.getElementById("btnGyroCalibrate");
    if (calBtn && (live.isCalibrating || state.gyroCalibrating)) {
      const pct = Math.round((live.calibrationProgress || 0) * 100);
      calBtn.textContent = tr(`校准中 ${pct}%...`);
    }
  }

  function shouldPollGyroLive() {
    if (typeof document !== "undefined" && document.hidden) return false;
    const gyro = getGyroSettings();
    if (!gyro.mouseEnabled && !gyro.dsuEnabled) return false;
    if (IS_QAM) return state.qamTab === "controls";
    return state.tab === "controls" && (SETTINGS_SUB_TABS.includes(state.settingsSubTab) ? state.settingsSubTab : "gamepad") === "gamepad";
  }

  function syncGyroLivePolling() {
    const active = shouldPollGyroLive();
    if (!active) {
      if (state.gyroPollTimer) {
        clearInterval(state.gyroPollTimer);
        state.gyroPollTimer = null;
      }
      return;
    }
    if (state.gyroPollTimer) return;

    const tick = async () => {
      if (!shouldPollGyroLive()) {
        syncGyroLivePolling();
        return;
      }
      try {
        const reading = await rpc("getGyroLiveReading");
        if (reading) {
          state.gyroLive = reading;
          patchGyroLiveDom(reading);
        }
      } catch {
        // Ignore transient bridge polling timeouts while UI transitions
      }
    };
    tick();
    state.gyroPollTimer = setInterval(tick, 120);
  }

  function renderGyroConsoleCard(gyro, status, live, gpd, draft) {
    const mouseOn = gyro.mouseEnabled;
    const dsuOn = gyro.dsuEnabled;
    const anyOn = mouseOn || dsuOn;
    const sensorBadge = formatGyroSensorBadge(status);
    const ratioPct = Math.round(Math.max(0.4, Math.min(1.6, gyro.sensitivityY / Math.max(0.1, gyro.sensitivityX))) * 100);
    const smoothPct = Math.round(gyro.smoothing * 100);
    const liveData = live || {};
    const liveState = resolveGyroLiveSummary(gyro, liveData, status);
    const port = status?.dsuPort || gyro.dsuPort || 26760;
    const dsuListening = !!(liveData.dsuListening ?? status?.dsuListening);
    const dsuClients = liveData.dsuClientCount ?? status?.dsuClientCount ?? 0;
    const dsuErr = liveData.dsuError || status?.dsuError || "";
    const f17Slot = detectBackButtonF17Slot(gpd, draft);
    const triggerLabel = formatGyroTriggerLabel(gyro.activation);
    const isAlways = gyro.activation === "always";

    return `
      <div class="hh-card gyro-card ${!anyOn ? "is-off" : "is-on"}">
        <div class="gyro-head-row">
          <div class="gyro-title-wrap">
            <span class="hh-card-title">体感陀螺仪</span>
            <span class="hh-card-badge ${sensorBadge.live ? "live" : ""}">${esc(sensorBadge.text)}</span>
          </div>
          ${anyOn ? `<span class="cw-row-sub">零驱动直读机身 IMU · 参数实时生效</span>` : ""}
        </div>

        <div class="cw-group gyro-toggle-group">
          <div class="cw-row" style="min-height:42px;padding:8px 12px;">
            <div class="cw-row-copy">
              <span class="cw-row-title">体感模拟鼠标</span>
              <span class="cw-row-sub">给 PC 游戏用：转动掌机模拟鼠标微调准星，关闭时不占资源</span>
            </div>
            ${renderSwitch("swGyroMouse", mouseOn)}
          </div>
          <div class="cw-row" style="min-height:42px;padding:8px 12px;">
            <div class="cw-row-copy">
              <span class="cw-row-title">模拟器体感服务 (DSU)</span>
              <span class="cw-row-sub">给 Switch / WiiU 模拟器用（Ryujinx / Yuzu / Cemu / Dolphin）：通过本地 UDP 26760 输出 6 轴体感，不会移动鼠标</span>
            </div>
            ${renderSwitch("swGyroDsu", dsuOn)}
          </div>
        </div>

        ${anyOn ? `
          <div class="gyro-expand-body">
            ${mouseOn ? `
              <div class="gyro-row-block">
                <div class="gyro-behavior-row">
                  <div class="gyro-axis-left">
                    <span class="gyro-mini-label">触发方式</span>
                    ${renderSegmented("data-gyro-behavior", [
                      { value: "hold", label: "按住开启" },
                      { value: "hold_pause", label: "按住暂停" },
                      { value: "toggle", label: "单按开关" }
                    ], gyro.triggerBehavior, "compact")}
                  </div>
                  <div class="gyro-custom-bind-wrap">
                    <span class="gyro-mini-label">当前触发键</span>
                    <span class="keycap-pill gyro-keycap">${esc(triggerLabel)}</span>
                    <button id="btnRecordGyroTrigger" class="btn btn-sm ${state.gyroRecordingTrigger ? "btn-primary gyro-rec-active" : ""}" data-focusable="true">${state.gyroRecordingTrigger ? "请按手柄或键盘键... (Esc取消)" : "录制按键"}</button>
                    ${gyro.activation !== "lt" ? `<button id="btnResetGyroTrigger" class="btn btn-sm" data-focusable="true" title="重置为 LT">重置</button>` : ""}
                  </div>
                </div>

                <div class="gyro-preset-bar">
                  <span class="gyro-mini-label">快捷预设</span>
                  <div class="gyro-preset-pills">
                    ${[
                      { value: "lt", label: "LT" },
                      { value: "rt", label: "RT" },
                      { value: "lb", label: "LB" },
                      { value: "rb", label: "RB" },
                      { value: "always", label: "常开（无需按键）" }
                    ].map((opt) => `
                      <button class="pill-btn small ${gyro.activation === opt.value ? "active" : ""}" data-gyro-act="${opt.value}" data-focusable="true">${esc(opt.label)}</button>
                    `).join("")}
                    ${f17Slot ? `
                      <button class="pill-btn small gyro-f17-pill ${gyro.activation === "vk:0x80" ? "active" : ""}" data-gyro-act="vk:0x80" data-focusable="true">${esc(f17Slot)} · F17</button>
                    ` : ""}
                  </div>
                </div>

                <span class="cw-row-sub">${f17Slot
                  ? `已检测到 ${esc(f17Slot)} 背键绑定 F17（零冲突专用键），可直接一键选用或录制任意手柄 / 键盘键${isAlways ? "；当前为常开输出模式" : ""}`
                  : "支持录制任意手柄键或键盘键（含 F1–F24 / Shift 等）；推荐在上方 L4 / R4 背键绑定「F17 体感触发」"}</span>
              </div>

              <div class="gyro-slider-grid">
                <div class="gyro-slider-cell">
                  <div class="gyro-slider-label">
                    <span>灵敏度</span>
                    <strong id="gyroSensVal">${gyro.sensitivityX.toFixed(2)}×</strong>
                  </div>
                  <input id="gyroSensRange" class="hh-range gyro-range" type="range" min="0.2" max="3.5" step="0.05" value="${gyro.sensitivityX.toFixed(2)}" style="--pct:${(((gyro.sensitivityX - 0.2) / 3.3) * 100).toFixed(1)}%;" aria-label="陀螺仪灵敏度" />
                </div>
                <div class="gyro-slider-cell">
                  <div class="gyro-slider-label">
                    <span>竖轴比例</span>
                    <strong id="gyroRatioVal">${ratioPct}%</strong>
                  </div>
                  <input id="gyroRatioRange" class="hh-range gyro-range" type="range" min="0.4" max="1.6" step="0.05" value="${(ratioPct / 100).toFixed(2)}" style="--pct:${(((ratioPct / 100 - 0.4) / 1.2) * 100).toFixed(1)}%;" aria-label="陀螺仪竖轴比例" />
                </div>
                <div class="gyro-slider-cell">
                  <div class="gyro-slider-label">
                    <span>平滑滤波</span>
                    <strong id="gyroSmoothVal">${smoothPct}%</strong>
                  </div>
                  <input id="gyroSmoothRange" class="hh-range gyro-range" type="range" min="0" max="0.85" step="0.05" value="${gyro.smoothing.toFixed(2)}" style="--pct:${((gyro.smoothing / 0.85) * 100).toFixed(1)}%;" aria-label="陀螺仪平滑滤波" />
                </div>
                <div class="gyro-slider-cell">
                  <div class="gyro-slider-label">
                    <span>防抖死区</span>
                    <strong id="gyroDeadzoneVal">${gyro.deadzoneDegPerSec.toFixed(1)} °/s</strong>
                  </div>
                  <input id="gyroDeadzoneRange" class="hh-range gyro-range" type="range" min="0" max="4.0" step="0.1" value="${gyro.deadzoneDegPerSec.toFixed(1)}" style="--pct:${((gyro.deadzoneDegPerSec / 4.0) * 100).toFixed(1)}%;" aria-label="陀螺仪防抖死区" />
                </div>
              </div>

              <div class="gyro-axis-row">
                <div class="gyro-axis-left">
                  <span class="gyro-mini-label">水平映射</span>
                  ${renderSegmented("data-gyro-axis", [
                    { value: "yaw", label: "偏航 Yaw" },
                    { value: "roll", label: "横滚 Roll" },
                    { value: "combined", label: "混合" }
                  ], gyro.horizontalAxis, "compact")}
                </div>
                <div class="gyro-axis-right">
                  <button id="btnGyroInvertX" class="pill-btn small ${gyro.invertX ? "active" : ""}" data-focusable="true">反转 X</button>
                  <button id="btnGyroInvertY" class="pill-btn small ${gyro.invertY ? "active" : ""}" data-focusable="true">反转 Y</button>
                  <button id="btnGyroSwapXY" class="pill-btn small ${gyro.swapXY ? "active" : ""}" data-focusable="true">交换 X/Y</button>
                </div>
              </div>
            ` : ""}

            ${dsuOn ? `
              <div class="gyro-dsu-row">
                <div class="gyro-dsu-copy">
                  <span class="gyro-dsu-dot ${dsuListening && !dsuErr ? "live" : (dsuErr ? "err" : "")}"></span>
                  <div>
                    <span class="cw-row-title">Cemuhook DSU 服务</span>
                    <span id="gyroDsuLineText" class="cw-row-sub" style="display:block;">${esc(dsuErr ? `端口异常：${dsuErr}` : `UDP 127.0.0.1:${port} · ${dsuListening ? "已监听" : "待命"} · ${dsuClients} 客户端`)}</span>
                  </div>
                </div>
                <div class="gyro-dsu-port-wrap">
                  <label for="gyroDsuPortInput" class="gyro-mini-label">端口</label>
                  <input id="gyroDsuPortInput" class="num-mini-input gyro-port-input" type="number" min="1024" max="65535" value="${gyro.dsuPort}" aria-label="DSU UDP 端口" />
                  <button id="btnGyroDsuApply" class="btn btn-sm" data-focusable="true">应用</button>
                </div>
              </div>
            ` : ""}

            <div class="gyro-calib-footer">
              <div class="gyro-posture-strip">
                <span id="gyroLiveActBadge" class="hh-card-badge ${liveState.live ? "live" : (liveState.warn ? "warn" : "")}">${esc(liveState.text)}</span>
                <div class="gyro-posture-axes">
                  <span>偏航 <strong id="gyroLiveYaw">${formatSignedDegPerSec(liveData.yawDegPerSec)}</strong></span>
                  <span>俯仰 <strong id="gyroLivePitch">${formatSignedDegPerSec(liveData.pitchDegPerSec)}</strong></span>
                  <span>横滚 <strong id="gyroLiveRoll">${formatSignedDegPerSec(liveData.rollDegPerSec)}</strong></span>
                </div>
              </div>
              <button id="btnGyroCalibrate" class="btn btn-sm btn-primary" data-focusable="true" ${!status?.sensorAvailable || state.gyroCalibrating ? "disabled" : ""}>${state.gyroCalibrating ? "校准中..." : "平放零漂校准"}</button>
            </div>
          </div>
        ` : ""}
      </div>
    `;
  }

  function renderControlsView() {
    const snap = state.snapshot || {};
    const sys = snap.systemControl || {};
    const hw = sys.hardwareService || {};
    const settings = snap.settings || {};
    const gpd = snap.gpdController || {};
    const draft = state.gpdDraft;
    const sub = SETTINGS_SUB_TABS.includes(state.settingsSubTab) ? state.settingsSubTab : "gamepad";

    ensureGpdControllerLoaded();

    const curVer = snap.appVersion || "0.6.3";
    const upd = snap.latestUpdate;
    const hasUpd = !!(upd && upd.hasUpdate);
    const mirrorInfo = resolveMirrorInfo(settings.pluginDownloadMirrorPrefix);
    const comps = snap.components || [];
    const customExts = snap.customExtensions || [];
    const plugins = snap.plugins || [];
    const activeSlot = settings.activeOptiScalerSlot || "OptiScalerNightly";
    const userDataDir = snap.userDataDirectory || getParentDirPath(snap.settingsFilePath, "C:\\Users\\***\\AppData\\Local\\AllyDeck");
    const logsDir = snap.logDirectory || `${userDataDir}\\logs`;

    const navIcons = {
      gamepad: `<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><rect x="2" y="6" width="20" height="12" rx="5"></rect><path d="M7 12h4M9 10v4"></path><circle cx="15.5" cy="11" r="0.9" fill="currentColor"></circle><circle cx="17.5" cy="13" r="0.9" fill="currentColor"></circle></svg>`,
      system: `<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="3"></circle><path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 1.82.33H9a1.65 1.65 0 0 0 1-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82V9c.26.6.85 1 1.51 1H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z"></path></svg>`,
      components: `<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><polygon points="12 2 2 7 12 12 22 7 12 2"></polygon><polyline points="2 17 12 22 22 17"></polyline><polyline points="2 12 12 17 22 12"></polyline></svg>`,
      about: `<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M21 12a9 9 0 1 1-2.64-6.36"></path><polyline points="21 3 21 9 15 9"></polyline></svg>`,
      community: `<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M20.84 4.61a5.5 5.5 0 0 0-7.78 0L12 5.67l-1.06-1.06a5.5 5.5 0 0 0-7.78 7.78l1.06 1.06L12 21.23l7.78-7.78 1.06-1.06a5.5 5.5 0 0 0 0-7.78z"></path></svg>`
    };

    const navItems = [
      { id: "gamepad", label: "手柄与按键", desc: "背键 · 陀螺仪 · 菜单键" },
      { id: "system", label: "外观与系统", desc: "布局 · 主题 · 电源偏好" },
      { id: "components", label: "组件与许可", desc: "驱动 · 超分内核 · MIT" },
      { id: "about", label: "更新与诊断", desc: "版本 · 镜像 · 按键抓包", dot: hasUpd },
      { id: "community", label: "社区与支持", desc: "开源仓库 · 作者主页" }
    ];

    let paneHtml = "";

    if (sub === "gamepad") {
      const consoleButtons = Array.isArray(settings.consoleGamepadCombo?.buttons) ? settings.consoleGamepadCombo.buttons : ["BACK", "LB"];
      const qamButtons = Array.isArray(settings.qamGamepadCombo?.buttons) ? settings.qamGamepadCombo.buttons : ["BACK", "RB"];
      const osdButtons = Array.isArray(settings.osdGamepadCombo?.buttons) ? settings.osdGamepadCombo.buttons : ["BACK", "Y"];
      const insButtons = Array.isArray(settings.insertGamepadCombo?.buttons) ? settings.insertGamepadCombo.buttons : ["BACK", "START"];
      const interceptOsk = settings.interceptPhysicalOskButton !== false;
      const interceptMenuBtn = settings.interceptPhysicalMenuButton !== false;
      const interceptGuideBtn = !!settings.interceptGuideMenuButton;
      const dirtyGpd = hasPendingGpdChanges(gpd, draft);
      const displayModel = getDisplayModel();
      const hasGpdBackKeys = supportsGpdBackKeysUi(gpd);
      const qamHotkeyText = settings.qamHotkey?.displayText || "Ctrl + Alt + O";

      paneHtml = `
        <div class="settings-section-head">
          <div>
            <h2>手柄与按键</h2>
            <p>自定义实体背键映射、马达震动强度与机身快捷键行为</p>
          </div>
          <span class="hh-card-badge ${gpd.connected ? "live" : ""}">${hasGpdBackKeys
            ? (gpd.connected ? `已连接 · FW X${gpd.firmwareX || "?"}${gpd.firmwareK ? ` / K${gpd.firmwareK}` : ""}` : "未检测到手柄")
            : "通用兼容模式"}</span>
        </div>

        ${hasGpdBackKeys ? `
        <div class="hh-card">
          <div class="hh-card-head">
            <span class="hh-card-title">L4 / R4 实体背键与马达震动</span>
            <div style="display:flex;align-items:center;gap:6px;">
              <button id="btnResetGpdFactory" class="btn btn-sm" data-focusable="true" ${!gpd.connected || state.gpdSaving ? "disabled" : ""} title="清空 L4/R4 映射并恢复原厂震动与死区">恢复原厂</button>
              <button id="btnReadGpd" class="btn btn-sm" data-focusable="true" ${state.gpdSaving ? "disabled" : ""}>刷新读取</button>
              <button id="btnSaveGpd" class="btn btn-sm btn-primary" data-focusable="true" ${!gpd.connected || state.gpdSaving ? "disabled" : ""}>${state.gpdSaving ? "写入中..." : (dirtyGpd ? "应用修改到手柄" : "应用到手柄")}</button>
            </div>
          </div>

          <div class="settings-backkey-grid">
            <div class="backkey-slot-row">
              <div class="backkey-slot-meta">
                <strong>L4 左背键</strong>
                <span>硬件当前：${esc(gpd.l4KeyLabel || "未映射")}</span>
              </div>
              <div class="comp-actions">
                <span id="l4SlotBadge" class="pill-badge">${esc(resolveBackSlotLabel(draft.l4Key, draft.l4Combo))}</span>
                <button id="btnPickL4" class="btn btn-sm" data-focusable="true">修改 ▸</button>
              </div>
            </div>
            <div class="backkey-slot-row">
              <div class="backkey-slot-meta">
                <strong>R4 右背键</strong>
                <span>硬件当前：${esc(gpd.r4KeyLabel || "未映射")}</span>
              </div>
              <div class="comp-actions">
                <span id="r4SlotBadge" class="pill-badge">${esc(resolveBackSlotLabel(draft.r4Key, draft.r4Combo))}</span>
                <button id="btnPickR4" class="btn btn-sm" data-focusable="true">修改 ▸</button>
              </div>
            </div>
          </div>

          <div class="cw-group" style="margin-top:10px;">
            <div class="cw-row" style="min-height:42px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">马达震动强度</span>
                <span class="cw-row-sub">写入手柄主板固件，游戏内实时生效</span>
              </div>
              ${renderSegmented("data-gpd-rumble", [
                { value: "0", label: "关闭" },
                { value: "1", label: "柔和" },
                { value: "2", label: "强劲" }
              ], String(draft.rumble), "compact")}
            </div>
          </div>
        </div>
        ` : `
        <div class="hh-card compat-fallback-card">
          <div class="hh-card-head">
            <span class="hh-card-title">机身背键与主板震动</span>
            <span class="hh-card-badge">通用兼容模式</span>
          </div>
          <p class="compat-fallback-copy">当前机型（${esc(displayModel)}）暂未接入厂商背键协议，超分 / 功耗 / 悬浮窗 / 陀螺仪 / 侧栏与插件均可正常使用。</p>
          <div class="compat-fallback-actions">
            <button class="btn btn-sm btn-primary" data-run-hw-probe="true" data-focusable="true">运行只读探针</button>
            <button id="btnCopyCompatDiag" class="btn btn-sm" data-focusable="true">复制诊断帮助适配</button>
            <button id="btnReadGpd" class="btn btn-sm" data-focusable="true" ${state.gpdSaving ? "disabled" : ""}>仍尝试读取 GPD V2</button>
          </div>
        </div>
        `}

        <div class="hh-card">
          <div class="hh-card-head">
            <span class="hh-card-title">机身按键</span>
            <button id="btnTestOsk" class="btn btn-sm btn-primary" data-focusable="true">呼出屏幕键盘</button>
          </div>

          <div class="cw-group">
            <div class="cw-row" style="min-height:42px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">机身切换鼠标键呼出侧栏</span>
                <span class="cw-row-sub">短按机身切换鼠标键直接呼出或收起 AllyDeck 快捷侧栏，不占用手柄 Menu 键</span>
              </div>
              ${renderSwitch("swPhysicalMenuQam", interceptMenuBtn)}
            </div>
            <div class="cw-row" style="min-height:44px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">自定义侧栏快捷键</span>
                <span class="cw-row-sub">适配 Win Max 3 / Ally / Legion Go 等任意掌机：点「按一下学习」后按下机身快捷键、键盘组合键或手柄组合键（至少 2 键，如 View + RB）即可呼出侧栏</span>
              </div>
              <div class="qam-learn-controls">
                <span id="qamHotkeyPill" class="pill-badge blue">${esc(qamHotkeyText)}</span>
                ${qamButtons.length ? `<span id="qamGamepadPill" class="pill-badge blue">手柄 ${esc(qamButtons.join(" + "))}</span>` : ""}
                <button id="btnLearnQamKey" class="btn btn-sm ${state.learningQamKey ? "btn-primary" : ""}" data-focusable="true">${state.learningQamKey ? `请按键盘或手柄 (${state.learnQamSecLeft || 6}s)...` : "按一下学习"}</button>
                <button id="btnResetQamKey" class="btn btn-sm" data-focusable="true" title="恢复默认 Ctrl + Alt + O">重置</button>
              </div>
            </div>
            <div class="cw-row" style="min-height:42px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">机身键盘键呼出屏幕键盘</span>
                <span class="cw-row-sub">按下机身键盘键时呼出 Windows 触摸与手柄虚拟键盘</span>
              </div>
              ${renderSwitch("swInterceptOsk", interceptOsk)}
            </div>
            <div class="cw-row" style="min-height:42px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">侧栏开启时屏蔽游戏后台手柄</span>
                <span class="cw-row-sub">操作快捷侧栏时隔离游戏端手柄响应，避免菜单与游戏画面同时误触</span>
              </div>
              ${renderSwitch("swMuteGameGamepad", !!settings.muteGameGamepadInOverlay)}
            </div>
          </div>
        </div>

        ${renderGyroConsoleCard(getGyroSettings(), snap.gyroStatus || {}, state.gyroLive, gpd, draft)}

        <div class="cw-group settings-disclosure-card">
          <button id="btnToggleControlsAdv" class="cw-disclosure-btn" data-focusable="true">
            <span>高级：组合快捷键、键盘热键、死区与 F14–F16</span>
            <span style="display:inline-flex;align-items:center;gap:8px;">
              <span class="cw-disclosure-summary">死区 L ${draft.leftDeadzone} / R ${draft.rightDeadzone} · ${state.controlsAdvancedOpen ? "收起" : "展开"}</span>
              ${svgIcon("chevron")}
            </span>
          </button>
          ${state.controlsAdvancedOpen ? `
            <div class="cw-disclosure-body" style="padding:10px 12px;display:flex;flex-direction:column;gap:10px;">
              <div style="display:flex;align-items:center;justify-content:space-between;gap:8px;">
                <span class="cw-row-sub">自定义手柄组合键快速呼出主界面、侧栏、悬浮窗与超分菜单</span>
                <button id="btnResetGamepadCombos" class="btn btn-sm" data-focusable="true">恢复默认组合键</button>
              </div>
              <div class="hotkey-list">
                <div class="hotkey-row">
                  <div class="cw-row-title">打开主界面</div>
                  <div class="comp-actions">
                    ${renderKeycaps(consoleButtons)}
                    <button id="btnRecordConsoleCombo" class="btn btn-sm" data-focusable="true">${state.recordingTarget === "console" ? "请按键..." : "录制"}</button>
                    <button id="btnClearConsoleCombo" class="btn btn-sm" data-focusable="true" ${consoleButtons.length === 0 ? "disabled" : ""}>清除</button>
                  </div>
                </div>
                <div class="hotkey-row">
                  <div class="cw-row-title">呼出快捷侧栏</div>
                  <div class="comp-actions">
                    ${renderKeycaps(qamButtons)}
                    <button id="btnRecordQamCombo" class="btn btn-sm" data-focusable="true">${state.recordingTarget === "qam" ? "请按键..." : "录制"}</button>
                    <button id="btnClearQamCombo" class="btn btn-sm" data-focusable="true" ${qamButtons.length === 0 ? "disabled" : ""}>清除</button>
                  </div>
                </div>
                <div class="hotkey-row">
                  <div class="cw-row-title">切换性能悬浮窗</div>
                  <div class="comp-actions">
                    ${renderKeycaps(osdButtons)}
                    <button id="btnRecordOsdCombo" class="btn btn-sm" data-focusable="true">${state.recordingTarget === "osd" ? "请按键..." : "录制"}</button>
                    <button id="btnClearOsdCombo" class="btn btn-sm" data-focusable="true" ${osdButtons.length === 0 ? "disabled" : ""}>清除</button>
                  </div>
                </div>
                <div class="hotkey-row">
                  <div class="cw-row-title">呼出游戏内超分菜单</div>
                  <div class="comp-actions">
                    ${renderKeycaps(insButtons)}
                    <button id="btnRecordInsCombo" class="btn btn-sm" data-focusable="true">${state.recordingTarget === "insert" ? "请按键..." : "录制"}</button>
                    <button id="btnClearInsCombo" class="btn btn-sm" data-focusable="true" ${insButtons.length === 0 ? "disabled" : ""}>清除</button>
                  </div>
                </div>
              </div>
              <div class="cw-group">
                <div class="cw-row" style="min-height:40px;padding:8px 12px;">
                  <div class="cw-row-copy">
                    <span class="cw-row-title">手柄 Menu / Guide 键呼出侧栏</span>
                    <span class="cw-row-sub">默认关闭；开启后单独短按手柄 Menu / Guide 键也可呼出侧栏（保留长按与组合键功能）</span>
                  </div>
                  ${renderSwitch("swInterceptGuideBtn", interceptGuideBtn)}
                </div>
                <div class="cw-row" style="min-height:40px;padding:8px 12px;">
                  <div class="cw-row-copy">
                    <span class="cw-row-title">启用背键快捷热键 (F14–F16)</span>
                    <span class="cw-row-sub">开启后可将固件 F14/F15/F16 背键映射为切换悬浮窗、超分菜单或主界面</span>
                  </div>
                  ${renderSwitch("swBackButtonHotkeys", !!settings.enableBackButtonHotkeys)}
                </div>
                <div class="cw-row" style="min-height:40px;padding:8px 12px;">
                  <div class="cw-row-copy">
                    <span class="cw-row-title">左 / 右摇杆中心死区 (-10..10)</span>
                    <span class="cw-row-sub">调整后点击上方「应用修改到手柄」写入固件</span>
                  </div>
                  <div style="display:flex;align-items:center;gap:5px;">
                    <button id="btnGpdLdzDec" class="step-btn" data-focusable="true">L−</button>
                    <span style="font-size:11.5px;min-width:26px;text-align:center;font-weight:700;">${draft.leftDeadzone}</span>
                    <button id="btnGpdLdzInc" class="step-btn" data-focusable="true">L+</button>
                    <button id="btnGpdRdzDec" class="step-btn" data-focusable="true">R−</button>
                    <span style="font-size:11.5px;min-width:26px;text-align:center;font-weight:700;">${draft.rightDeadzone}</span>
                    <button id="btnGpdRdzInc" class="step-btn" data-focusable="true">R+</button>
                  </div>
                </div>
                <div class="cw-row" style="min-height:40px;padding:8px 12px;">
                  <span class="cw-row-title">键盘全局热键</span>
                  <div style="display:flex;gap:6px;flex-wrap:wrap;justify-content:flex-end;">
                    <button id="btnHotkeyConsole" class="btn btn-sm" data-focusable="true">主界面: ${esc(settings.consoleHotkey?.displayText || "Ctrl+Shift+O")}</button>
                    <button id="btnHotkeyQam" class="btn btn-sm" data-focusable="true">侧栏: ${esc(settings.qamHotkey?.displayText || "Ctrl+Alt+O")}</button>
                    <button id="btnHotkeyOsd" class="btn btn-sm" data-focusable="true">OSD: ${esc(settings.osdHotkey?.displayText || "Ctrl+Alt+M")}</button>
                    <button id="btnHotkeyIns" class="btn btn-sm" data-focusable="true">菜单: ${esc(settings.insertHotkey?.displayText || "Ctrl+Alt+I")}</button>
                  </div>
                </div>
              </div>
            </div>
          ` : ""}
        </div>
      `;
    } else if (sub === "system") {
      const curTheme = normalizeUiTheme(settings.uiTheme);
      const curLayout = settings.uiLayout === "cockpit" ? "cockpit" : "bento";
      const curLangPref = window.HD_I18N
        ? window.HD_I18N.normalizePref(settings.uiLanguage || "auto")
        : (settings.uiLanguage || "auto");
      const curTdp = settings.currentTdpWatts || 40;
      const customPresets = (settings.customTdpPresets && settings.customTdpPresets.length)
        ? settings.customTdpPresets
        : [10, 15, 20, 25, 30, 45, 60];
      const hasCurrentPreset = customPresets.includes(curTdp);

      paneHtml = `
        <div class="settings-section-head">
          <div>
            <h2>外观与系统</h2>
            <p>切换掌机大磁贴与桌面仪表盘布局、深浅配色以及全局启动和电源策略</p>
          </div>
          <span class="hh-card-badge ${hw.serviceRunning ? "live" : ""}">${hw.serviceRunning ? `PawnIO v${hw.daemonVersion || 5}` : "标准用户态"}</span>
        </div>

        <div class="hh-card">
          <div class="hh-card-head">
            <span class="hh-card-title">外观与布局</span>
            <span class="hh-card-badge">主控台与侧栏实时同步</span>
          </div>
          <div class="style-studio-label">1. 首页布局形态</div>
          <div class="layout-choice-grid">
            ${UI_LAYOUTS.map((l) => `
              <button class="layout-choice-card ${curLayout === l.id ? "active" : ""}" data-ui-layout="${l.id}" data-focusable="true">
                <div class="layout-choice-head">
                  <strong>${esc(l.label)}</strong>
                  <span class="hh-card-badge ${curLayout === l.id ? "live" : ""}">${curLayout === l.id ? "当前使用" : "点击切换"}</span>
                </div>
                <span class="layout-choice-desc">${esc(l.desc)}</span>
              </button>
            `).join("")}
          </div>

          <div class="style-studio-label" style="margin-top:11px;">2. 主题配色方案</div>
          <div class="theme-choice-grid">
            ${UI_THEMES.map((t) => `
              <button class="theme-choice-card skin-swatch-btn ${curTheme === t.id ? "active" : ""}" data-ui-theme="${t.id}" data-focusable="true">
                <span class="skin-dot ${t.id}"></span>
                <div class="theme-choice-copy">
                  <strong>${esc(t.label)}</strong>
                  <span>${esc(t.desc)}</span>
                </div>
              </button>
            `).join("")}
          </div>

          <div class="style-studio-label" style="margin-top:11px;">3. 界面语言</div>
          <div class="lang-choice-grid">
            ${UI_LANGUAGES.map((l) => `
              <button class="lang-choice-card ${curLangPref === l.id ? "active" : ""}" data-ui-lang="${l.id}" data-focusable="true">
                <div class="layout-choice-head">
                  <strong${l.noI18nLabel ? ` data-no-i18n="true"` : ""}>${esc(l.label)}</strong>
                  <span class="hh-card-badge ${curLangPref === l.id ? "live" : ""}">${curLangPref === l.id ? "当前使用" : "点击切换"}</span>
                </div>
                <span class="layout-choice-desc">${esc(l.desc)}</span>
              </button>
            `).join("")}
          </div>
        </div>

        <div class="hh-card">
          <div class="hh-card-head">
            <span class="hh-card-title">电源与系统偏好</span>
          </div>
          <div class="cw-group">
            ${renderPowerControlSwitchRow(false)}

${isPowerControlEnabled() ? `
            <div class="cw-row" style="min-height:46px;padding:9px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">插拔电自动切换 TDP</span>
                <span class="cw-row-sub">离电续航 ${settings.batteryTdpWatts || 25}W · 外接电源 ${settings.acTdpWatts || 55}W</span>
              </div>
              <div style="display:flex;align-items:center;gap:5px;">
                <button id="btnBatTdpDec" class="step-btn" data-focusable="true" title="离电 −1W">电−</button>
                <button id="btnBatTdpInc" class="step-btn" data-focusable="true" title="离电 +1W">电+</button>
                <button id="btnAcTdpDec" class="step-btn" data-focusable="true" title="插电 −1W">AC−</button>
                <button id="btnAcTdpInc" class="step-btn" data-focusable="true" title="插电 +1W">AC+</button>
                ${renderSwitch("swPowerLinkage", !!settings.powerLinkageEnabled)}
              </div>
            </div>

            <div class="cw-row" style="min-height:42px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">快捷瓦数档位收藏（当前 ${curTdp}W）</span>
                <span class="cw-row-sub">常用档位：${customPresets.map((w) => `${w}W`).join(" · ")}</span>
              </div>
              <div style="display:flex;gap:6px;">
                ${!hasCurrentPreset
                  ? `<button id="btnAddTdpPreset" class="pill-btn small active" data-focusable="true">+ 收藏 ${curTdp}W</button>`
                  : (customPresets.length > 1 ? `<button id="btnDelTdpPreset" class="pill-btn small" data-focusable="true">− 移除 ${curTdp}W</button>` : `<span class="hh-card-badge">已收藏</span>`)}
              </div>
            </div>

` : ""}

            <div class="cw-row" style="min-height:42px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">开机静默自启</span>
                <span class="cw-row-sub">随 Windows 登录自动启动并最小化驻留系统托盘</span>
              </div>
              ${renderSwitch("setStartup", !!settings.launchAtWindowsStartup)}
            </div>

            <div class="cw-row" style="min-height:42px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">启动时默认全屏掌机模式</span>
                <span class="cw-row-sub">呼出主控台时直接以全屏大视图呈现，便于手柄直达</span>
              </div>
              ${renderSwitch("setFullscreenBoot", !!settings.launchConsoleFullscreen)}
            </div>

            <div class="cw-row" style="min-height:46px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">管理员权限运行 <span class="hh-card-badge ${snap.isElevated ? "live" : ""}" style="margin-left:4px;">${snap.isElevated ? "当前管理员" : "标准权限"}</span></span>
                <span class="cw-row-sub">标准权限可流畅配合 Steam 大屏幕使用；游玩高权限游戏时可点右侧临时提权穿透</span>
              </div>
              <div style="display:flex;align-items:center;gap:6px;">
                ${!snap.isElevated ? `<button id="btnRelaunchAdmin" class="btn btn-sm btn-primary" data-focusable="true">临时提权重启</button>` : ""}
                ${renderSwitch("swRunAsAdmin", !!settings.runAsAdministrator)}
              </div>
            </div>

            <div class="cw-row" style="min-height:42px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">后台自动注入 OptiScaler</span>
                <span class="cw-row-sub">检测游戏库中的受支持作品并按推荐超分配置自动部署</span>
              </div>
              <div style="display:flex;align-items:center;gap:6px;">
                <button id="btnRunAutoInject" class="btn btn-sm" data-focusable="true">立即扫描</button>
                ${renderSwitch("setAutoInject", !!settings.backgroundAutoInjectEnabled)}
              </div>
            </div>

            <div class="cw-row" style="min-height:42px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">配置文件与维护</span>
                <span class="cw-row-sub">管理 Win11 窗口化 VRR、硬件服务与本地 JSON 配置</span>
              </div>
              <div style="display:flex;gap:6px;flex-wrap:wrap;justify-content:flex-end;">
                <button id="btnSysEnableVrr" class="pill-btn small ${snap.vrrWindowedEnabled ? "active" : ""}" data-focusable="true">${snap.vrrWindowedEnabled ? "窗口化 VRR 已开" : "开启窗口化 VRR"}</button>
                ${hw.gpdServiceExists ? `<button id="btnToggleGpdSvc" class="pill-btn small" data-focusable="true">${hw.gpdServiceRunning ? "暂停 GPDTools" : "恢复 GPDTools"}</button>` : ""}
                <button id="btnOpenSettingsJson" class="pill-btn small" data-focusable="true">编辑 JSON</button>
                <button id="btnReloadSettingsJson" class="pill-btn small" data-focusable="true">重载配置</button>
              </div>
            </div>
          </div>
        </div>
      `;
    } else if (sub === "components") {
      const hasOptiInstalled = comps.some((c) => (c.slot === "OptiScalerNightly" || c.slot === "OptiScalerStable") && c.isInstalled);
      paneHtml = `
        <div class="settings-section-head">
          <div>
            <h2>组件与许可</h2>
            <p>查看 AllyDeck 使用的底层驱动、开源超分组件状态与开源协议致谢</p>
          </div>
          <div style="display:flex;gap:6px;">
            <button id="btnOpenComponentsDir" class="btn btn-sm" data-focusable="true">打开组件目录</button>
            <button id="btnRefreshComps" class="btn btn-sm btn-primary" data-focusable="true">检查组件更新</button>
          </div>
        </div>

        <div class="hh-card">
          <div class="hh-card-head">
            <span class="hh-card-title">硬件控制驱动</span>
            <span class="hh-card-badge ${hw.smuReady && hw.serviceRunning ? "live" : ""}">${hw.smuReady && hw.serviceRunning ? "直控已就绪" : "待启用"}</span>
          </div>
          <div class="cw-group">
            <div class="cw-row" style="min-height:48px;padding:9px 12px;">
              <div class="cw-row-copy">
                <div style="display:flex;align-items:center;gap:7px;flex-wrap:wrap;">
                  <span class="cw-row-title">PawnIO 内核驱动</span>
                  <span class="pill-badge ${hw.smuReady ? "live" : "warn"}">${hw.smuReady ? "已加载" : "未就绪"}</span>
                  <span class="comp-license-pill">BSD-2-Clause</span>
                </div>
                <span class="cw-row-sub">微软签名安全内核模块，负责读写 AMD Strix Halo SMU 功耗寄存器与 EC 双风扇通道</span>
              </div>
              <div class="comp-actions">
                <button id="btnOpenPawnIo" class="btn btn-sm" data-focusable="true">驱动主页 ↗</button>
                ${!hw.smuReady ? `<button id="btnRetryPawnIoSvc" class="btn btn-sm btn-primary" data-focusable="true">启用驱动</button>` : ""}
              </div>
            </div>
            <div class="cw-row" style="min-height:48px;padding:9px 12px;">
              <div class="cw-row-copy">
                <div style="display:flex;align-items:center;gap:7px;flex-wrap:wrap;">
                  <span class="cw-row-title">HaloDeckHardwareSvc (v${hw.daemonVersion || 5})</span>
                  <span class="pill-badge ${hw.serviceRunning ? "live" : "warn"}">${hw.serviceRunning ? "运行中" : "未启动"}</span>
                  <span class="comp-license-pill">MIT</span>
                </div>
                <span class="cw-row-sub">本地安全管道硬件守护进程，免 UAC 弹窗执行 8–120W 功耗调节、温控曲线与 ETW 帧率采样</span>
              </div>
              <div class="comp-actions">
                <button id="btnInstallHwSvc" class="btn btn-sm ${hw.serviceRunning ? "" : "btn-primary"}" data-focusable="true">${hw.serviceRunning ? "检查 / 重连" : "一键启用"}</button>
              </div>
            </div>
          </div>
        </div>

        <div class="hh-card">
          <div class="hh-card-head">
            <span class="hh-card-title">超分与帧生成开源组件</span>
            ${renderSegmented("data-active-slot", [
              { value: "OptiScalerNightly", label: "默认 Nightly v10+" },
              { value: "OptiScalerStable", label: "默认 Stable v0.9.4" }
            ], activeSlot, "compact")}
          </div>

          <div class="cw-group">
            ${comps.map((c) => {
              const fallbackMeta = COMPONENT_LICENSE_META[c.slot] || { license: "MIT", author: "Open Source", url: c.repoSlug ? `https://github.com/${c.repoSlug}` : "" };
              const license = c.license || fallbackMeta.license;
              const homepageUrl = c.homepageUrl || fallbackMeta.url;
              const pct = state.progressBySlot[c.slot];
              const statusTag = c.isInstalled
                ? (c.hasUpdate ? `<span class="pill-badge warn">可更新 ${esc(c.latestVersion || "")}</span>` : `<span class="pill-badge live">已安装</span>`)
                : `<span class="pill-badge">未安装</span>`;
              const displayTitle = c.slot === "MfgUnlocker"
                ? "MFG Unlocker (by dashdogy)"
                : c.slot === "Fakenvapi"
                  ? "Fakenvapi (by FakeMichau)"
                  : c.displayName;
              return `
                <div class="cw-row" style="min-height:50px;padding:9px 12px;">
                  <div class="cw-row-copy">
                    <div style="display:flex;align-items:center;gap:7px;flex-wrap:wrap;">
                      <span class="cw-row-title">${esc(displayTitle)}</span>
                      ${statusTag}
                      <span class="comp-license-pill">${esc(license)}</span>
                      ${c.slot === activeSlot ? `<span class="pill-badge blue">默认内核</span>` : ""}
                    </div>
                    <span class="cw-row-sub">本地：${esc(c.installedVersion || "未安装")} · 最新：${esc(c.latestVersion || "待查询")}${c.repoSlug ? ` · ${esc(c.repoSlug)}` : ""}</span>
                    ${c.description ? `<span class="comp-desc">${esc(c.description)}</span>` : ""}
                  </div>
                  <div class="comp-actions">
                    ${typeof pct === "number" && pct > 0 && pct < 100
                      ? `<div class="comp-progress"><div class="comp-progress-fill" style="width:${pct}%"></div></div>`
                      : ""}
                    ${homepageUrl ? `<button class="btn btn-sm" data-open-url="${esc(homepageUrl)}" data-focusable="true">主页 ↗</button>` : ""}
                    <button class="btn btn-sm" data-import-comp="${esc(c.slot)}" data-focusable="true">离线包</button>
                    <button class="btn btn-sm btn-primary" data-install-comp="${esc(c.slot)}" data-focusable="true">
                      ${c.isInstalled ? (c.hasUpdate ? "升级" : "重装") : "下载"}
                    </button>
                  </div>
                </div>
              `;
            }).join("")}

            <div class="cw-row" style="min-height:46px;padding:8px 12px;">
              <div class="cw-row-copy">
                <div style="display:flex;align-items:center;gap:7px;flex-wrap:wrap;">
                  <span class="cw-row-title">FSR 4.1.2 INT8 运行时</span>
                  <span class="pill-badge ${hasOptiInstalled ? "live" : ""}">${hasOptiInstalled ? "已内置" : "随内核部署"}</span>
                  <span class="comp-license-pill">AMD FidelityFX · MIT</span>
                </div>
                <span class="cw-row-sub">面向 RDNA 3.5 / 8060S 的 INT8 量化超分管线，随 OptiScaler 注入目录自动部署</span>
              </div>
              <button class="btn btn-sm" data-open-url="https://github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK" data-focusable="true">主页 ↗</button>
            </div>

            <div class="cw-row" style="min-height:46px;padding:8px 12px;">
              <div class="cw-row-copy">
                <div style="display:flex;align-items:center;gap:7px;flex-wrap:wrap;">
                  <span class="cw-row-title">XeSS / XeFG 帧生成库</span>
                  <span class="pill-badge ${hasOptiInstalled ? "live" : ""}">${hasOptiInstalled ? "已内置" : "随内核部署"}</span>
                  <span class="comp-license-pill">Intel XeSS SDK · MIT</span>
                </div>
                <span class="cw-row-sub">Intel XeSS 2.0 超分与 XeFG 2X–4X 帧生成动态库（libxess.dll / libxess_fg.dll）</span>
              </div>
              <button class="btn btn-sm" data-open-url="https://github.com/intel/xess" data-focusable="true">主页 ↗</button>
            </div>
          </div>
        </div>

        <div class="hh-card">
          <div class="hh-card-head">
            <span class="hh-card-title">自定义附加 DLL / ASI 扩展</span>
            <button id="btnImportExt" class="btn btn-sm" data-focusable="true">+ 导入扩展文件</button>
          </div>
          <div class="cw-group">
            ${customExts.length === 0 ? `
              <div class="cw-row" style="min-height:42px;padding:8px 12px;">
                <div class="cw-row-copy">
                  <span class="cw-row-title">暂无自定义扩展</span>
                  <span class="cw-row-sub">支持导入第三方 DLL / ASI 插件，在注入游戏时随主内核自动同步加载</span>
                </div>
              </div>
            ` : customExts.map((ext) => `
              <div class="cw-row" style="min-height:42px;padding:8px 12px;">
                <div class="cw-row-copy">
                  <span class="cw-row-title">${esc(ext.fileName)}</span>
                  <span class="cw-row-sub">${Math.round((ext.sizeBytes || 0) / 1024)} KB</span>
                </div>
                <div class="comp-actions">
                  ${renderSwitch(`ext_${esc(ext.fileName)}`, !!ext.enabled)}
                  <button class="btn btn-sm btn-danger-soft" data-delete-ext="${esc(ext.fileName)}" data-focusable="true">删除</button>
                </div>
              </div>
            `).join("")}
          </div>
        </div>
      `;
    } else if (sub === "about") {
      const prog = state.appUpdateProgress;
      const autoCheckOn = settings.autoCheckUpdatesOnStartup !== false;
      const showCustomRow = state.mirrorCustomOpen || mirrorInfo.id === "custom";
      const customDraftVal = state.mirrorCustomDraft || (mirrorInfo.id === "custom" ? mirrorInfo.prefix : "");
      const vramMb = snap.dedicatedVramMb > 0 ? snap.dedicatedVramMb : (sys.vramTotalMb || 16384);
      const vramTotalGb = (vramMb / 1024).toFixed(0);
      const installedCompsCount = comps.filter((c) => c.isInstalled).length;
      const enabledPluginsCount = plugins.filter((p) => p.enabled && p.isValid).length;

      paneHtml = `
        <div class="settings-section-head">
          <div>
            <h2>更新与诊断</h2>
            <p>版本更新、全局下载线路配置、问题反馈与实体按键抓包诊断</p>
          </div>
        </div>

        <div class="hh-card about-brand-card ${state.mirrorDropdownOpen ? "has-open-menu" : ""}">
          <div class="about-brand-row">
            <div class="about-brand-left">
              <div class="about-brand-icon" aria-hidden="true">
                <svg viewBox="0 0 24 24" width="24" height="24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">
                  <polygon points="12 2 20.5 7 20.5 17 12 22 3.5 17 3.5 7"></polygon>
                  <circle cx="12" cy="12" r="3.4"></circle>
                </svg>
              </div>
              <div>
                <div style="display:flex;align-items:center;gap:8px;flex-wrap:wrap;">
                  <strong class="about-brand-name">AllyDeck</strong>
                  <span class="hh-card-badge">v${esc(curVer)}</span>
                  ${hasUpd
                    ? `<span class="hh-card-badge live">发现新版 v${esc(upd.latestVersion)}${upd.isPrerelease ? " RC" : ""}</span>`
                    : (upd ? `<span class="hh-card-badge live">已是最新版本</span>` : `<span class="hh-card-badge">点击检查更新</span>`)}
                </div>
                <span class="cw-row-sub">AMD 掌机全能控制中心 · GPD Win 5 满血特调 · 完整保留本地配置原地升级</span>
              </div>
            </div>
            <div style="display:flex;align-items:center;gap:6px;flex-wrap:wrap;justify-content:flex-end;">
              <button id="btnCheckAppUpdate" class="btn btn-sm ${hasUpd ? "" : "btn-primary"}" data-focusable="true" ${state.appUpdateChecking ? "disabled" : ""}>${state.appUpdateChecking ? "检查中..." : "立即检查更新"}</button>
              ${hasUpd && upd.downloadUrl && canSelfUpdateApp() ? `<button id="btnApplyAppUpdate" class="btn btn-sm btn-primary" data-focusable="true" ${prog ? "disabled" : ""}>${prog ? (prog.status === "applying" ? "正在更新..." : `下载中 ${Math.round(prog.percent || 0)}%`) : `一键更新 v${esc(upd.latestVersion)}`}</button>` : ""}
              ${hasUpd && upd.htmlUrl ? `<button id="btnOpenUpdateNotes" class="btn btn-sm" data-focusable="true">更新日志 ↗</button>` : ""}
            </div>
          </div>

          <div class="cw-group mirror-group" style="margin-top:10px;">
            <div class="cw-row mirror-picker-row" style="min-height:46px;padding:9px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">下载加速线路</span>
                <span class="cw-row-sub">全局共享于应用更新、核心组件与社区插件下载，连接超时自动回退直连</span>
              </div>
              <div class="custom-select-wrap">
                <button id="btnMirrorSelect" class="custom-select-trigger ${state.mirrorDropdownOpen ? "is-open" : ""}" data-focusable="true" aria-expanded="${state.mirrorDropdownOpen}">
                  <span>${esc(mirrorInfo.label)}</span>
                  <svg viewBox="0 0 16 16" width="12" height="12" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><polyline points="4 6 8 10 12 6"></polyline></svg>
                </button>
                ${state.mirrorDropdownOpen ? `
                  <div class="custom-select-menu" role="listbox">
                    ${MIRROR_PRESETS.map((p) => {
                      const isSel = mirrorInfo.id === p.id;
                      return `
                        <button class="custom-select-option ${isSel ? "active" : ""}" data-mirror-preset="${esc(p.id)}" data-focusable="true" role="option" aria-selected="${isSel}">
                          <div class="custom-select-opt-copy">
                            <strong>${esc(p.label)}</strong>
                            <span>${esc(p.desc)}</span>
                          </div>
                          ${isSel ? `<span class="custom-select-check">✓</span>` : ""}
                        </button>
                      `;
                    }).join("")}
                  </div>
                ` : ""}
              </div>
            </div>

            ${showCustomRow ? `
              <div class="mirror-custom-row">
                <input id="settingsMirrorCustomInput" class="plugin-text-input" type="text" placeholder="请输入 HTTPS 镜像前缀，如 https://gh-proxy.com/" value="${esc(customDraftVal)}" />
                <button id="btnSaveSettingsMirror" class="btn btn-sm btn-primary" data-focusable="true">保存前缀</button>
                <button id="btnCancelSettingsMirror" class="btn btn-sm" data-focusable="true">取消</button>
              </div>
            ` : ""}

            <div class="cw-row" style="min-height:42px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">更新通道</span>
                <span class="cw-row-sub">正式版稳定可靠；测试版 (-rc) 可抢先体验最新功能与硬件适配</span>
              </div>
              ${renderSegmented("data-update-channel", [
                { value: "stable", label: "仅正式版" },
                { value: "prerelease", label: "含测试版 (-rc)" }
              ], state.appUpdateIncludePrerelease ? "prerelease" : "stable", "compact")}
            </div>

            <div class="cw-row" style="min-height:42px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">反馈问题（GitHub Issues）</span>
                <span class="cw-row-sub">自动复制脱敏环境诊断摘要并前往 GitHub 提交工单，加速定位问题</span>
              </div>
              <button id="btnReportIssue" class="btn btn-sm" data-focusable="true">复制诊断并反馈 ↗</button>
            </div>
          </div>
        </div>

        <div class="hh-card">
          <div class="hh-card-head">
            <div style="display:flex;align-items:center;gap:8px;flex-wrap:wrap;">
              <span class="hh-card-title">系统诊断与本地目录</span>
              <span class="hh-card-badge ${getHwProfile().isGpdWin5 !== false ? "live" : ""}">${esc(getDisplayModel())} · ${esc(getHwProfile().compatModeLabel || (getHwProfile().isGpdWin5 !== false ? "GPD Win 5 满血特调" : "通用 AMD 掌机兼容模式"))}</span>
            </div>
            <button id="btnCopyFullDiag" class="btn btn-sm btn-primary" data-focusable="true">一键复制完整诊断信息</button>
          </div>
          <div class="cw-group">
            <div class="cw-row" style="min-height:44px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">多机型硬件只读探针（零写入）</span>
                <span class="cw-row-sub">安全探测主板 DMI、EC 芯片 ID / 风扇转速（Win Max 2 / Win Mini / Win 4 等）与手柄 HID V1/V2 协议，绝不改写任何硬件寄存器</span>
              </div>
              <button class="btn btn-sm btn-primary" data-run-hw-probe="true" data-focusable="true">运行只读探针</button>
            </div>
            <div class="cw-row" style="min-height:44px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">5 秒实体按键信号抓包</span>
                <span class="cw-row-sub">实时采集 GPD 0xFF00 HID / RawInput / XInputEx 原始报文，用于排查切换鼠标键与实体按键触发</span>
              </div>
              <button id="btnMenuKeyDiag" class="btn btn-sm ${state.menuKeyDiagRunning ? "btn-primary" : ""}" data-focusable="true" ${state.menuKeyDiagRunning ? "disabled" : ""}>
                ${state.menuKeyDiagRunning ? `抓包中 (${state.menuKeyDiagSecLeft || 5}s)... 请按切换鼠标键` : "开始 5 秒抓包"}
              </button>
            </div>

            ${(() => {
              const rep = state.menuKeyDiagReport;
              if (!rep && !state.menuKeyDiagRunning) return "";
              if (state.menuKeyDiagRunning && !rep) {
                return `
                  <div class="diag-capture-panel" id="menuKeyDiagPanel" style="margin:0 12px 10px;">
                    <div class="diag-capture-head">
                      <span class="diag-capture-title">正在监听实体按键原始信号（剩余 ${state.menuKeyDiagSecLeft || 5}s）...</span>
                    </div>
                    <div class="diag-empty-hint">请在 5 秒内短按一次机身切换鼠标键（或 L4/R4），抓包期间已自动暂停侧栏弹出以免遮挡。</div>
                  </div>
                `;
              }
              const env = rep.environment || {};
              const evs = rep.events || [];
              return `
                <div class="diag-capture-panel" id="menuKeyDiagPanel" style="margin:0 12px 10px;">
                  <div class="diag-capture-head">
                    <span class="diag-capture-title">抓包诊断结果 · 捕获 ${evs.length} 条事件 (${rep.durationMs || 5000} ms)</span>
                    <div style="display:flex;gap:6px;">
                      <button id="btnCopyMenuKeyDiag" class="btn btn-sm btn-primary" data-focusable="true">复制抓包报告</button>
                      <button id="btnClearMenuKeyDiag" class="btn btn-sm" data-focusable="true">收起</button>
                    </div>
                  </div>
                  <div class="diag-capture-chips">
                    <span class="diag-chip ${env.gpdVendorHidConnected ? "ok" : "warn"}">0xFF00 HID: ${env.gpdVendorHidConnected ? esc(env.gpdVendorHidDevice || "已连接") : "未连接"}</span>
                    <span class="diag-chip ${env.registerHotKeyF13Ok ? "ok" : "warn"}">HotKey(F13): ${env.registerHotKeyF13Ok ? "就绪" : `占用(${env.registerHotKeyF13Error || 0})`}</span>
                    <span class="diag-chip">XInput: ${esc(env.xInputBackend || "unknown")} (${env.connectedXInputCount ?? 0})</span>
                    <span class="diag-chip ${env.gpdToolRunning ? "warn" : "ok"}">GPDTool: ${env.gpdToolRunning ? (env.gpdToolElevated ? "运行中(管理员)" : "运行中") : "未运行"}</span>
                    <span class="diag-chip">${env.selfElevated ? "AllyDeck: 管理员" : "AllyDeck: 标准权限"}</span>
                  </div>
                  <div class="diag-capture-log">
                    ${evs.length === 0
                      ? `<div class="diag-empty-hint">5 秒内未检测到按键事件；请确认按键未处于锁键盘状态，可点击上方「复制抓包报告」提交排查。</div>`
                      : evs.slice(0, 60).map((ev) => `
                          <div class="diag-log-row">
                            <span class="diag-log-offset">+${ev.offsetMs}ms</span>
                            <span class="diag-log-chan">${esc(ev.channel)}</span>
                            <span>${esc(ev.summary)}${ev.rawHex ? ` · RAW=${esc(ev.rawHex)}` : ""}</span>
                            ${ev.wouldTriggerQam ? `<span class="diag-log-trigger">可触发侧栏</span>` : ""}
                          </div>
                        `).join("")}
                  </div>
                </div>
              `;
            })()}

            <div class="cw-row" style="min-height:42px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">运行日志目录</span>
                <span class="cw-row-sub diag-path-mono">${esc(logsDir)}</span>
              </div>
              <button id="btnOpenLogsDir" class="btn btn-sm" data-focusable="true">打开目录</button>
            </div>

            <div class="cw-row" style="min-height:42px;padding:8px 12px;">
              <div class="cw-row-copy">
                <span class="cw-row-title">用户数据目录</span>
                <span class="cw-row-sub diag-path-mono">${esc(userDataDir)}</span>
              </div>
              <button id="btnOpenUserDataDir" class="btn btn-sm" data-focusable="true">打开目录</button>
            </div>
          </div>

          <div class="diag-runtime-grid">
            <div class="diag-runtime-cell">
              <span class="diag-rt-label">运行权限与版本</span>
              <strong class="diag-rt-val">${snap.isElevated ? "管理员权限" : "标准用户权限"} · v${esc(curVer)}</strong>
            </div>
            <div class="diag-runtime-cell">
              <span class="diag-rt-label">硬件守护服务</span>
              <strong class="diag-rt-val">${hw.serviceRunning ? `v${hw.daemonVersion || 5} · SMU ${hw.smuReady ? "就绪" : "待机"} · EC ${hw.ecReady ? "就绪" : "待机"}` : "未启动（标准用户态）"}</strong>
            </div>
            <div class="diag-runtime-cell">
              <span class="diag-rt-label">物理显存与内存</span>
              <strong class="diag-rt-val">${vramTotalGb} GB 专用显存 · ${sys.totalRamGb || "--"} GB 统一内存</strong>
            </div>
            <div class="diag-runtime-cell">
              <span class="diag-rt-label">手柄固件与 0xFF00 通道</span>
              <strong class="diag-rt-val">${gpd.connected ? `FW X${gpd.firmwareX || "?"}/K${gpd.firmwareK || "?"}` : "未连接"} · 0xFF00 ${settings.interceptPhysicalMenuButton !== false ? "已启用" : "已关闭"}</strong>
            </div>
            <div class="diag-runtime-cell">
              <span class="diag-rt-label">核心超分组件</span>
              <strong class="diag-rt-val">${installedCompsCount} / ${comps.length} 已安装 · ${activeSlot === "OptiScalerNightly" ? "Nightly v10+" : "Stable v0.9.4"}</strong>
            </div>
            <div class="diag-runtime-cell">
              <span class="diag-rt-label">插件与下载线路</span>
              <strong class="diag-rt-val">${enabledPluginsCount} / ${plugins.length} 插件启用 · ${esc(mirrorInfo.shortLabel)}</strong>
            </div>
          </div>
        </div>
      `;
    } else {
      paneHtml = `
        <div class="settings-section-head">
          <div>
            <h2>社区与支持</h2>
            <p>关注开源项目进展、参与问题讨论与查看实机调优视频</p>
          </div>
        </div>

        <div class="hh-card community-hero-card">
          <div class="community-hero-top">
            <div class="about-brand-icon" aria-hidden="true">
              <svg viewBox="0 0 24 24" width="24" height="24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">
                <polygon points="12 2 20.5 7 20.5 17 12 22 3.5 17 3.5 7"></polygon>
                <circle cx="12" cy="12" r="3.4"></circle>
              </svg>
            </div>
            <div class="community-hero-copy">
              <h3>开源 · 免费 · 为掌机玩家而生</h3>
              <p>HaloDeck 遵循 MIT 开源协议持续迭代，所有功耗调优、FSR 4 / XeFG 超分部署与社区插件沙箱均永久免费开放。欢迎在 GitHub 点亮 Star、提交反馈或共同参与贡献。</p>
              <div class="community-hero-pills">
                <span class="hh-card-badge live">MIT 开源协议</span>
                <span class="hh-card-badge">永久免费 · 无广告</span>
                <span class="hh-card-badge">本地运行 · 零遥测</span>
              </div>
            </div>
          </div>
        </div>

        <div class="community-social-grid cols-3">
          <button class="community-social-card is-vertical" data-open-url="https://github.com/Lokilankaaa/HaloDeck" data-focusable="true">
            <div class="social-card-head">
              <div class="social-icon is-github">
                <svg viewBox="0 0 24 24" width="20" height="20" fill="currentColor"><path d="M12 2C6.48 2 2 6.58 2 12.26c0 4.53 2.87 8.37 6.84 9.73.5.09.68-.22.68-.49 0-.24-.01-.88-.01-1.72-2.78.62-3.37-1.37-3.37-1.37-.45-1.18-1.11-1.5-1.11-1.5-.91-.64.07-.63.07-.63 1 .07 1.53 1.06 1.53 1.06.89 1.57 2.34 1.12 2.91.85.09-.66.35-1.12.63-1.38-2.22-.26-4.55-1.14-4.55-5.08 0-1.12.39-2.03 1.03-2.75-.1-.26-.45-1.31.1-2.73 0 0 .84-.28 2.75 1.05A9.38 9.38 0 0 1 12 6.84c.85 0 1.71.12 2.51.35 1.91-1.33 2.75-1.05 2.75-1.05.55 1.42.2 2.47.1 2.73.64.72 1.03 1.63 1.03 2.75 0 3.95-2.34 4.82-4.57 5.07.36.32.68.94.68 1.9 0 1.37-.01 2.48-.01 2.82 0 .27.18.59.69.49A10.25 10.25 0 0 0 22 12.26C22 6.58 17.52 2 12 2z"/></svg>
              </div>
              <span class="social-card-cta">前往 Star ↗</span>
            </div>
            <div class="social-card-copy">
              <strong>HaloDeck 项目仓库</strong>
              <span>浏览源码、点亮 Star、参与 Issue 反馈与 PR 贡献</span>
            </div>
            <span class="social-card-url">github.com/Lokilankaaa/HaloDeck</span>
          </button>

          <button class="community-social-card is-vertical" data-open-url="https://github.com/Lokilankaaa" data-focusable="true">
            <div class="social-card-head">
              <div class="social-icon is-author">
                <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2"></path><circle cx="12" cy="7" r="4"></circle></svg>
              </div>
              <span class="social-card-cta">关注主页 ↗</span>
            </div>
            <div class="social-card-copy">
              <strong>作者 GitHub 主页</strong>
              <span>关注 Lokilankaaa 开源动态、插件生态与新工具发布</span>
            </div>
            <span class="social-card-url">github.com/Lokilankaaa</span>
          </button>

          <button class="community-social-card is-vertical" data-open-url="https://b23.tv/pANRtSc" data-focusable="true">
            <div class="social-card-head">
              <div class="social-icon is-bili">
                <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="6" width="18" height="13" rx="3.5"></rect><path d="M8 3l2.5 3M16 3l-2.5 3"></path><line x1="9" y1="11.5" x2="9" y2="14"></line><line x1="15" y1="11.5" x2="15" y2="14"></line></svg>
              </div>
              <span class="social-card-cta">前往 B 站 ↗</span>
            </div>
            <div class="social-card-copy">
              <strong>作者哔哩哔哩主页</strong>
              <span>嗷嗷嗷嗷的猫神 · 版本演示、实机测帧与掌机调优视频</span>
            </div>
            <span class="social-card-url">b23.tv/pANRtSc</span>
          </button>
        </div>
      `;
    }

    return `
      <div class="settings-shell">
        <aside class="settings-nav" role="tablist" aria-label="设置分组">
          <div class="settings-nav-list">
            ${navItems.map((item) => `
              <button class="settings-nav-item ${sub === item.id ? "active" : ""}" data-settings-sub="${item.id}" data-focusable="true" role="tab" aria-selected="${sub === item.id}">
                <span class="settings-nav-icon">${navIcons[item.id]}</span>
                <span class="settings-nav-copy">
                  <strong>${esc(item.label)}${item.dot ? `<span class="settings-nav-dot" aria-label="有更新"></span>` : ""}</strong>
                  <span>${esc(item.desc)}</span>
                </span>
              </button>
            `).join("")}
          </div>
        </aside>
        <section class="settings-pane">
          <div class="settings-pane-scroll">
            ${paneHtml}
          </div>
        </section>
      </div>
    `;
  }

  // ---------------- Console View 2: Unified Game Hardware Profile + OptiScaler Suite ----------------
  function renderTuneView() {
    const snap = state.snapshot;
    const settings = snap?.settings || {};
    const powerCtl = isPowerControlEnabled();
    const games = snap?.games || [];
    const active = getActiveGame();
    const presets = snap?.presets || [];
    const kernel = getActiveKernelInfo();
    const cfg = state.config;

    const curTdp = settings.currentTdpWatts || 40;
    const perGameProfiles = settings.perGameProfiles || {};
    const gamePerf = active ? (perGameProfiles[active.id] || {
      gameId: active.id,
      gameName: active.title,
      enabled: false,
      tdpWatts: curTdp,
      refreshRateHz: 0,
      cpuMaxFreqMhz: 0
    }) : null;

    const inj = active?.injection;
    const isUninjectedPreview = !inj?.isInjected && !state._userModifiedConfig;
    const injBadge = inj?.isInjected
      ? `<span class="pill-badge blue">已注入 · ${esc(formatConfigSummary(inj.appliedConfig || cfg, true))}</span>`
      : `<span class="pill-badge">原生未注入</span>`;

    const hasCustomAdvanced = cfg.fgInputMode !== "auto" || cfg.proxyDllName !== "auto" || cfg.fsr4Watermark || !cfg.spoofDxgi;
    const kernelShort = kernel.slot === "OptiScalerNightly" ? "Nightly v10+" : "Stable v0.9.4";
    const xeFgMult = Math.min(4, Math.max(2, Number(cfg.xeFgMultiplier) || 2));
    const xeFgDmfg = !!cfg.xeFgDynamicMfg;
    const xeFgDmfgTarget = (Number(cfg.xeFgDynamicTargetFps) || 0) >= 10 ? Number(cfg.xeFgDynamicTargetFps) : 0;
    const canLiveToggleFg = !!inj?.isInjected && ((inj.appliedConfig?.fgType || cfg.fgType) !== "nofg");

    return `
      <div class="tune-layout">
        <div class="tune-left">
          <div class="hero-card">
            <div class="hero-banner" style="height:100px;">
              ${active && (active.heroImageUrl || active.coverImageUrl)
                ? `<img class="hero-banner-img" src="${esc(active.heroImageUrl || active.coverImageUrl)}" alt="${esc(active.title)}" />`
                : `<div class="hero-banner-img" style="background:linear-gradient(135deg,#1c2330,#101319)"></div>`}
              <div class="hero-banner-scrim"></div>
              <div class="hero-top-pills">
                ${active?.isCurrentlyRunning
                  ? `<span class="pill-badge live">正在运行</span>`
                  : `<span class="pill-badge">${active ? esc(active.platform) : "未发现目标"}</span>`}
                ${injBadge}
              </div>
              <div class="hero-title-row">
                ${active?.logoImageUrl
                  ? `<img class="hero-logo" src="${esc(active.logoImageUrl)}" alt="${esc(active.title)}" onerror="this.style.display='none';this.nextElementSibling.style.display='block';" /><h2 class="hero-title" style="display:none">${esc(active?.title)}</h2>`
                  : `<h2 class="hero-title">${esc(active?.title || "请扫描或添加游戏目录")}</h2>`}
              </div>
            </div>

            <div class="hero-body" style="padding:8px 12px 10px;gap:7px;">
              <div style="display:flex;align-items:center;justify-content:space-between;gap:8px;">
                <div class="cap-strip">${active ? renderCapabilities(active) : ""}</div>
                <div style="display:flex;gap:5px;flex-shrink:0;">
                  <button id="btnOpenConsoleGamePicker" class="btn btn-sm btn-primary" data-focusable="true">切换游戏 (${games.length}) ▸</button>
                  <button id="btnAddExeInline" class="btn btn-sm" data-focusable="true">+ EXE</button>
                </div>
              </div>
            </div>
          </div>

          <!-- Unified Per-Game Hardware Performance Profile Card -->
          ${active && gamePerf ? `
            <div class="hh-card" style="padding:9px 11px;display:flex;flex-direction:column;gap:6px;">
              <div style="display:flex;align-items:center;justify-content:space-between;gap:6px;">
                <span class="hh-card-title">${powerCtl ? "游戏专属功耗、刷新率与陀螺仪" : "游戏专属刷新率与陀螺仪"}</span>
                <div style="display:flex;align-items:center;gap:5px;flex-shrink:0;">
                  ${powerCtl ? `<button class="pill-btn small" style="white-space:nowrap;" data-quick-game-scene="vn" data-focusable="true">10W 省电</button>
                  <button class="pill-btn small" style="white-space:nowrap;" data-quick-game-scene="act" data-focusable="true">25W 动作</button>` : ""}
                  ${renderSwitch("swGamePerfEnabled", !!gamePerf.enabled)}
                </div>
              </div>

              <div class="game-perf-tune-stack">
                <div class="game-perf-cell">
                  <span>${powerCtl ? "功耗与刷新率" : "刷新率"}</span>
                  <div style="display:flex;align-items:center;gap:5px;flex-shrink:0;">
                    ${powerCtl ? `
                    <div class="bento-inline-stepper">
                      <button id="btnGamePerfTdpDec" class="step-btn" data-focusable="true">−</button>
                      <span>${gamePerf.tdpWatts || curTdp}W</span>
                      <button id="btnGamePerfTdpInc" class="step-btn" data-focusable="true">+</button>
                    </div>
                    ` : ""}
                    ${renderSegmented("data-game-perf-hz", [
                      { value: "0", label: "跟随全局" },
                      { value: "60", label: "60Hz" },
                      { value: "120", label: "120Hz" },
                      { value: "-1", label: "动态" }
                    ], String(gamePerf.refreshRateHz || 0), "compact")}
                  </div>
                </div>
                <div class="game-perf-cell is-gyro">
                  <div class="game-perf-gyro-head">
                    <span>体感陀螺仪策略</span>
                    <span class="cw-row-sub">${gamePerf.gyroModeOverride ? "独立覆盖中" : "跟随全局设置"}</span>
                  </div>
                  ${renderSegmented("data-game-perf-gyro", [
                    { value: "", label: "跟随全局" },
                    { value: "off", label: "关闭" },
                    { value: "mouse", label: "体感模拟鼠标" },
                    { value: "dsu", label: "仅 DSU 服务" },
                    { value: "both", label: "模拟鼠标 + DSU" }
                  ], String(gamePerf.gyroModeOverride || ""), "compact")}
                </div>
              </div>
            </div>
          ` : ""}

          <div class="action-dock" style="padding:10px 12px;gap:7px;">
            <button id="btnInject" class="btn btn-primary" data-focusable="true" ${!active || state.busy ? "disabled" : ""}>
              ${svgIcon("bolt")}
              <span>${inj?.isInjected ? "应用超分设置并重新注入" : "一键注入推荐超分"}</span>
            </button>

            <div class="action-row-2">
              ${active?.isCurrentlyRunning
                ? `<button id="btnInjectRestart" class="btn" data-focusable="true" ${state.busy ? "disabled" : ""}>${svgIcon("restart")}<span>注入并重开</span></button>`
                : `<button id="btnLaunchGame" class="btn" data-focusable="true" ${!active || state.busy ? "disabled" : ""}>${svgIcon("play")}<span>启动游戏</span></button>`}
              <button id="btnRestore" class="btn btn-danger-soft" data-focusable="true" ${!inj?.isInjected || state.busy ? "disabled" : ""}>
                ${svgIcon("undo")}
                <span>还原纯净原版</span>
              </button>
            </div>

            <div class="action-row-3">
              <button id="btnSendInsert" class="btn btn-sm" data-focusable="true">${svgIcon("menu")}<span>游戏内菜单</span></button>
              <button id="btnInspectLog" class="btn btn-sm" data-focusable="true" ${!active ? "disabled" : ""}>${svgIcon("doc")}<span>查看 INI</span></button>
              <button id="btnOpenFolder" class="btn btn-sm" data-focusable="true" ${!active ? "disabled" : ""}>${svgIcon("folder")}<span>游戏目录</span></button>
            </div>
          </div>

          <div class="tune-summary-card">
            <div class="tune-summary-row">
              <span>超分内核与方案</span>
              <strong>${esc(kernelShort)} · ${esc(formatConfigSummary(inj?.isInjected ? (inj.appliedConfig || cfg) : cfg, true))}</strong>
            </div>
            <div class="tune-summary-row">
              <span>游戏内快捷键</span>
              <strong>Insert 呼出菜单 · End 开关插帧</strong>
            </div>
          </div>
        </div>

        <div class="tune-right">
          ${state.snapshot?.memoryHealth?.lowCommitHeadroom ? `
            <div class="mem-alert-card">
              <div class="mem-alert-copy">
                <div class="mem-alert-title">检测到虚拟内存偏小（提交上限 ${esc(state.snapshot.memoryHealth.commitLimitGb)} GB）</div>
                <div class="mem-alert-sub">大型 DX12 游戏易报显存不足，建议一键扩容分页文件。</div>
              </div>
              <button class="mem-alert-btn" id="btnExpandPagefile" data-focusable="true">扩容至 24–40GB</button>
            </div>` : ""}

          ${renderMissingComponentsCard(cfg, false)}

          <div>
            <div class="section-label">
              <span>OptiScaler 超分辨率与插帧参数 (${esc(kernelShort)})</span>
              <span>${isUninjectedPreview ? "待注入预览" : `已生效：${esc(formatConfigSummary(inj?.appliedConfig || cfg))}`}</span>
            </div>
            <div class="cw-group ${isUninjectedPreview ? "uninjected-preview" : ""}">
              <div class="cw-row">
                <div class="cw-row-copy">
                  <span class="cw-row-title">超分辨率模型 (SR)</span>
                  <span class="cw-row-sub">${esc(getShortGpuName())} 推荐 FSR 4.1.2；追求更高帧可选 Lite</span>
                </div>
                ${renderSegmented("data-sr-mode", [
                  { value: "native", label: "关闭 (原生分辨率)" },
                  { value: "fsr4_int8", label: "FSR 4.1.2" },
                  { value: "fsr4_int8_lite", label: "4.1.2 Lite" },
                  { value: "xess", label: "XeSS 2.0" },
                  { value: "fsr31", label: "FSR 3.1" }
                ], cfg.srMode)}
              </div>

              <div class="cw-row">
                <div class="cw-row-copy">
                  <span class="cw-row-title">帧生成技术 (Frame Gen)</span>
                  <span class="cw-row-sub">支持 DLSS-G 选 XeFG；无原生插帧选 OptiFG</span>
                </div>
                ${renderSegmented("data-fg-type", [
                  { value: "xefg", label: "XeFG 帧生成" },
                  { value: "optifg", label: "OptiFG" },
                  { value: "nofg", label: "关闭插帧" }
                ], cfg.fgType)}
              </div>

              ${cfg.fgType === "xefg" ? `
                <div class="cw-row">
                  <div class="cw-row-copy">
                    <span class="cw-row-title">XeFG 插帧倍率 (MFG)</span>
                    <span class="cw-row-sub">2X 甜点 · 3X 推荐多帧 · 4X 算力开销更高（改固定倍率需「注入并重开」）</span>
                  </div>
                  ${renderSegmented("data-xefg-mult", [
                    { value: "2", label: "2X" },
                    { value: "3", label: "3X" },
                    { value: "4", label: "4X" }
                  ], String(xeFgMult), "compact")}
                </div>

                <div class="cw-row">
                  <div class="cw-row-copy">
                    <span class="cw-row-title">动态多帧 (DMFG)</span>
                    <span class="cw-row-sub">游戏内按目标帧率在 1X–${xeFgMult}X 间自动实时升降</span>
                  </div>
                  ${renderSwitch("swXeFgDmfg", xeFgDmfg)}
                </div>

                ${xeFgDmfg ? `
                  <div class="cw-row">
                    <div class="cw-row-copy">
                      <span class="cw-row-title">DMFG 目标帧率</span>
                      <span class="cw-row-sub">${xeFgDmfgTarget > 0 && ![60, 90, 120].includes(xeFgDmfgTarget) ? `当前自定义 ${xeFgDmfgTarget} FPS · ` : ""}自动贴合屏幕刷新率或帧率上限（如 120Hz → 116 FPS）</span>
                    </div>
                    ${renderSegmented("data-xefg-dmfg-fps", [
                      { value: "0", label: "自动贴合" },
                      { value: "60", label: "60" },
                      { value: "90", label: "90" },
                      { value: "120", label: "120" }
                    ], String(xeFgDmfgTarget), "compact")}
                  </div>
                ` : ""}
              ` : ""}

              ${canLiveToggleFg ? `
                <div class="cw-row">
                  <div class="cw-row-copy">
                    <span class="cw-row-title">游戏内实时插帧开关 (免菜单 / 免重启)</span>
                    <span class="cw-row-sub">直接触发 OptiScaler 原生热键 (End / FGShortcutKey) 实时开关 FG</span>
                  </div>
                  <button id="btnToggleLiveFg" class="btn btn-sm xefg-live-fg-btn" data-focusable="true">实时开关 FG</button>
                </div>
              ` : ""}

              <div class="cw-row">
                <div class="cw-row-copy">
                  <span class="cw-row-title">平滑帧率上限 (Reflex / XeLL)</span>
                  <span class="cw-row-sub">开 VRR 推荐 90/116；文字/60Hz 推荐 60 帧</span>
                </div>
                ${renderSegmented("data-fps-limit", [
                  { value: "0", label: "不限帧" },
                  { value: "60", label: "60 帧" },
                  { value: "90", label: "90 帧" },
                  { value: "116", label: "116 (VRR)" }
                ], String(cfg.framerateLimit || 0))}
              </div>

              <div class="cw-row">
                <div class="cw-row-copy">
                  <span class="cw-row-title">AMD Anti-Lag 2 低延迟映射</span>
                </div>
                ${renderSwitch("swFakenvapi", !!cfg.enableFakenvapi)}
              </div>

              <div class="cw-row">
                <div class="cw-row-copy">
                  <span class="cw-row-title">防撕裂同步 (V-Sync / VRR)</span>
                </div>
                <div class="comp-actions">
                  ${!snap?.vrrWindowedEnabled ? `<button id="btnEnableVrr" class="btn btn-sm" data-focusable="true">开启 VRR</button>` : ""}
                  ${renderSegmented("data-vsync-mode", [
                    { value: "on", label: "防撕裂" },
                    { value: "auto", label: "跟随游戏" },
                    { value: "off", label: "强制关" }
                  ], cfg.vsyncMode || "on", "compact")}
                </div>
              </div>
            </div>
          </div>

          <div class="cw-group">
            <button id="btnToggleAdvanced" class="cw-disclosure-btn" data-focusable="true">
              <span>底层兼容参数 ${hasCustomAdvanced ? "(已自定义)" : ""}</span>
              <span style="display:inline-flex;align-items:center;gap:8px;">
                <span class="cw-disclosure-summary">
                  FGInput: ${esc(cfg.fgInputMode)} · Proxy: ${esc(cfg.proxyDllName)} · DXGI: ${cfg.spoofDxgi ? "ON" : "OFF"}
                </span>
                ${svgIcon("chevron")}
              </span>
            </button>
            ${state.advancedOpen ? `
              <div class="cw-disclosure-body">
                <div class="cw-row">
                  <span class="cw-row-title">插帧运动源 (FGInput)</span>
                  ${renderSegmented("data-fg-input", [
                    { value: "auto", label: "智能自动" },
                    { value: "dlssg", label: "DLSS-G" },
                    { value: "upscaler", label: "通用光流" }
                  ], cfg.fgInputMode, "compact")}
                </div>
                <div class="cw-row">
                  <span class="cw-row-title">DLL 注入代理名</span>
                  ${renderSegmented("data-proxy-dll", [
                    { value: "auto", label: "auto" },
                    { value: "dxgi.dll", label: "dxgi.dll" },
                    { value: "version.dll", label: "version.dll" },
                    { value: "winmm.dll", label: "winmm.dll" }
                  ], cfg.proxyDllName, "compact")}
                </div>
                <div class="cw-row">
                  <span class="cw-row-title">FSR 4.1.2 验证水印</span>
                  ${renderSwitch("swWatermark", !!cfg.fsr4Watermark)}
                </div>
                <div class="cw-row">
                  <span class="cw-row-title">OptiPatcher 运行时解锁</span>
                  ${renderSwitch("swOptiPatcher", !!cfg.enableOptiPatcher)}
                </div>
                <div class="cw-row">
                  <span class="cw-row-title">DXGI 显卡身份伪装（真实显存直通）</span>
                  ${renderSwitch("swSpoofDxgi", !!cfg.spoofDxgi)}
                </div>
              </div>
            ` : ""}
          </div>
        </div>
      </div>
    `;
  }

  function renderLibraryView() {
    const games = state.snapshot?.games || [];
    const active = getActiveGame();
    const q = state.searchQuery.trim().toLowerCase();

    const filtered = games.filter((g) => {
      if (q && !g.title.toLowerCase().includes(q) && !g.targetRenderDirectory.toLowerCase().includes(q)) {
        return false;
      }
      if (state.libraryFilter === "upscaler") return !!g.nativeUpscalers?.hasAnyUpscaler;
      if (state.libraryFilter === "injected") return !!g.injection?.isInjected;
      if (state.libraryFilter === "running") return !!g.isCurrentlyRunning;
      return true;
    });

    return `
      <div class="library-shell">
        <div class="library-toolbar">
          <div class="toolbar-left">
            <button id="btnLibBackToTune" class="btn btn-sm" data-focusable="true">‹ 返回当前调优</button>
            <div class="search-box">
              ${svgIcon("search")}
              <input id="libSearchInput" type="text" placeholder="搜索已安装游戏..." value="${esc(state.searchQuery)}" />
            </div>
            ${renderSegmented("data-lib-filter", [
              { value: "all", label: `全部 (${games.length})` },
              { value: "upscaler", label: "支持超分" },
              { value: "injected", label: "已注入" },
              { value: "running", label: "运行中" }
            ], state.libraryFilter, "compact")}
          </div>

          <div class="toolbar-left">
            ${renderSegmented("data-lib-layout", [
              { value: "posters", label: "海报墙" },
              { value: "list", label: "列表" }
            ], state.libraryLayout, "compact")}
            <button id="btnScanGames" class="btn btn-sm" data-focusable="true">重新扫描目录</button>
            <button id="btnAddExeLib" class="btn btn-sm btn-primary" data-focusable="true">+ 添加本地 EXE</button>
          </div>
        </div>

        ${state.libraryLayout === "list" ? `
          <div class="lib-list-grid">
            ${filtered.length === 0 ? `
              <div class="cw-group" style="padding:28px;text-align:center;color:var(--text-secondary);">
                未找到匹配的游戏。点击右上角「重新扫描目录」或手动添加游戏主程序 (.exe)。
              </div>
            ` : filtered.map((g) => {
              const caps = g.nativeUpscalers || {};
              const capTag = caps.hasDlssG ? "DLSS-G" : caps.hasDlss ? "DLSS" : caps.hasXeSs ? "XeSS" : "常规";
              const isSel = active && active.id === g.id;
              return `
                <button class="lib-list-row ${isSel ? "active" : ""}" data-open-game="${esc(g.id)}" data-focusable="true">
                  <div class="lib-list-main">
                    <strong>${esc(g.title)}</strong>
                    <span class="lib-list-path">${esc(g.platform)} · ${esc(g.engine)} · ${esc(g.targetRenderDirectory)}</span>
                  </div>
                  <div class="lib-list-badges">
                    <span class="pill-badge ${caps.hasDlss ? "blue" : ""}">${capTag}</span>
                    ${g.isCurrentlyRunning ? `<span class="pill-badge live">运行中</span>` : ""}
                    <span class="pill-badge ${g.injection?.isInjected ? "blue" : ""}">${g.injection?.isInjected ? "已注入" : "原生未注入"}</span>
                  </div>
                </button>
              `;
            }).join("")}
          </div>
        ` : `
        <div class="poster-grid">
          ${filtered.length === 0 ? `
            <div class="cw-group" style="grid-column: 1 / -1; padding: 28px; text-align:center; color:var(--text-secondary);">
              未找到匹配的游戏。点击右上角「重新扫描目录」或手动添加游戏主程序 (.exe)。
            </div>
          ` : filtered.map((g) => {
            const caps = g.nativeUpscalers || {};
            const capTag = caps.hasDlssG ? "DLSS-G" : caps.hasDlss ? "DLSS" : caps.hasXeSs ? "XeSS" : "常规";
            const statusText = g.injection?.isInjected ? "已注入 · 可配置" : g.isCurrentlyRunning ? "运行中" : `${g.engine}`;
            return `
              <button class="poster-card ${active && active.id === g.id ? "active" : ""}"
                      data-open-game="${esc(g.id)}"
                      data-focusable="true">
                ${g.coverImageUrl
                  ? `<img class="poster-img" src="${esc(g.coverImageUrl)}" alt="${esc(g.title)}" onerror="this.style.display='none';this.nextElementSibling.style.display='flex';" />
                     <div class="poster-fallback" style="display:none"><span style="font-weight:700;color:#c7d2e4">${esc(g.title)}</span></div>`
                  : `<div class="poster-fallback"><span style="font-weight:700;color:#c7d2e4">${esc(g.title)}</span></div>`}
                <div class="poster-scrim"></div>
                <div class="poster-top">
                  <span class="pill-badge ${caps.hasDlss ? "blue" : ""}">${capTag}</span>
                  ${g.injection?.isInjected
                    ? `<span class="pill-badge blue">已注入</span>`
                    : g.isCurrentlyRunning ? `<span class="pill-badge live">运行中</span>` : ""}
                </div>
                <div class="poster-bottom">
                  <div class="poster-title">${esc(g.title)}</div>
                  <div class="poster-sub">${esc(statusText)}</div>
                </div>
              </button>
            `;
          }).join("")}
        </div>`}
      </div>
    `;
  }

  function renderComponentsView() {
    const snap = state.snapshot;
    const comps = snap?.components || [];
    const custom = snap?.customExtensions || [];
    const activeSlot = snap?.settings?.activeOptiScalerSlot || "OptiScalerNightly";

    return `
      <div class="page-scroll">
        <div>
          <div class="section-label"><span>默认注入内核版本</span></div>
          <div class="cw-group">
            <div class="cw-row">
              <div class="cw-row-copy">
                <span class="cw-row-title">OptiScaler 核心版本选择</span>
                <span class="cw-row-sub">Nightly v10+ 原生支持 FSR 4.1.2 INT8 / Lite 与新版 XeFG 参数；Stable 为 v0.9.4 保守版本</span>
              </div>
              ${renderSegmented("data-active-slot", [
                { value: "OptiScalerNightly", label: "Nightly v10+ (推荐)" },
                { value: "OptiScalerStable", label: "Stable v0.9.4" }
              ], activeSlot)}
            </div>
          </div>
        </div>

        <div>
          <div class="section-label">
            <span>官方核心组件缓存 (来自 GitHub Releases)</span>
            <button id="btnRefreshComps" class="btn btn-sm" data-focusable="true">检查最新版本</button>
          </div>
          <div class="cw-group">
            ${comps.map((c) => {
              const pct = state.progressBySlot[c.slot];
              const statusTag = c.isInstalled
                ? (c.hasUpdate ? `<span class="pill-badge warn">可更新 ${esc(c.latestVersion || "")}</span>` : `<span class="pill-badge live">已就绪</span>`)
                : `<span class="pill-badge">未安装</span>`;
              return `
                <div class="cw-row">
                  <div class="cw-row-copy">
                    <div style="display:flex;align-items:center;gap:8px;">
                      <span class="cw-row-title">${esc(c.displayName)}</span>
                      ${statusTag}
                      ${c.slot === activeSlot ? `<span class="pill-badge blue">默认使用</span>` : ""}
                    </div>
                    <span class="cw-row-sub">
                      本地版本：${esc(c.installedVersion || "未安装")} · 在线版本：${esc(c.latestVersion || "待查询")}
                    </span>
                    ${c.description ? `<span class="comp-desc">${esc(c.description)}</span>` : ""}
                  </div>
                  <div class="comp-actions">
                    ${typeof pct === "number" && pct > 0 && pct < 100
                      ? `<div class="comp-progress"><div class="comp-progress-fill" style="width:${pct}%"></div></div>`
                      : ""}
                    <button class="btn btn-sm" data-import-comp="${esc(c.slot)}" data-focusable="true">导入离线包</button>
                    <button class="btn btn-sm btn-primary" data-install-comp="${esc(c.slot)}" data-focusable="true">
                      ${c.isInstalled ? (c.hasUpdate ? "更新" : "重装") : "下载安装"}
                    </button>
                  </div>
                </div>
              `;
            }).join("")}
          </div>
        </div>

        <div>
          <div class="section-label">
            <span>自定义附加 DLL / ASI 扩展</span>
            <button id="btnImportExt" class="btn btn-sm" data-focusable="true">+ 导入扩展文件</button>
          </div>
          <div class="cw-group">
            ${custom.length === 0 ? `
              <div class="cw-row">
                <div class="cw-row-copy">
                  <span class="cw-row-title">暂无自定义扩展</span>
                  <span class="cw-row-sub">可导入第三方帧生成模组或自定义 ASI 插件，与主内核同步注入</span>
                </div>
              </div>
            ` : custom.map((ext) => `
              <div class="cw-row">
                <div class="cw-row-copy">
                  <span class="cw-row-title">${esc(ext.fileName)}</span>
                  <span class="cw-row-sub">${Math.round((ext.sizeBytes || 0) / 1024)} KB</span>
                </div>
                <div class="comp-actions">
                  ${renderSwitch(`ext_${esc(ext.fileName)}`, !!ext.enabled)}
                  <button class="btn btn-sm btn-danger-soft" data-delete-ext="${esc(ext.fileName)}" data-focusable="true">删除</button>
                </div>
              </div>
            `).join("")}
          </div>
        </div>
      </div>
    `;
  }

  function renderOptiContainerView() {
    const subContent = state.optiSubTab === "library"
      ? renderLibraryView()
      : renderTuneView();

    return `
      <div style="display:flex;flex-direction:column;height:100%;min-height:0;">
        <div style="display:flex;align-items:center;justify-content:space-between;gap:10px;padding-top:2px;">
          <div class="sub-nav-bar" role="tablist" aria-label="游戏与超分子功能">
            <button class="sub-tab-btn ${state.optiSubTab !== "library" ? "active" : ""}" data-opti-sub="tune" data-focusable="true">游戏配置与超分</button>
            <button class="sub-tab-btn ${state.optiSubTab === "library" ? "active" : ""}" data-opti-sub="library" data-focusable="true">游戏海报库</button>
          </div>
          <div style="display:flex;align-items:center;gap:8px;">
            <span style="font-size:11.5px;color:var(--text-muted);">专属功耗 · 刷新率 · FSR 4.1.2 · XeFG 一站式配置</span>
            <button id="btnOptiGoSettingsComps" class="bento-link-pill" data-focusable="true">组件与许可 ▸</button>
          </div>
        </div>
        <div style="flex:1;min-height:0;display:flex;flex-direction:column;">
          ${subContent}
        </div>
      </div>
    `;
  }

  // ---------------- QAM Overlay Views (Strictly <= 440px total width, Tab 1 Zero-Scroll) ----------------
  // ---------------- Game Bar 小组件（host-gamebar）：Armoury Crate 风格首页 + 详细页外壳 ----------------
  const GB_PAGE_TITLES = {
    handheld: "快捷总控",
    opti: "超分插帧",
    osd: "性能浮窗",
    controls: "陀螺仪与设置",
    plugins: "插件",
    screens: "多屏分配"
  };

  function gbIcon(kind) {
    const a = `viewBox="0 0 24 24" width="26" height="26" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"`;
    switch (kind) {
      case "sun": return `<svg ${a} width="20" height="20"><circle cx="12" cy="12" r="4"></circle><path d="M12 2v2M12 20v2M2 12h2M20 12h2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4"></path></svg>`;
      case "vol": return `<svg ${a} width="20" height="20"><polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"></polygon><path d="M15.5 8.5a5 5 0 0 1 0 7M18.5 5.5a9 9 0 0 1 0 13"></path></svg>`;
      case "screens": return `<svg ${a}><rect x="2" y="5" width="12" height="9" rx="1.5"></rect><rect x="10" y="10" width="12" height="9" rx="1.5"></rect></svg>`;
      case "osd": return `<svg ${a}><rect x="3" y="4" width="18" height="12" rx="2"></rect><path d="M7 12l3-3 3 2 4-4M8 20h8"></path></svg>`;
      case "opti": return `<svg ${a}><polygon points="13 2 3 14 12 14 11 22 21 10 12 10 13 2"></polygon></svg>`;
      case "gyro": return `<svg ${a}><circle cx="12" cy="12" r="3"></circle><path d="M12 3a9 9 0 0 1 9 9M12 21a9 9 0 0 1-9-9"></path></svg>`;
      case "plugins": return `<svg ${a}><path d="M12 22v-5M9 8V2M15 8V2M18 8v5a6 6 0 0 1-12 0V8z"></path></svg>`;
      case "console": return `<svg ${a}><rect x="3" y="4" width="18" height="14" rx="2"></rect><path d="M8 21h8M12 18v3"></path></svg>`;
      case "power": return `<svg ${a} width="20" height="20"><path d="M12 3v8"></path><path d="M6.3 6.3a8 8 0 1 0 11.4 0"></path></svg>`;
      case "desktop": return `<svg ${a} width="20" height="20"><rect x="2" y="4" width="20" height="13" rx="2"></rect><path d="M8 21h8M12 17v4"></path></svg>`;
      case "app": return `<svg ${a} width="20" height="20"><rect x="3" y="3" width="18" height="18" rx="4"></rect><path d="M9 9h6v6H9z"></path></svg>`;
      case "back": return `<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="15 18 9 12 15 6"></polyline></svg>`;
      default: return "";
    }
  }

  function gbVSlider(idPrefix, value, min, icon, label, disabled) {
    const pct = Math.max(min, Math.min(100, Number(value) || 0));
    return `
      <div class="gb-vslider ${disabled ? "is-disabled" : ""}" data-vslider="${idPrefix}" data-focusable="true" aria-label="${esc(label)}">
        <div class="gb-vtrack">
          <div id="${idPrefix}Fill" class="gb-vfill" style="width:${pct}%;"></div>
          <input id="${idPrefix}Range" class="gb-vrange" type="range" min="${min}" max="100" step="1" value="${pct}" ${disabled ? "disabled" : ""} aria-label="${esc(label)}" />
        </div>
        <span class="gb-vicon" aria-hidden="true">${icon}</span>
        <span id="${idPrefix}Val" class="gb-vval">${pct}</span>
      </div>
    `;
  }

  function renderGamebarHome() {
    const snap = state.snapshot || {};
    const sys = snap.systemControl || {};
    const hw = sys.hardwareService || {};
    const settings = snap.settings || {};
    const powerCtl = isPowerControlEnabled();
    const running = getRunningGame();
    const target = running || getActiveGame();
    const curTdp = settings.currentTdpWatts || 25;
    const hzOptions = buildRefreshOptions(sys);
    const activeRefreshVal = sys.isDynamicRefreshRate ? "drr" : String(sys.refreshRateHz || 120);
    const resText = sys.screenWidth && sys.screenHeight ? formatResShort(`${sys.screenWidth}x${sys.screenHeight}`) : "";
    const osdNames = ["关闭", "极简", "紧凑", "详细", "图表"];
    const osdLevel = settings.overlayLevel ?? 0;
    const gyro = getGyroSettings();
    const gyroOn = !!(gyro && (gyro.mouseEnabled || gyro.dsuEnabled));
    const pluginCount = (snap.plugins || []).filter((p) => p.enabled && p.isValid && (p.mount || []).includes("qam")).length;
    const msInfo = msTileInfo();
    const screenName = msForegroundLabel();
    const fg = msState().foreground;
    const fgFallback = gbIcon(fg && fg.kind === "desktop" ? "desktop" : "app");
    const fgIconUrl = fg ? (fg.kind === "app" ? fg.icon : "") : (target?.coverImageUrl || "");
    const fgName = fg ? (fg.kind === "desktop" ? "桌面" : (fg.name || "桌面")) : (running ? running.title : "桌面");
    const injected = !!target?.injection?.isInjected;
    const apu = sys.apuPowerWatts != null ? `${sys.apuPowerWatts.toFixed(1)}W` : "--W";
    const temp = sys.cpuTempC ? `${sys.cpuTempC}°C` : "--°C";

    const tile = (go, icon, status, name, extra = "") => `
      <button class="gb-tile ${extra}" data-gb-go="${go}" data-focusable="true">
        <span class="gb-tile-icon">${gbIcon(icon)}</span>
        <span class="gb-tile-status">${status}</span>
        <span class="gb-tile-name">${name}</span>
      </button>`;

    return `
      <div class="gb-home">
        <div class="gb-sliders">
          ${gbVSlider("bright", sys.brightnessPercent ?? 70, 5, gbIcon("sun"), "亮度", sys.brightnessSupported === false)}
          ${gbVSlider("vol", sys.volumePercent ?? 50, 0, gbIcon("vol"), "音量", false)}
        </div>
        <div class="gb-main">
          <button class="gb-row gb-fg" data-gb-go="handheld" data-focusable="true">
            <span class="gb-fg-icon">${fgIconUrl ? `<img src="${esc(fgIconUrl)}" alt="" data-fb="${esc(fgFallback)}" onerror="this.outerHTML=this.dataset.fb" />` : fgFallback}</span>
            <span class="gb-fg-name">${esc(fgName)}</span>
            ${screenName ? `<span class="gb-fg-screen">${esc(screenName)}</span>` : ""}
          </button>

          ${powerCtl ? `
            <button class="gb-row gb-power" data-gb-go="handheld" data-focusable="true">
              <span class="gb-row-icon">${gbIcon("power")}</span>
              <span class="gb-row-title">TDP</span>
              <span class="gb-row-status">${curTdp}W · ${esc(resolveTdpSceneLabel(curTdp))}</span>
            </button>
          ` : (state.accAvailable ? `
            <button class="gb-row gb-power" data-gb-acc="true" data-focusable="true">
              <span class="gb-row-icon">${gbIcon("power")}</span>
              <span class="gb-row-title">功耗与风扇</span>
              <span class="gb-row-status is-link">开启 Armoury Crate SE</span>
            </button>
          ` : "")}

          ${(() => {
            const ls = getLosslessStatus();
            const sub = ls?.installed && ls.profileSummary ? ` · ${esc(ls.profileSummary)}` : "";
            const st = !ls?.installed ? "未检测到" : ls.scaling === true ? "缩放中"
              : ls.scaling == null ? "状态未确认" : ls.running ? "待命" : "一键开启";
            return `
            <button class="gb-row gb-lossless ${ls?.scaling ? "is-on" : ""}" data-ls-toggle="true" data-focusable="true">
              <span class="gb-row-icon">${gbIcon("opti")}</span>
              <span class="gb-row-title">Lossless 缩放${sub}</span>
              <span class="gb-row-status">${st}</span>
            </button>`;
          })()}

          <div class="gb-card gb-refresh">
            <div class="gb-card-title"><span>刷新率</span>${resText ? `<span class="gb-card-sub">${esc(resText)}</span>` : ""}</div>
            ${renderSegmented("data-refresh-hz", hzOptions, activeRefreshVal, "compact full")}
          </div>

          <div class="gb-grid">
            ${msInfo.mirrored
              ? tile("screens", "screens", "镜像中", "多屏分配", "is-off")
              : tile("screens", "screens", `<span>${msInfo.count}</span> <span>块屏幕</span>`, "多屏分配")}
            ${tile("osd", "osd", osdLevel > 0 ? esc(osdNames[osdLevel] || "开启") : "关闭", "性能浮窗", osdLevel > 0 ? "is-on" : "is-off")}
            ${tile("opti", "opti", target ? (injected ? "已注入" : "未注入") : "无游戏", "超分插帧", injected ? "is-on" : "is-off")}
            ${tile("controls", "gyro", gyroOn ? "开" : "关", "陀螺仪", gyroOn ? "is-on" : "is-off")}
            ${tile("plugins", "plugins", `<span>${pluginCount}</span>`, "插件")}
            ${tile("handheld", "console", powerCtl ? (sys.cpuBoostMode === "aggressive" ? "满血" : (sys.cpuBoostMode === "efficient" ? "平衡" : "快捷操作")) : "快捷操作", "快捷总控")}
          </div>

          <div class="gb-foot">
            <span class="gb-foot-stat">APU ${apu} · ${temp}</span>
            <span class="gb-foot-keys"><span class="gb-key">A</span> <span>进入</span> · <span class="gb-key">B</span> <span>返回</span></span>
          </div>
        </div>
      </div>
    `;
  }

  // ---------------- 多屏分配（Game Bar 小组件）----------------
  // RPC：msGetDisplays / msGetWindows / msGetForeground / msMoveWindow / msFlashWindow
  //      msGetRules / msSaveRule / msDeleteRule / msSetTopologyExtend；事件 msDisplaysChanged / msRuleApplied
  const MS_MODES = [
    { v: "keep", label: "保持大小居中" },
    { v: "maximize", label: "最大化" },
    { v: "borderless", label: "无边框全屏" }
  ];
  const MS_MODE_SHORT = { keep: "居中", maximize: "最大化", borderless: "无边框全屏" };
  const MS_ERROR_TEXT = {
    ElevationRequired: "目标程序以管理员身份运行，请在设置中让 AllyDeck 以管理员身份运行",
    ExclusiveFullscreen: "目标程序正在独占全屏，无法移动。请先在游戏里改为窗口化或无边框",
    WindowGone: "该程序的窗口已经关闭",
    DisplayGone: "目标屏幕未连接",
    MoveTimeout: "等待窗口响应超时，请刷新确认当前位置",
    WindowCloaked: "窗口仍被隐藏或可见性无法确认，请先打开该窗口再重试",
    WindowOnOtherDesktop: "请切换到该窗口所在的虚拟桌面后再移屏",
    TopologyFailed: "切换失败，请到 Windows 显示设置里选择“扩展这些显示器”"
  };

  function msState() {
    if (!state.ms) {
      state.ms = {
        displays: [], windows: [], rules: [], foreground: null, mirrored: false, selfElevated: false,
        loaded: false, loading: false, error: "", windowsLoaded: false, windowError: "",
        sheet: null, busy: false, mode: "keep", remember: false,
        prevFocus: "", lastFgFetch: 0
      };
    }
    return state.ms;
  }

  function msNum(v, d = 0) { const n = Number(v); return Number.isFinite(n) ? n : d; }

  function msNormDisplays(res) {
    const arr = Array.isArray(res) ? res : (res?.displays || []);
    const list = arr.map((d, i) => ({
      id: String(d.id),
      index: msNum(d.index, i + 1),
      name: d.name || "",
      builtIn: !!d.isInternal,
      primary: !!d.isPrimary,
      x: msNum(d.bounds?.x),
      y: msNum(d.bounds?.y),
      w: msNum(d.bounds?.width, 1920),
      h: msNum(d.bounds?.height, 1080),
      hz: msNum(d.refreshRateHz)
    }));
    list.sort((a, b) => a.index - b.index);
    return list;
  }

  function msNormWindows(res) {
    const arr = Array.isArray(res) ? res : (res?.windows || []);
    return arr.map((w) => ({
      hwnd: String(w.hwnd),
      processId: w.processId,
      title: w.title || "",
      process: w.processName || "",
      icon: w.icon || "",
      displayId: w.displayId != null ? String(w.displayId) : "",
      locked: w.canMove === false,
      exclusive: !!w.exclusiveFullscreen
    }));
  }

  function msNormRules(res) {
    const arr = Array.isArray(res) ? res : (res?.rules || []);
    return arr.map((r) => ({
      id: String(r.id),
      process: r.processName || "",
      title: r.titleContains || "",
      displayId: r.displayId != null ? String(r.displayId) : "",
      displayName: r.displayName || "",
      mode: r.mode || "keep",
      enabled: r.enabled !== false,
      waiting: r.status === "waitingDisplay"
    }));
  }

  // msGetForeground / msForegroundChanged：{kind:"desktop"} 或 {window|name,icon,displayId}
  function msNormForeground(res) {
    if (!res || res.ok === false) return null;
    const w = res.window || ((res.name || res.title || res.processName) ? res : null);
    if (res.kind === "desktop" || !w) return { kind: "desktop", name: "", icon: "", displayId: res.displayId != null ? String(res.displayId) : "" };
    return {
      kind: "app",
      name: res.name || w.name || w.title || w.processName || "",
      icon: res.icon || w.icon || "",
      displayId: (res.displayId ?? w.displayId) != null ? String(res.displayId ?? w.displayId) : ""
    };
  }

  function msDisplayById(id) { return msState().displays.find((d) => d.id === String(id)) || null; }
  function msDisplayTitle(d) { return d.builtIn ? "机身" : (d.name || `屏幕 ${d.index}`); }
  function msWinName(w) { return w.title || w.process || "?"; }

  // 业务错误以 resolve({ok:false, errorCode, message}) 返回；调用层错误是 reject(Error)
  function msErrorCode(err) {
    if (err && typeof err === "object" && err.errorCode) return String(err.errorCode);
    return "";
  }

  function msErrorText(err) {
    const code = msErrorCode(err);
    if (code && MS_ERROR_TEXT[code]) return MS_ERROR_TEXT[code];
    const raw = typeof err === "string" ? err : (err?.message || "");
    return raw || "操作失败";
  }

  function msApplyDisplays(res) {
    const ms = msState();
    ms.displays = msNormDisplays(res);
    ms.mirrored = !!res?.mirrored;
  }

  async function msLoadWindows() {
    const windows = [];
    let offset = 0;
    let snapshotId = null;
    let selfElevated = false;
    do {
      const page = await rpc("msGetWindows", { includeIcons: true, snapshotId, offset }, 8000);
      if (msFailed(page)) throw page;
      windows.push(...msNormWindows(page));
      selfElevated = !!page.selfElevated;
      if (page.nextOffset == null) break;
      if (!page.snapshotId || page.nextOffset <= offset || (snapshotId && page.snapshotId !== snapshotId)) {
        throw new Error("窗口列表分页已失效，请刷新");
      }
      snapshotId = page.snapshotId;
      offset = page.nextOffset;
    } while (true);
    return { windows, selfElevated };
  }

  async function msReload(silent) {
    const ms = msState();
    if (ms.loading) return;
    ms.loading = true;
    if (!silent) {
      ms.error = "";
      ms.windowError = "";
    }
    try {
      const d = await rpc("msGetDisplays", {}, 8000);
      if (msFailed(d)) throw d;
      msApplyDisplays(d);
      ms.loaded = true;
      ms.error = "";
      if (IS_GAMEBAR && (state.qamTab === "screens" || state.qamTab === "home")) render();

      const [w, r, f] = await Promise.allSettled([
        msLoadWindows(),
        rpc("msGetRules", {}, 6000),
        rpc("msGetForeground", {}, 6000)
      ]);
      if (w.status === "fulfilled") {
        ms.windows = w.value.windows;
        ms.selfElevated = w.value.selfElevated;
        ms.windowsLoaded = true;
        ms.windowError = "";
      } else {
        ms.windowError = msErrorText(w.reason);
      }
      if (r.status === "fulfilled" && !msFailed(r.value)) ms.rules = msNormRules(r.value);
      if (f.status === "fulfilled" && !msFailed(f.value)) ms.foreground = msNormForeground(f.value);
      if (!msDisplayById(ms.selectedDisplayId)) ms.selectedDisplayId = msSelectedDisplay()?.id || "";
    } catch (err) {
      ms.error = msErrorText(err);
    } finally {
      ms.loading = false;
      if (IS_GAMEBAR && (state.qamTab === "screens" || state.qamTab === "home")) render();
    }
  }

  // 首页“当前程序”右侧的屏幕名：节流，仅在变化时重绘
  async function msRefreshForeground() {
    const ms = msState();
    if (Date.now() - ms.lastFgFetch < 4000) return;
    ms.lastFgFetch = Date.now();
    try {
      if (!ms.displays.length) msApplyDisplays(await rpc("msGetDisplays"));
      const f = await rpc("msGetForeground");
      const before = msForegroundSig();
      ms.foreground = msNormForeground(f);
      if (state.qamTab === "home" && msForegroundSig() !== before) render();
    } catch { /* 内核不支持时保持原样 */ }
  }

  function msForegroundDisplay() {
    const f = msState().foreground;
    return f && f.displayId != null ? msDisplayById(f.displayId) : null;
  }

  function msForegroundLabel() {
    const d = msForegroundDisplay();
    if (!d || msState().displays.length < 2) return "";
    return d.builtIn || !d.name ? `屏幕 ${d.index} · ${msDisplayTitle(d)}` : `屏幕 ${d.index} · ${d.name}`;
  }

  function msForegroundSig() {
    const f = msState().foreground;
    return f ? `${f.kind}|${f.name}|${f.icon}|${f.displayId}` : "";
  }

  function msOnForegroundChanged(data) {
    const ms = msState();
    const norm = data && (data.kind || data.window || data.name) ? msNormForeground(data) : null;
    if (!norm) { ms.lastFgFetch = 0; msRefreshForeground(); return; }
    const before = msForegroundSig();
    ms.foreground = norm;
    if (msForegroundSig() !== before && IS_GAMEBAR && (state.qamTab === "home" || state.qamTab === "screens")) render();
  }

  function msTileInfo() {
    const mu = state.snapshot?.multiScreen;
    return { count: mu?.displayCount ?? (msState().displays.length || 1), mirrored: !!(mu?.mirrored || msState().mirrored) };
  }

  function msFocusKey(element) {
    if (!element) return "";
    for (const [key, value] of Object.entries(element.dataset)) {
      if (key.startsWith("ms")) return `${key}:${value}`;
    }
    return "";
  }

  function msRestoreFocus(key, inSheet = false) {
    const items = getFocusableItems();
    const match = key ? items.findIndex((el) => msFocusKey(el) === key) : -1;
    const displayId = msSelectedDisplay()?.id;
    const fallback = inSheet
      ? items.findIndex((el) => el.dataset.msCancel)
      : items.findIndex((el) => displayId && el.dataset.msDisplay === displayId);
    state.focusIndex = match >= 0 ? match : Math.max(0, fallback);
  }

  function msOpenSheet(sheet) {
    const ms = msState();
    ms.prevFocus = msFocusKey(document.querySelector(".gp-focused"));
    ms.sheet = sheet;
    state.focusIndex = 0;
    render();
  }

  function msDismissSheet() {
    const ms = msState();
    ms.sheet = null;
    ms.restoreFocus = ms.prevFocus || "";
    state.focusIndex = 0;
  }

  function msCloseSheet() {
    if (!msState().sheet) return false;
    msDismissSheet();
    render();
    return true;
  }

  function msUniqueProcesses() {
    const seen = new Set();
    return msState().windows.filter((w) => {
      const k = (w.process || w.title).toLowerCase();
      if (seen.has(k)) return false;
      seen.add(k);
      return true;
    });
  }

  function msIcon(kind) {
    const a = `viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"`;
    if (kind === "lock") return `<svg ${a}><rect x="5" y="11" width="14" height="9" rx="2"></rect><path d="M8 11V8a4 4 0 0 1 8 0v3"></path></svg>`;
    if (kind === "warn") return `<svg ${a}><path d="M12 3l10 18H2L12 3z"></path><path d="M12 10v5M12 18v.5"></path></svg>`;
    if (kind === "trash") return `<svg ${a}><path d="M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13"></path></svg>`;
    return "";
  }

  function msSelectedDisplay() {
    const ms = msState();
    const hit = ms.selectedDisplayId ? msDisplayById(ms.selectedDisplayId) : null;
    if (hit) return hit;
    return msForegroundDisplay() || ms.displays[0] || null;
  }

  function renderMsLayout() {
    const ms = msState();
    const ds = ms.displays;
    const minX = Math.min(...ds.map((d) => d.x));
    const minY = Math.min(...ds.map((d) => d.y));
    const maxX = Math.max(...ds.map((d) => d.x + d.w));
    const maxY = Math.max(...ds.map((d) => d.y + d.h));
    const W = Math.max(1, maxX - minX);
    const H = Math.max(1, maxY - minY);
    const sel = msSelectedDisplay();
    const boxes = ds.map((d) => {
      const l = ((d.x - minX) / W) * 100;
      const t = ((d.y - minY) / H) * 100;
      const w = (d.w / W) * 100;
      const h = (d.h / H) * 100;
      const spec = `${d.w}×${d.h}${d.hz ? ` · ${Math.round(d.hz)}Hz` : ""}`;
      const isSel = sel && sel.id === d.id;
      return `
        <button type="button" class="gb-ms-screen ${isSel ? "is-fg" : ""}" data-ms-display="${esc(d.id)}" data-focusable="true" aria-pressed="${isSel ? "true" : "false"}" style="left:${l}%;top:${t}%;width:${w}%;height:${h}%;">
          <div class="gb-ms-screen-in">
            <span class="gb-ms-num">${d.index}</span>
            <span class="gb-ms-name">${esc(msDisplayTitle(d))}</span>
            <span class="gb-ms-spec">${esc(spec)}</span>
          </div>
        </button>`;
    }).join("");
    return `
      <div class="gb-card gb-ms-layout">
        <div class="gb-card-title"><span>屏幕布局</span><span class="gb-card-sub">${esc(sel ? `已选屏幕 ${sel.index} · 点选切换` : "")}</span></div>
        <div class="gb-ms-map" style="width:min(100%, calc(130px * ${W} / ${H}));aspect-ratio:${W} / ${H};">${boxes}</div>
      </div>`;
  }

  function renderMsWindowRow(w) {
    const d = msDisplayById(w.displayId);
    const target = d ? `→ 屏幕 ${d.index}` : "→ ?";
    const hint = w.exclusive ? `<span class="gb-ms-hint is-warn">疑似独占全屏，可能无法移动</span>`
      : (w.locked ? `<span class="gb-ms-hint">管理员程序，需要提权</span>` : "");
    const mark = w.exclusive ? `<span class="gb-ms-mark is-warn" title="疑似独占全屏">${msIcon("warn")}</span>`
      : (w.locked ? `<span class="gb-ms-mark" title="需要提权">${msIcon("lock")}</span>` : "");
    return `
      <button class="gb-ms-row" data-ms-win="${esc(w.hwnd)}" data-focusable="true">
        <span class="gb-row-icon">${w.icon ? `<img src="${esc(w.icon)}" alt="" onerror="this.style.display='none'" />` : gbIcon("app")}</span>
        <span class="gb-ms-rowtext">
          <span class="gb-row-title">${esc(msWinName(w))}</span>
          ${hint}
        </span>
        ${mark}
        <span class="gb-row-status">${esc(target)}</span>
      </button>`;
  }

  function renderMsRuleRow(r) {
    const d = msDisplayById(r.displayId);
    const waiting = !d || r.waiting;
    const where = waiting ? "等待屏幕" : `屏幕 ${d.index}`;
    const titlePart = r.title ? `「${r.title}」` : "";
    const name = d && !waiting ? msDisplayTitle(d) : (r.displayName || "");
    return `
      <div class="gb-ms-rule ${r.enabled ? "" : "is-off"}">
        <span class="gb-ms-rowtext">
          <span class="gb-row-title">${esc(r.process)}${titlePart ? ` ${esc(titlePart)}` : ""}</span>
          <span class="gb-ms-hint ${waiting ? "is-warn" : ""}">${esc(where)}${name && name !== where ? ` · ${esc(name)}` : ""} · ${MS_MODE_SHORT[r.mode] || r.mode}</span>
        </span>
        <button class="cw-switch ${r.enabled ? "on" : ""}" role="switch" aria-checked="${r.enabled}" aria-label="启用规则" data-ms-rule-toggle="${esc(r.id)}" data-focusable="true"><span class="cw-switch-thumb"></span></button>
        <button class="gb-ms-icon-btn" aria-label="删除规则" data-ms-rule-del="${esc(r.id)}" data-focusable="true">${msIcon("trash")}</button>
      </div>`;
  }

  function renderMsSheet() {
    const ms = msState();
    const s = ms.sheet;
    if (!s) return "";
    let inner = "";
    if (s.type === "move") {
      const w = s.win;
      const cur = w ? w.displayId : "";
      const title = s.rule ? `新建规则 · ${s.process}` : msWinName(w);
      inner = `
        <div class="gb-sheet-title">${esc(title)}</div>
        <div class="gb-sheet-label">${s.rule ? "总是放到" : "移到"}</div>
        <div class="gb-sheet-list">
          ${ms.displays.map((d) => `
            <button class="gb-sheet-opt ${s.target === d.id ? "is-sel" : ""}" data-ms-target="${esc(d.id)}" data-focusable="true" ${!s.rule && d.id === cur ? "disabled" : ""}>
              <span>${s.rule ? "" : "移到 "}屏幕 ${d.index} · ${esc(msDisplayTitle(d))}</span>
              ${!s.rule && d.id === cur ? `<span class="gb-ms-hint">当前</span>` : ""}
            </button>`).join("")}
        </div>
        <div class="gb-sheet-label">放置方式</div>
        <div class="gb-sheet-seg">
          ${MS_MODES.map((m) => `<button class="seg-btn ${ms.mode === m.v ? "active" : ""}" data-ms-mode="${m.v}" data-focusable="true">${m.label}</button>`).join("")}
        </div>
        ${s.rule ? "" : `
        <div class="gb-sheet-switch">
          <span>记住：以后自动放到这块屏幕</span>
          <button class="cw-switch ${ms.remember ? "on" : ""}" role="switch" aria-checked="${ms.remember}" aria-label="记住：以后自动放到这块屏幕" data-ms-remember="true" data-focusable="true"><span class="cw-switch-thumb"></span></button>
        </div>
        ${getLosslessStatus()?.installed ? `
        <div class="gb-sheet-switch">
          <span>移动后开启 Lossless 缩放</span>
          <button class="cw-switch ${ms.losslessAfterMove ? "on" : ""}" role="switch" aria-checked="${!!ms.losslessAfterMove}" aria-label="移动后开启 Lossless 缩放" data-ms-lossless="true" data-focusable="true"><span class="cw-switch-thumb"></span></button>
        </div>` : ""}`}
        <div class="gb-sheet-actions">
          <button class="btn" data-ms-cancel="true" data-focusable="true">取消 [B]</button>
          <button class="btn btn-primary" data-ms-confirm="true" data-focusable="true" ${s.target ? "" : "disabled"}>${s.rule ? "保存规则" : "确认移动"}</button>
        </div>`;
    } else if (s.type === "pick") {
      const procs = msUniqueProcesses();
      inner = `
        <div class="gb-sheet-title">新建规则：选择程序</div>
        <div class="gb-sheet-list gb-sheet-scroll">
          ${procs.length ? procs.map((w) => `
            <button class="gb-sheet-opt" data-ms-pick="${esc(w.hwnd)}" data-focusable="true"><span>${esc(msWinName(w))}</span><span class="gb-ms-hint">${esc(w.process)}</span></button>`).join("")
            : `<div class="gb-ms-hint">没有正在运行的程序</div>`}
        </div>
        <div class="gb-sheet-actions"><button class="btn" data-ms-cancel="true" data-focusable="true">取消 [B]</button></div>`;
    } else if (s.type === "confirm") {
      inner = `
        <div class="gb-sheet-title">${esc(s.title)}</div>
        <div class="gb-sheet-text">${esc(s.text)}</div>
        <div class="gb-sheet-actions">
          <button class="btn" data-ms-cancel="true" data-focusable="true">取消 [B]</button>
          <button class="btn btn-primary" data-ms-confirm="true" data-focusable="true">${esc(s.confirm)}</button>
        </div>`;
    } else if (s.type === "elevation") {
      inner = `
        <div class="gb-sheet-title">无法移动该程序</div>
        <div class="gb-sheet-text">${esc(MS_ERROR_TEXT.ElevationRequired)}</div>
        <div class="gb-sheet-actions">
          <button class="btn" data-ms-cancel="true" data-focusable="true">知道了 [B]</button>
          <button class="btn btn-primary" data-ms-settings="true" data-focusable="true">前往设置</button>
        </div>`;
    }
    return `<div class="gb-sheet-backdrop" id="gbSheet"><div class="gb-sheet" role="dialog" aria-modal="true">${inner}</div></div>`;
  }

  function renderGamebarScreens() {
    const ms = msState();
    if (!ms.loaded && !ms.error) {
      if (!ms.loading) msReload();
      return `<div class="qam-body"><div class="gb-soon"><span class="gb-soon-icon">${gbIcon("screens")}</span><span>正在读取屏幕…</span></div></div>`;
    }
    if (ms.error) {
      return `<div class="qam-body"><div class="gb-soon">
        <span class="gb-soon-icon">${gbIcon("screens")}</span><strong>无法读取屏幕</strong><span>${esc(ms.error)}</span>
        <button class="btn" data-ms-refresh="true" data-focusable="true">重试</button></div></div>`;
    }
    const mirrored = !!(state.snapshot?.multiScreen?.mirrored || ms.mirrored);
    const count = ms.displays.length;
    let body = "";
    if (mirrored) {
      body = `
        <div class="gb-soon gb-ms-empty">
          <span class="gb-soon-icon">${gbIcon("screens")}</span>
          <strong>当前是镜像模式</strong>
          <span>镜像时两块屏幕显示同样的内容，需要先切换为扩展才能分别放置程序。</span>
          <button class="btn btn-primary" data-ms-extend="true" data-focusable="true">切换为扩展</button>
        </div>`;
    } else if (count < 2) {
      body = `
        <div class="gb-soon gb-ms-empty">
          <span class="gb-soon-icon gb-ms-illus"><svg viewBox="0 0 64 40" width="96" height="60" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="6" width="26" height="18" rx="2.5"></rect><path d="M11 30h10M16 24v6"></path><rect x="36" y="12" width="26" height="18" rx="2.5" stroke-dasharray="3 3" opacity=".55"></rect><path d="M49 18v6M46 21h6" opacity=".55"></path></svg></span>
          <strong>只检测到一块屏幕</strong>
          <span>接上第二块屏幕后，就可以在这里分配程序</span>
        </div>`;
    } else {
      const sel = msSelectedDisplay();
      const visibleWins = sel ? ms.windows.filter((w) => !w.displayId || w.displayId === sel.id) : ms.windows;
      const progTitle = sel ? `屏幕 ${sel.index} 上运行的程序` : "正在运行的程序";
      const emptyHint = sel ? `屏幕 ${sel.index} 上暂无可分配的程序窗口` : "没有可分配的程序窗口";
      body = `
        ${renderMsLayout()}
        <div class="gb-card gb-ms-programs">
          <div class="gb-card-title"><span>${esc(progTitle)}</span><span class="gb-card-sub">${visibleWins.length}</span></div>
          <div class="gb-ms-list">
            ${ms.windowError ? `<div class="gb-ms-hint is-warn">${esc(ms.windowError)} <button class="btn" data-ms-refresh="true" data-focusable="true">重试</button></div>` : ""}
            ${visibleWins.length ? visibleWins.map(renderMsWindowRow).join("") :
              ms.windowsLoaded && !ms.windowError ? `<div class="gb-ms-hint gb-ms-none">${esc(emptyHint)}</div>` :
              ms.loading ? '<div class="gb-ms-hint gb-ms-none">正在读取窗口…</div>' : ""}
          </div>
        </div>
        <div class="gb-card gb-ms-rules">
          <div class="gb-card-title"><span>自动规则</span><span class="gb-card-sub">程序打开时自动放到指定屏幕</span></div>
          ${ms.rules.length ? ms.rules.map(renderMsRuleRow).join("") : `<div class="gb-ms-hint gb-ms-none">还没有规则</div>`}
          <button class="btn gb-ms-newrule" data-ms-newrule="true" data-focusable="true">＋ 新建规则</button>
        </div>`;
    }
    return `<div class="qam-body gb-ms">${body}</div>${renderMsSheet()}`;
  }

  function msToastError(err) {
    showToast(msErrorText(err), "error");
    if (msErrorCode(err) === "ElevationRequired") {
      msState().sheet = { type: "elevation" };
      state.focusIndex = 0;
      render();
    }
  }

  function msFailed(res) { return !res || res.ok === false; }

  async function msDoMove() {
    const ms = msState();
    const s = ms.sheet;
    if (!s || ms.busy || !s.target) return;
    ms.busy = true;
    const failOut = (err) => {
      ms.busy = false;
      if (ms.sheet === s) {
        msDismissSheet();
        msToastError(err);
        if (!ms.sheet) render();
      } else {
        showToast(msErrorText(err), "error");
      }
      msReload(true);
    };
    try {
      if (s.rule) {
        const d = msDisplayById(s.target);
        const res = await rpc("msSaveRule", { rule: { id: null, processName: s.process, titleContains: null, displayId: s.target, displayName: d ? msDisplayTitle(d) : "", mode: ms.mode, enabled: true } });
        if (msFailed(res)) return failOut(res || "");
        showToast("规则已保存", "success");
      } else {
        const res = await rpc("msMoveWindow", {
          hwnd: s.win.hwnd, processId: s.win.processId, displayId: s.target,
          mode: ms.mode, remember: ms.remember, scaleAfterMove: ms.losslessAfterMove
        }, ms.losslessAfterMove ? 22000 : 7000);
        if (msFailed(res)) return failOut(res || "");
        if (String(res.hwnd).toLowerCase() !== s.win.hwnd.toLowerCase() || String(res.displayId) !== s.target) {
          return failOut({ message: "无法核对移屏结果，请刷新后确认窗口位置" });
        }
        const screen = msDisplayById(s.target)?.index || "";
        if (ms.losslessAfterMove && !res.lossless?.ok) {
          showToast(`已移到屏幕 ${screen}，但缩放未确认：${msErrorText(res.lossless)}`, "error");
        } else if (ms.losslessAfterMove) {
          showToast(`已移到屏幕 ${screen} 并开启 Lossless 缩放`, "success");
        } else {
          showToast(`已移到屏幕 ${screen}`.trim(), "success");
        }
      }
      if (ms.sheet === s) msDismissSheet();
      ms.busy = false;
      render();
      await msReload(true);
    } catch (err) {
      failOut(err);
    }
  }

  async function msDoConfirm() {
    const s = msState().sheet;
    if (!s || s.type !== "confirm") return;
    const run = s.run;
    msDismissSheet();
    render();
    try {
      const res = await run();
      if (msFailed(res)) msToastError(res || "");
    } catch (err) {
      msToastError(err);
    }
  }

  function msFlashFocused() {
    const el = getFocusableItems()[state.focusIndex];
    const hwnd = el?.dataset?.msWin;
    if (!hwnd) return;
    rpc("msFlashWindow", { hwnd })
      .then((res) => { if (msFailed(res)) { showToast(msErrorText(res || ""), "error"); if (msErrorCode(res) === "WindowGone") msReload(true); } })
      .catch((err) => showToast(msErrorText(err), "error"));
  }

  function msRefreshNow() {
    msReload(false);
    showToast("已刷新", "info");
  }

  // 返回 true 表示已消费 B
  function msHandleBack() {
    return IS_GAMEBAR && state.qamTab === "screens" && msCloseSheet();
  }

  function bindGamebarScreensEvents() {
    const ms = msState();
    const on = (sel, fn) => document.querySelectorAll(sel).forEach((el) => el.addEventListener("click", () => fn(el)));
    on("[data-ms-refresh]", () => msReload(false));
    on("[data-ms-display]", (el) => {
      ms.selectedDisplayId = el.dataset.msDisplay;
      ms.restoreFocus = msFocusKey(el);
      render();
    });
    on("[data-ms-win]", (el) => {
      const w = ms.windows.find((x) => x.hwnd === el.dataset.msWin);
      if (!w) return;
      ms.mode = "keep";
      ms.remember = false;
      ms.losslessAfterMove = false;
      msOpenSheet({ type: "move", win: w, target: (ms.displays.find((d) => d.id !== w.displayId) || {}).id || "", rule: false });
    });
    on("[data-ms-target]", (el) => {
      ms.sheet.target = el.dataset.msTarget;
      render();
    });
    on("[data-ms-mode]", (el) => {
      ms.mode = el.dataset.msMode;
      render();
    });
    on("[data-ms-remember]", () => {
      ms.remember = !ms.remember;
      render();
    });
    on("[data-ms-lossless]", () => {
      ms.losslessAfterMove = !ms.losslessAfterMove;
      render();
    });
    on("[data-ms-cancel]", () => msCloseSheet());
    on("[data-ms-settings]", () => { msCloseSheet(); rpc("showConsole", { tab: "controls" }).catch(() => {}); });
    on("[data-ms-confirm]", () => {
      if (ms.sheet?.type === "move") msDoMove();
      else msDoConfirm();
    });
    on("[data-ms-newrule]", () => msOpenSheet({ type: "pick" }));
    on("[data-ms-pick]", (el) => {
      const w = ms.windows.find((x) => x.hwnd === el.dataset.msPick);
      if (!w) return;
      ms.mode = "keep";
      ms.sheet = { type: "move", win: w, process: w.process || w.title, target: "", rule: true };
      state.focusIndex = 0;
      render();
    });
    on("[data-ms-rule-toggle]", async (el) => {
      const r = ms.rules.find((x) => x.id === el.dataset.msRuleToggle);
      if (!r) return;
      try {
        const res = await rpc("msSaveRule", { rule: { id: r.id, processName: r.process, titleContains: r.title || null, displayId: r.displayId, displayName: r.displayName, mode: r.mode, enabled: !r.enabled } });
        if (msFailed(res)) { msToastError(res || ""); return; }
        r.enabled = !r.enabled;
      render();
      } catch (err) {
        msToastError(err);
      }
    });
    on("[data-ms-rule-del]", (el) => {
      const r = ms.rules.find((x) => x.id === el.dataset.msRuleDel);
      if (!r) return;
      msOpenSheet({
        type: "confirm", title: "删除规则", text: `删除「${r.process}」的自动放置规则？`, confirm: "删除",
        run: async () => {
          const res = await rpc("msDeleteRule", { id: r.id });
          if (msFailed(res)) return res;
          showToast("规则已删除", "success");
          await msReload(true);
        }
      });
    });
    on("[data-ms-extend]", () => msOpenSheet({
      type: "confirm", title: "切换为扩展模式", text: "屏幕可能会闪烁几秒，窗口位置也可能变化。要继续吗？", confirm: "切换为扩展",
      run: async () => {
        const res = await rpc("msSetTopologyExtend");
        if (msFailed(res)) return res;
        showToast("正在切换为扩展模式…", "info");
      }
    }));
  }

  function handleMsRuleApplied(data) {
    if (!data) return;
    const name = data.processName || "";
    if (data.ok === false) {
      showToast(`自动规则未能生效${name ? `（${name}）` : ""}：${msErrorText(data)}`, "error");
    } else {
      const d = msDisplayById(data.displayId);
      showToast(`已按规则把 ${name} 放到${d ? `屏幕 ${d.index}` : "指定屏幕"}`, "success");
    }
    if (IS_GAMEBAR && state.qamTab === "screens") msReload(true);
  }

  function renderQamView() {
    if (!IS_GAMEBAR) return renderQamViewInner();
    if (state.qamTab === "home") return renderGamebarHome();
    const title = GB_PAGE_TITLES[state.qamTab] || "";
    const body = state.qamTab === "screens" ? renderGamebarScreens() : renderQamViewInner();
    return `
      <div class="gb-detail">
        <div class="gb-detail-head">
          <button class="gb-back" data-gb-back="true" data-focusable="true">${gbIcon("back")}<span>首页</span></button>
          <strong class="gb-detail-title">${title}</strong>
        </div>
        <div class="gb-detail-body">${body}</div>
      </div>
    `;
  }

  function getLosslessStatus() {
    return state.snapshot?.lossless ?? state.gamebarLosslessStatus;
  }

  function applyLosslessStatus(status) {
    if (!status) return;
    const previous = getLosslessStatus();
    if (state.snapshot) state.snapshot.lossless = status;
    if (IS_GAMEBAR) {
      state.gamebarLosslessStatus = status;
      if ((state.qamTab === "home" || state.qamTab === "screens") &&
          (!previous || Object.keys(status).some(key => previous[key] !== status[key]))) render();
    }
  }

  function losslessDetectionReason(status) {
    switch (status?.installErrorCode) {
      case "SteamPathNotFound": return "未找到 Steam 安装路径。";
      case "NotInstalled": return "Steam 库中未安装 Lossless Scaling。";
      case "ManifestMissing": return "未找到 Lossless Scaling 的 Steam 安装清单。";
      case "ManifestInvalid": return "Lossless Scaling 的 Steam 安装清单缺少有效的安装目录。";
      case "ManifestUnreadable": return "无法读取 Lossless Scaling 的 Steam 安装清单。";
      case "ExecutableMissing": return "已找到 Steam 安装清单，但缺少 LosslessScaling.exe。";
      case "DetectionFailed": return "检测失败，请重试。";
      default: return "还未取得检测结果。";
    }
  }

  function openLosslessDetection() {
    const modal = document.getElementById("modalBackdrop");
    const body = document.getElementById("modalBody");
    document.getElementById("modalTitle").textContent = "Lossless 缩放";
    document.getElementById("modalSubtitle").textContent = "";
    body.innerHTML = `<p data-ls-reason aria-live="polite"></p>
      <button class="btn btn-primary" data-ls-retry="true" data-focusable="true">重新检测</button>`;
    const reason = body.querySelector("[data-ls-reason]");
    const retry = body.querySelector("[data-ls-retry]");
    reason.textContent = losslessDetectionReason(getLosslessStatus());
    modal.classList.remove("hidden");
    state.focusIndex = getFocusableItems().indexOf(retry);
    applySpatialFocus();

    retry.addEventListener("click", async () => {
      retry.disabled = true;
      reason.textContent = "正在检测…";
      try {
        const status = await rpc("lsGetStatus", { refresh: true }, 8000);
        applyLosslessStatus(status);
        if (status?.installed) {
          if (body.contains(retry) && !modal.classList.contains("hidden"))
            document.getElementById("btnCloseModal").click();
          showToast("已检测到 Lossless Scaling", "success");
        } else {
          reason.textContent = losslessDetectionReason(status);
        }
      } catch (err) {
        reason.textContent = err?.message || "检测失败，请重试。";
      } finally {
        retry.disabled = false;
        if (body.contains(retry) && !modal.classList.contains("hidden")) {
          state.focusIndex = getFocusableItems().indexOf(retry);
          applySpatialFocus();
        }
      }
    });
  }

  function bindGamebarEvents() {
    document.querySelectorAll("[data-gb-go]").forEach((el) => {
      el.addEventListener("click", () => {
        state.qamTab = el.dataset.gbGo;
        state.activePluginId = null;
        state.qamOptiSubView = "tune";
        state.focusIndex = 0;
        render();
        if (state.qamTab === "screens") msReload(true);
      });
    });
    document.querySelectorAll("[data-gb-back]").forEach((el) => {
      el.addEventListener("click", () => gamebarGoHome());
    });
    if (state.qamTab === "screens") bindGamebarScreensEvents();
    document.querySelector("[data-gb-console]")?.addEventListener("click", () => rpc("showConsole").catch(() => {}));
    document.querySelector("[data-lossless-probe]")?.addEventListener("click", async (ev) => {
      const btn = ev.currentTarget;
      if (btn) btn.disabled = true;
      showToast("正在采集 Lossless Scaling 探针…", "info");
      try {
        const res = await rpc("runLosslessProbe", { openIssue: true }, 12000);
        const outcomes = [
          res?.file?.ok ? "报告已保存到本地" : "保存报告失败",
          res?.clipboard?.ok ? "已复制到剪贴板" : "复制到剪贴板失败",
          res?.browser?.ok ? "已请求默认浏览器打开 GitHub" : "打开 GitHub 失败"
        ];
        showToast(outcomes.join(" · "), res?.ok ? "success" : "error");
        const modal = document.getElementById("modalBackdrop");
        document.getElementById("modalTitle").textContent = "Lossless Scaling 探针报告";
        document.getElementById("modalSubtitle").textContent = res?.savedPath || "";
        document.getElementById("modalBody").innerHTML =
          `<p>${esc(outcomes.join(" · "))}</p>${res?.report ? `<pre style="white-space:pre-wrap">${esc(res.report)}</pre>` : ""}`;
        modal.classList.remove("hidden");
        applySpatialFocus();
      } catch (err) {
        showToast(err?.message || "探针采集失败", "error");
      } finally {
        if (btn) btn.disabled = false;
      }
    });
    document.querySelector("[data-gb-acc]")?.addEventListener("click", async () => {
      try {
        const res = await rpc("armouryCrate", { action: "launch" });
        if (!res?.launched) showToast("未找到 Armoury Crate SE", "error");
      } catch (err) {
        showToast(err.message, "error");
      }
    });
    document.querySelector("[data-ls-toggle]")?.addEventListener("click", async (ev) => {
      const cur = getLosslessStatus();
      if (!cur?.installed) {
        openLosslessDetection();
        return;
      }
      const btn = ev.currentTarget;
      if (btn) btn.disabled = true;
      showToast(cur?.scaling ? "正在关闭 Lossless 缩放…" : "正在触发 Lossless 缩放…", "info");
      try {
        const res = await rpc("lsToggle", {}, 15000);
        if (res?.status) applyLosslessStatus(res.status);
        if (!res?.ok) {
          showToast(res?.message || "Lossless Scaling 触发失败", "error");
        } else if (res.action === "stopped") {
          showToast("已关闭 Lossless 缩放", "success");
        } else if (res.action === "launched_and_started") {
          showToast(`已启动并开启 Lossless 缩放 (${res.status?.hotkeyText || ""})`, "success");
        } else {
          showToast(`已开启 Lossless 缩放 (${res.status?.hotkeyText || ""})`, "success");
        }
        if (IS_GAMEBAR && state.qamTab === "home") render();
      } catch (err) {
        showToast(err?.message || "Lossless Scaling 调用失败", "error");
      } finally {
        if (btn) btn.disabled = false;
      }
    });
  }

  function gamebarGoHome() {
    state.qamTab = "home";
    state.activePluginId = null;
    state.qamOptiSubView = "tune";
    state.focusIndex = 0;
    render();
  }

  // ---- Game Bar「超分插帧」分组渲染（超分 / 插帧 / 帧率上限 / 垂直同步，各带标题） ----
  function gbNothingToInject(cfg) {
    return (cfg.srMode || "fsr4_int8") === "native" && (cfg.fgType || "xefg") === "nofg";
  }

  function gbInjectSummary(cfg) {
    if (gbNothingToInject(cfg)) return "超分和插帧都已关闭，无需注入";
    const srNames = { fsr4_int8: "FSR4", fsr4_int8_lite: "FSR4 Lite", xess: "XeSS", fsr31: "FSR3.1", fsr3: "FSR3.1" };
    const fgType = cfg.fgType || "xefg";
    const srOn = (cfg.srMode || "fsr4_int8") !== "native";
    const fgOn = fgType !== "nofg";
    let fgName = "";
    if (fgType === "xefg") {
      const mult = Math.min(4, Math.max(2, Number(cfg.xeFgMultiplier) || 2));
      fgName = `XeFG ${mult}X`;
      if (cfg.xeFgDynamicMfg) {
        const t = Number(cfg.xeFgDynamicTargetFps) || 0;
        fgName += t >= 10 ? `（DMFG ${t}）` : "（DMFG 自动）";
      }
    } else if (fgType === "optifg") {
      fgName = "OptiFG";
    } else {
      fgName = fgType;
    }
    const srName = srNames[cfg.srMode] || cfg.srMode;
    let head;
    if (srOn && fgOn) head = `${srName} 超分 + ${fgName}`;
    else if (srOn) head = `仅超分（${srName}）`;
    else head = `仅插帧（${fgName}）`;
    const cap = Number(cfg.framerateLimit) > 0 ? `${cfg.framerateLimit} 帧` : "不限帧";
    const vs = { on: "防撕裂", auto: "跟随游戏", off: "垂直同步关闭" }[cfg.vsyncMode || "on"] || "防撕裂";
    return `将注入：${head} · ${cap} · ${vs}`;
  }

  // 分段按钮：offValue 命中且被选中时用灰色，其它选中项用红色
  function renderGbSeg(attr, options, current, offValue = null) {
    return `
      <div class="gb-seg">
        ${options.map((o) => {
          const on = String(current) === String(o.value);
          const off = on && offValue !== null && String(o.value) === String(offValue);
          return `<button class="gb-seg-btn ${on ? "is-on" : ""} ${off ? "is-off" : ""}" ${attr}="${esc(o.value)}" role="radio" aria-checked="${on}" data-focusable="true">${esc(o.label)}</button>`;
        }).join("")}
      </div>`;
  }

  function renderGbGroup(title, hint, body, extraClass = "") {
    return `
      <div class="gb-opti-group ${extraClass}">
        <div class="gb-opti-head"><strong class="gb-opti-title">${esc(title)}</strong>${hint ? `<span class="gb-opti-hint">${esc(hint)}</span>` : ""}</div>
        ${body}
      </div>`;
  }

  function renderGbOptiGroups(cfg) {
    const sr = cfg.srMode || "fsr4_int8";
    const fg = cfg.fgType || "xefg";
    const mult = Math.min(4, Math.max(2, Number(cfg.xeFgMultiplier) || 2));
    const dmfg = !!cfg.xeFgDynamicMfg;
    const dmfgTarget = (Number(cfg.xeFgDynamicTargetFps) || 0) >= 10 ? Number(cfg.xeFgDynamicTargetFps) : 0;

    const srGroup = renderGbGroup("① 超分辨率",
      sr === "native" ? "已关闭 · 原生分辨率渲染" : "降低渲染分辨率再放大，提帧",
      renderGbSeg("data-sr-mode", [
        { value: "native", label: "关闭" },
        { value: "fsr4_int8", label: "FSR4" },
        { value: "fsr4_int8_lite", label: "FSR4 Lite" },
        { value: "xess", label: "XeSS" },
        { value: "fsr31", label: "FSR3.1" }
      ], sr, "native"));

    const fgSub = fg === "xefg" ? `
      <div class="gb-opti-sub">
        ${renderGbGroup("插帧倍率", "", renderGbSeg("data-xefg-mult", [
          { value: "2", label: "2X" }, { value: "3", label: "3X" }, { value: "4", label: "4X" }
        ], String(mult)), "is-sub")}
        <div class="gb-opti-group is-sub">
          <div class="gb-opti-switch-row">
            <div class="gb-opti-switch-copy">
              <strong class="gb-opti-title">动态多帧 DMFG</strong>
              <span class="gb-opti-hint">按目标帧率自动在 1X–${mult}X 间切换</span>
            </div>
            ${renderSwitch("swXeFgDmfg", dmfg)}
          </div>
        </div>
        ${dmfg ? renderGbGroup("DMFG 目标帧率", "", renderGbSeg("data-xefg-dmfg-fps", [
          { value: "0", label: "自动" }, { value: "60", label: "60" }, { value: "90", label: "90" }, { value: "120", label: "120" }
        ], String(dmfgTarget)), "is-sub") : ""}
      </div>` : "";

    const fgGroup = renderGbGroup("② 帧生成（插帧）", "在真实帧之间补帧",
      renderGbSeg("data-fg-type", [
        { value: "nofg", label: "关闭" },
        { value: "xefg", label: "XeFG" },
        { value: "optifg", label: "OptiFG" }
      ], fg, "nofg") + fgSub);

    const capGroup = renderGbGroup("③ 帧率上限", "",
      renderGbSeg("data-fps-limit", [
        { value: "0", label: "不限" }, { value: "60", label: "60" }, { value: "90", label: "90" }, { value: "116", label: "116" }
      ], String(cfg.framerateLimit || 0)));

    const vsyncGroup = renderGbGroup("④ 垂直同步", "",
      renderGbSeg("data-vsync-mode", [
        { value: "on", label: "防撕裂" }, { value: "auto", label: "跟随游戏" }, { value: "off", label: "关闭" }
      ], cfg.vsyncMode || "on"));

    return `
      <div class="gb-opti-card">${srGroup}${fgGroup}</div>
      <div class="gb-opti-card">${capGroup}${vsyncGroup}</div>`;
  }

  function renderQamViewInner() {
    const snap = state.snapshot || {};
    const sys = snap.systemControl || {};
    const hw = sys.hardwareService || {};
    const settings = snap.settings || {};
    const frozen = snap.frozenGames || [];
    const active = getActiveGame();
    const games = snap.games || [];
    const daemonVer = hw.daemonVersion || 0;
    const vramUsedGb = ((sys.vramUsedMb || 0) / 1024).toFixed(1);
    const vramTotalGb = sys.vramTotalMb > 0 ? (sys.vramTotalMb / 1024).toFixed(0) : "16";
    const sharedGb = ((sys.sharedVramUsedMb || 0) / 1024).toFixed(1);

    const sunSvg = `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="2"><circle cx="12" cy="12" r="4"></circle><path d="M12 2v2M12 20v2M2 12h2M20 12h2"></path></svg>`;
    const volSvg = `<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="2"><polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"></polygon><path d="M15.54 8.46a5 5 0 0 1 0 7.07"></path></svg>`;

    if (state.qamTab === "handheld") {
      const powerCtl = isPowerControlEnabled();
      const curTdp = settings.currentTdpWatts || 40;
      const qamTargetText = powerCtl
        ? ` / ${curTdp}W`
        : (hw.hwStapmLimitWatts != null ? ` / ${Math.round(hw.hwStapmLimitWatts)}W` : "");
      const customPresets = (settings.customTdpPresets && settings.customTdpPresets.length)
        ? settings.customTdpPresets
        : [10, 15, 20, 25, 30, 45, 60];
      const fanMode = normalizeFanModeUi(settings.fanMode);
      const manualFanPct = settings.manualFanPercent || 55;
      const boostMode = sys.cpuBoostMode || "off";
      const osdLevel = settings.overlayLevel ?? 0;
      const rtssLimit = sys.rtssInstalled ? (sys.rtssFpsLimit ?? settings.rtssFpsLimit ?? 0) : (settings.rtssFpsLimit ?? 0);
      const rtssInstalled = !!sys.rtssInstalled;
      const customApps = Array.isArray(settings.customQuickActions) ? settings.customQuickActions : [];
      const apuStr = sys.apuPowerWatts != null ? `${sys.apuPowerWatts.toFixed(1)}W` : "--W";
      const rpm = hw.fanRpm || 0;
      const hzOptions = buildRefreshOptions(sys);
      const activeRefreshVal = sys.isDynamicRefreshRate ? "drr" : String(sys.refreshRateHz || 120);
      const runningNow = getRunningGame();

      const perGameProfiles = settings.perGameProfiles || {};
      const gamePerf = runningNow ? (perGameProfiles[runningNow.id] || {
        gameId: runningNow.id,
        gameName: runningNow.title,
        enabled: false,
        tdpWatts: curTdp,
        refreshRateHz: 0,
        cpuMaxFreqMhz: 0
      }) : null;

      return `
        <div class="qam-body qam-zero-scroll">
          <div class="qam-live-ribbon">
            <span id="qamRibbonLeft" style="color:var(--text-primary);">${sys.currentFps > 0 ? `${sys.currentFps} FPS · ` : ""}APU ${apuStr}${qamTargetText}</span>
            <span id="qamRibbonRight" style="color:var(--text-secondary);">C${sys.cpuTempC || "--"}°/G${sys.gpuTempC || "--"}° · ${rpm}R</span>
          </div>

          ${!hw.serviceRunning ? `
            <button id="btnInstallHwSvc" class="btn btn-sm btn-primary" style="width:100%;" data-focusable="true">${powerCtl ? "一键启用 TDP / 风扇直控" : "启用硬件读数"}</button>
          ` : !hw.smuReady ? `
            <div style="display:flex;gap:6px;width:100%;">
              <button id="btnInstallHwSvc" class="btn btn-sm btn-primary" style="flex:1;" data-focusable="true">重试启动 PawnIO 驱动</button>
              <button id="btnOpenPawnIo" class="btn btn-sm" data-focusable="true">下载驱动</button>
            </div>
          ` : ""}

${powerCtl ? `
          <!-- 1. TDP Power Slider -->
          <div class="qam-section compact-pad">
            <div class="qam-section-title">
              <span>TDP 功耗设定</span>
              <strong id="qamTdpReadout">${curTdp}W · ${esc(resolveTdpSceneLabel(curTdp))}</strong>
            </div>
            <div class="qam-preset-row">
              ${customPresets.slice(0, 6).map((w) => `
                <button class="pill-btn qam-pill ${curTdp === w ? "active" : ""}" data-tdp-watt="${w}" data-focusable="true">${w}W</button>
              `).join("")}
            </div>
            <div style="display:flex;align-items:center;gap:6px;">
              <button id="btnTdpDec" class="step-btn qam-step" data-focusable="true">−1W</button>
              <input id="tdpRangeInput" class="hh-range" type="range" min="8" max="120" step="1" value="${curTdp}" style="flex:1;" />
              <button id="btnTdpInc" class="step-btn qam-step" data-focusable="true">+1W</button>
            </div>
          </div>
` : ""}

          <!-- 2. Active Running Game Instant Binding -->
          ${runningNow && gamePerf ? `
            <div class="qam-section compact-pad qam-game-bind-card">
              <div style="display:flex;align-items:center;justify-content:space-between;gap:6px;margin-bottom:4px;">
                <strong style="font-size:11.5px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;">《${esc(runningNow.title)}》专属配置</strong>
                ${renderSwitch("swGamePerfEnabled", !!gamePerf.enabled)}
              </div>
              <div style="display:flex;align-items:center;justify-content:space-between;gap:5px;">
                ${powerCtl ? `
                <div class="bento-inline-stepper">
                  <button id="btnGamePerfTdpDec" class="step-btn" data-focusable="true">−</button>
                  <span>${gamePerf.tdpWatts || curTdp}W</span>
                  <button id="btnGamePerfTdpInc" class="step-btn" data-focusable="true">+</button>
                </div>
                ` : ""}
                ${renderSegmented("data-game-perf-hz", [
                  { value: "0", label: "跟随全局" },
                  { value: "60", label: "60Hz" },
                  { value: "-1", label: "动态" }
                ], String(gamePerf.refreshRateHz || 0), "compact")}
              </div>
            </div>
          ` : ""}

          <!-- 3. Refresh Rate + Brightness & Volume Sliders -->
          <div class="qam-section compact-pad">
            <div class="qam-section-title">
              <span>显示与音量</span>
              <span id="qamDispSummary" style="font-size:10.5px;color:var(--text-secondary);">${esc(formatRefreshTag(sys))}</span>
            </div>
            <div style="display:flex;flex-direction:column;gap:5px;">
              ${renderSegmented("data-refresh-hz", hzOptions, activeRefreshVal, "compact full")}
              ${renderStepSlider({ idPrefix: "bright", value: sys.brightnessPercent ?? 70, min: 5, displayText: sys.brightnessSupported ? `亮度 ${sys.brightnessPercent}%` : "外接屏", disabled: !sys.brightnessSupported, iconHtml: sunSvg })}
              ${renderStepSlider({ idPrefix: "vol", value: sys.volumePercent ?? 50, min: 0, muted: !!sys.isMuted, muteBtnId: "btnToggleMute", iconHtml: volSvg })}
            </div>
          </div>

          <!-- 4. Clean 3-Row Labeled Segmented Controls: OSD + CPU Boost + Fan -->
          <div class="qam-section compact-pad qam-modes-list">
            <div class="qam-labeled-row">
              <span class="qam-row-label">性能悬浮窗</span>
              <div class="seg-group compact">
                ${[
                  { v: 0, label: "关闭" },
                  { v: 1, label: "极简" },
                  { v: 2, label: "紧凑" },
                  { v: 3, label: "详细" },
                  { v: 4, label: "图表" }
                ].map((o) => `
                  <button class="seg-btn ${osdLevel === o.v ? "active" : ""}" data-osd-level="${o.v}" data-focusable="true">${o.label}</button>
                `).join("")}
              </div>
            </div>

            <div class="qam-labeled-row">
              <div style="display:flex;align-items:center;gap:5px;">
                <span class="qam-row-label">RTSS 锁帧</span>
                ${!rtssInstalled ? `<button class="bento-link-pill" data-rtss-install="true" data-focusable="true">安装</button>` : ""}
              </div>
              <div class="seg-group compact">
                ${[0, 40, 60, 90, 116].map((v) => `
                  <button class="seg-btn ${rtssLimit === v ? "active" : ""}" data-rtss-limit="${v}" data-focusable="true">${v === 0 ? "不限" : v}</button>
                `).join("")}
                ${(() => {
                  const isCustom = rtssLimit > 0 && ![40, 60, 90, 116].includes(rtssLimit);
                  return `<button class="seg-btn ${isCustom ? "active" : ""}" data-rtss-custom="true" data-focusable="true" title="自定义任意锁帧上限 (15-300)">${isCustom ? `${rtssLimit}✎` : "自定义"}</button>`;
                })()}
              </div>
            </div>

${powerCtl ? `
            <div class="qam-labeled-row">
              <span class="qam-row-label">CPU 睿频</span>
              ${renderSegmented("data-cpu-boost", [
                { value: "off", label: "关睿频" },
                { value: "efficient", label: "平衡" },
                { value: "aggressive", label: "满血" }
              ], boostMode, "compact")}
            </div>

            <div class="qam-labeled-row">
              <div style="display:flex;align-items:center;gap:6px;">
                <span class="qam-row-label">风扇控制</span>
                ${isBiosAutoFanMode(hw) ? `<span class="hh-card-badge">BIOS 自动温控</span>` : ""}
              </div>
              <div class="seg-group compact">
                ${[
                  { value: "auto", label: "自动静音" },
                  { value: "curve", label: "温控曲线" },
                  { value: "manual", label: "手动定速" }
                ].map((opt) => {
                  const biosAuto = isBiosAutoFanMode(hw);
                  const activeOpt = biosAuto ? opt.value === "auto" : fanMode === opt.value;
                  const softDis = biosAuto && opt.value !== "auto";
                  return `
                    <button class="seg-btn ${activeOpt ? "active" : ""} ${softDis ? "is-soft-disabled" : ""}" data-fan-mode="${opt.value}" data-focusable="true">${opt.label}</button>
                  `;
                }).join("")}
              </div>
            </div>
            ${!isBiosAutoFanMode(hw) && fanMode === "manual" ? `
              <div style="display:flex;align-items:center;gap:6px;margin-top:4px;">
                <button id="btnFanPctDec" class="step-btn qam-step" data-focusable="true">−5%</button>
                <input id="fanManualRange" class="hh-range" type="range" min="20" max="100" step="1" value="${manualFanPct}" style="flex:1;" />
                <span id="fanManualVal" style="font-size:12px;font-weight:700;min-width:34px;text-align:right;">${manualFanPct}%</span>
                <button id="btnFanPctInc" class="step-btn qam-step" data-focusable="true">+5%</button>
              </div>
            ` : ""}
` : `<div class="qam-labeled-row">${renderPowerManagedNote("qam-note")}</div>`}
          </div>

          <!-- 5. Handheld Quick Actions (Game Fridge + Task Manager + Custom Apps) -->
          <div class="qam-quick-grid-8 qam-quick-grid-9">
            <button class="toolbox-tile qam-action-tile ${frozen.length > 0 ? "active" : ""}" data-toolbox="toggle_fridge" data-focusable="true">${svgIcon("fridge")}<span>${frozen.length > 0 ? `解冻(${frozen.length})` : "游戏冰箱"}</span></button>
            <button class="toolbox-tile qam-action-tile" data-toolbox="osk" data-focusable="true">${svgIcon("osk")}<span>屏幕键盘</span></button>
            <button class="toolbox-tile qam-action-tile" data-toolbox="screenshot" data-focusable="true">${svgIcon("shot")}<span>区域截屏</span></button>
            <button id="btnToolboxMouse" class="toolbox-tile qam-action-tile ${settings.gamepadMouseModeEnabled ? "active" : ""}" data-focusable="true">${svgIcon("mouse")}<span>手柄鼠标</span></button>
            <button class="toolbox-tile qam-action-tile" data-toolbox="taskmgr" data-focusable="true">${svgIcon("taskmgr")}<span>任务管理</span></button>
            <button class="toolbox-tile qam-action-tile" data-toolbox="task_view" data-focusable="true">${svgIcon("switchwin")}<span>切换窗口</span></button>
            <button class="toolbox-tile qam-action-tile" data-toolbox="show_desktop" data-focusable="true">${svgIcon("desktop")}<span>返回桌面</span></button>
            <button id="btnToggleOfflineWifi" class="toolbox-tile qam-action-tile ${sys.wifiRadioOff ? "active" : ""}" data-focusable="true" ${sys.wifiRadioSupported === false ? "disabled" : ""}>${svgIcon("wifi")}<span>${sys.wifiRadioOff ? "开 Wi-Fi" : "关 Wi-Fi"}</span></button>
            <button id="btnKillGame" class="toolbox-tile qam-action-tile ${state.killArmed ? "armed" : ""}" data-focusable="true">${svgIcon("closegame")}<span>${state.killArmed ? "确认关闭" : "关闭游戏"}</span></button>
          </div>
          <div class="qam-custom-apps-bar">
            ${customApps.map((a) => `
              <button class="custom-app-chip" data-custom-app="${esc(a.id)}" data-focusable="true" title="${esc(a.path)}">${svgIcon("customapp")}<span>${esc(a.name)}</span></button>
            `).join("")}
            <button class="custom-app-chip is-manage" data-open-custom-apps="true" data-focusable="true">${svgIcon("customapp")}<span>${customApps.length > 0 ? "管理" : "+ 自定义程序"}</span></button>
          </div>
          ${IS_GAMEBAR ? `
            <div class="gb-console-foot">
              <button class="btn btn-sm" data-lossless-probe="true" data-focusable="true">上报 Lossless 探针</button>
              <button class="btn btn-sm" data-gb-console="true" data-focusable="true">打开桌面主控台窗口</button>
            </div>
          ` : ""}
        </div>
      `;
    }

    if (state.qamTab === "osd") {
      const level = settings.overlayLevel ?? 0;
      const pos = settings.overlayPosition || "top-center";
      const opacity = settings.overlayOpacity ?? 0.86;
      const osdRenderer = settings.overlayRenderer || "native";
      const rtssInstalled = !!sys.rtssInstalled;
      const rtssRunning = !!sys.rtssRunning;
      const manualFanPct = settings.manualFanPercent || 55;
      const fanMode = normalizeFanModeUi(settings.fanMode);
      return `
        <div class="qam-body">
          <div class="qam-section">
            <div class="qam-section-title"><span>实时硬件数据</span></div>
            <div class="qam-kpi-grid">
              <div class="qam-kpi-card">
                <span class="pf-label">当前帧率</span>
                <strong id="qamKpiFps" class="accent-blue">${sys.currentFps > 0 ? `${sys.currentFps} FPS` : "-- FPS"}</strong>
              </div>
              <div class="qam-kpi-card">
                <span class="pf-label">APU 功耗</span>
                <strong id="qamKpiApu">${sys.apuPowerWatts != null ? `${sys.apuPowerWatts.toFixed(1)} W` : "-- W"}</strong>
              </div>
              <div class="qam-kpi-card">
                <span class="pf-label">${esc(getShortGpuName())} 频率</span>
                <strong id="qamKpiGpu">${sys.gpuUsagePercent || 0}% · ${sys.gfxClockMhz || 0}M</strong>
              </div>
              <div class="qam-kpi-card">
                <span class="pf-label">核心温度</span>
                <strong id="qamKpiTemp">C ${sys.cpuTempC || "--"}° / G ${sys.gpuTempC || "--"}°</strong>
              </div>
              <div class="qam-kpi-card">
                <span class="pf-label">显存占用</span>
                <strong id="qamKpiVram">${vramUsedGb}/${vramTotalGb}G (+${sharedGb}G)</strong>
              </div>
              <div class="qam-kpi-card">
                <span class="pf-label">内存 · 风扇</span>
                <strong id="qamKpiMem">${sys.usedRamGb || "--"}G · ${hw.fanRpm || 0}RPM</strong>
              </div>
            </div>
          </div>

          ${isPowerControlEnabled() ? `
          <div class="qam-section">
            <div class="qam-section-title"><span>CPU 睿频与定速风扇</span></div>
            <div style="display:flex;flex-direction:column;gap:7px;">
              ${renderSegmented("data-cpu-boost", [
                { value: "off", label: "关闭睿频" },
                { value: "efficient", label: "智能平衡" },
                { value: "aggressive", label: "积极满血" }
              ], sys.cpuBoostMode || "off", "compact full")}
              ${fanMode === "manual" ? `
                <div style="display:flex;align-items:center;gap:6px;">
                  <button id="btnFanPctDec" class="step-btn qam-step" data-focusable="true">−5%</button>
                  <input id="fanManualRange" class="hh-range" type="range" min="20" max="100" step="1" value="${manualFanPct}" style="flex:1;" />
                  <span id="fanManualVal" style="font-size:12px;font-weight:700;min-width:34px;text-align:right;">${manualFanPct}%</span>
                  <button id="btnFanPctInc" class="step-btn qam-step" data-focusable="true">+5%</button>
                </div>
              ` : ""}
            </div>
          </div>
          ` : ""}

          <div class="qam-section">
            <div class="qam-section-title"><span>60s 功耗与负载曲线</span></div>
            <div id="qamOsdSparkline" style="margin-bottom:6px;">
              ${buildSvgChart(sys.apuWattsHistory || [], sys.gpuUsageHistory || [], 85, 100, "#2dd4bf", "#38bdf8", "APU W", "GPU %")}
            </div>
            <div id="qamOsdSparkline2">
              ${buildSvgChart(sys.cpuUsageHistory || [], sys.tempHistory || [], 100, 100, "#a78bfa", "#fbbf24", "CPU %", "Temp °C")}
            </div>
          </div>

          <div class="qam-section">
            <div class="qam-section-title">
              <span>悬浮窗显示与样式</span>
              <span style="font-size:10.5px;color:${rtssRunning ? "var(--accent-green,#4ade80)" : "var(--text-muted)"};">${rtssRunning ? "RTSS 已就绪" : (rtssInstalled ? "RTSS 未启动" : "未装 RTSS")}</span>
            </div>
            <div style="display:flex;flex-direction:column;gap:6px;">
              ${renderSegmented("data-osd-renderer", [
                { value: "native", label: "原生窗" },
                { value: "auto_rtss", label: "智能回退" },
                { value: "rtss", label: "RTSS穿透" }
              ], osdRenderer, "compact full")}
              ${!rtssRunning && osdRenderer !== "native" ? `
                <button id="btnEnsureRtss" class="btn btn-sm btn-primary" style="width:100%;" data-focusable="true">${rtssInstalled ? "立即启动本机 RTSS" : "一键安装并启动 RTSS"}</button>
              ` : ""}
              ${renderSegmented("data-osd-pos", [
                { value: "top-left", label: "左上" },
                { value: "top-center", label: "顶中" },
                { value: "top-right", label: "右上" }
              ], pos, "compact full")}
              ${renderSegmented("data-osd-opacity", [
                { value: "0.55", label: "55%" },
                { value: "0.75", label: "75%" },
                { value: "0.88", label: "88%" },
                { value: "1", label: "100%" }
              ], String(opacity >= 0.95 ? 1 : opacity >= 0.82 ? 0.88 : opacity >= 0.65 ? 0.75 : 0.55), "compact full")}
            </div>
          </div>
        </div>
      `;
    }

    if (state.qamTab === "plugins") {
      return renderQamPluginsView();
    }

    if (state.qamTab === "controls") {
      ensureGpdControllerLoaded();
      const gpd = snap.gpdController || {};
      const draft = state.gpdDraft;
      const interceptOsk = settings.interceptPhysicalOskButton !== false;
      const physicalMenuQam = settings.interceptPhysicalMenuButton !== false;
      const dirtyGpd = hasPendingGpdChanges(gpd, draft);
      const curTheme = normalizeUiTheme(settings.uiTheme);
      const curLayout = settings.uiLayout === "cockpit" ? "cockpit" : "bento";
      const displayModel = getDisplayModel();
      const hasGpdBackKeys = supportsGpdBackKeysUi(gpd);

      return `
        <div class="qam-body">
          ${hasGpdBackKeys ? `
          <div class="qam-section">
            <div class="qam-section-title">
              <span>手柄背键 (L4 / R4)</span>
              <span class="hh-card-badge ${gpd.connected ? "live" : ""}">${gpd.connected ? `FW X${gpd.firmwareX || "?"}${gpd.firmwareK ? ` / K${gpd.firmwareK}` : ""}` : "未检测手柄"}</span>
            </div>
            <div class="backkey-slot-list compact" style="margin-bottom:8px;">
              <button id="btnPickL4" class="backkey-slot-row btn-like" data-focusable="true">
                <strong>L4 左背键</strong>
                <span id="l4SlotBadge" class="pill-badge">${esc(resolveBackSlotLabel(draft.l4Key, draft.l4Combo))} ▸</span>
              </button>
              <button id="btnPickR4" class="backkey-slot-row btn-like" data-focusable="true">
                <strong>R4 右背键</strong>
                <span id="r4SlotBadge" class="pill-badge">${esc(resolveBackSlotLabel(draft.r4Key, draft.r4Combo))} ▸</span>
              </button>
            </div>
            <div style="display:flex;gap:6px;">
              <button id="btnSaveGpd" class="btn btn-sm btn-primary" style="flex:1;" data-focusable="true" ${!gpd.connected || state.gpdSaving ? "disabled" : ""}>${state.gpdSaving ? "写入中..." : (dirtyGpd ? "应用修改到手柄" : "应用到手柄")}</button>
              <button id="btnResetGpdFactory" class="btn btn-sm" data-focusable="true" ${!gpd.connected || state.gpdSaving ? "disabled" : ""} title="清空 L4/R4 恢复原厂">恢复原厂</button>
            </div>
          </div>
          ` : `
          <div class="qam-compat-pill">
            <span class="qam-compat-model">${esc(displayModel)}</span>
            <span class="hh-card-badge">通用兼容模式</span>
          </div>
          `}

          <div class="qam-section">
            <div class="qam-section-title">
              <span>常用快捷开关</span>
            </div>
            ${(() => {
              const gyro = getGyroSettings();
              const gStatus = snap.gyroStatus || {};
              const gLive = state.gyroLive || {};
              const mouseOn = gyro.mouseEnabled;
              const dsuOn = gyro.dsuEnabled;
              const sensorBadge = formatGyroSensorBadge(gStatus);
              const qamDsuPort = gLive.dsuPort || gStatus.dsuPort || gyro.dsuPort || 26760;
              const qamDsuListen = !!(gLive.dsuListening ?? gStatus.dsuListening);
              const qamDsuClients = gLive.dsuClientCount ?? gStatus.dsuClientCount ?? 0;
              const f17Slot = detectBackButtonF17Slot(gpd, draft);
              const qamTriggerLabel = formatGyroTriggerLabel(gyro.activation);
              const qamBehaviorLabel = formatGyroBehaviorLabel(gyro.triggerBehavior, true);
              const qamPresets = [
                { value: "lt", label: "LT" },
                { value: "rt", label: "RT" },
                { value: "lb", label: "LB" },
                { value: "rb", label: "RB" },
                f17Slot ? { value: "vk:0x80", label: "F17" } : { value: "always", label: "常开" }
              ];
              return `
                <div class="qam-gyro-block">
                  <div class="cw-row qam-compact-row">
                    <span class="cw-row-title">体感模拟鼠标</span>
                    ${renderSwitch("swQamGyroMouse", mouseOn)}
                  </div>
                  ${mouseOn ? `
                    <div class="qam-gyro-expand">
                      <div class="qam-gyro-slider-row">
                        <span class="qam-gyro-label">灵敏度</span>
                        <input id="gyroSensRange" class="hh-range gyro-range" type="range" min="0.2" max="3.5" step="0.05" value="${gyro.sensitivityX.toFixed(2)}" style="--pct:${(((gyro.sensitivityX - 0.2) / 3.3) * 100).toFixed(1)}%;flex:1;" aria-label="陀螺仪灵敏度" />
                        <strong id="gyroSensVal" class="qam-gyro-val">${gyro.sensitivityX.toFixed(2)}×</strong>
                      </div>
                      <div class="qam-gyro-trigger-meta">
                        <span class="qam-gyro-label">触发：<strong style="color:var(--text-primary);">${esc(qamTriggerLabel)}</strong></span>
                        <div style="display:flex;align-items:center;gap:4px;">
                          <button id="btnQamCycleGyroBehavior" class="pill-btn small" data-focusable="true" title="点击切换按住/暂停/单按">${esc(qamBehaviorLabel)}</button>
                          <button id="btnRecordGyroTrigger" class="pill-btn small ${state.gyroRecordingTrigger ? "active" : ""}" data-focusable="true">${state.gyroRecordingTrigger ? "请按键..." : "录制"}</button>
                        </div>
                      </div>
                      ${renderSegmented("data-gyro-act", qamPresets, gyro.activation, "compact full")}
                      <div class="qam-gyro-foot">
                        <span class="hh-card-badge ${sensorBadge.live ? "live" : ""}">${esc(sensorBadge.text)}</span>
                        <button id="btnGyroCalibrate" class="btn btn-sm" data-focusable="true" ${!gStatus.sensorAvailable || state.gyroCalibrating ? "disabled" : ""}>${state.gyroCalibrating ? "校准中..." : "平放校准"}</button>
                      </div>
                    </div>
                  ` : ""}

                  <div class="cw-row qam-compact-row">
                    <span class="cw-row-title">模拟器 DSU 服务</span>
                    ${renderSwitch("swQamGyroDsu", dsuOn)}
                  </div>
                  ${dsuOn ? `
                    <div class="qam-gyro-dsu-box">
                      <div class="qam-gyro-dsu-line">
                        <span class="gyro-dsu-dot ${qamDsuListen ? "live" : ""}"></span>
                        <span id="gyroDsuLineText">UDP 127.0.0.1:${qamDsuPort} · ${qamDsuListen ? "已监听" : "待命"} · ${qamDsuClients} 客户端</span>
                      </div>
                      ${!mouseOn ? `
                        <button id="btnGyroCalibrate" class="btn btn-sm" data-focusable="true" ${!gStatus.sensorAvailable || state.gyroCalibrating ? "disabled" : ""}>${state.gyroCalibrating ? "校准中..." : "校准"}</button>
                      ` : ""}
                    </div>
                  ` : ""}
                </div>
              `;
            })()}
            <div class="cw-row qam-compact-row">
              <span class="cw-row-title">切换鼠标键呼出侧栏</span>
              ${renderSwitch("swInterceptMenuBtn", physicalMenuQam)}
            </div>
            ${(() => {
              const qamButtons = settings.qamGamepadCombo?.buttons || [];
              return `
              <div class="cw-row qam-compact-row gb-qam-combo-row">
                <div class="gb-qam-combo-head">
                  <span class="cw-row-title">快捷侧栏（手柄组合键触发）</span>
                  <button class="btn btn-sm" data-open-qam-sidebar="true" data-focusable="true">立即呼出</button>
                </div>
                <div class="gb-qam-combo-bar">
                  <div class="gb-qam-combo-keys">${renderKeycaps(qamButtons)}</div>
                  <div class="gb-qam-combo-btns">
                    <button id="btnRecordQamCombo" class="btn btn-sm ${state.recordingTarget === "qam" ? "btn-primary" : ""}" data-focusable="true">${state.recordingTarget === "qam" ? "请按键..." : "录制组合键"}</button>
                    <button id="btnClearQamCombo" class="btn btn-sm" data-focusable="true" ${qamButtons.length === 0 ? "disabled" : ""}>清除</button>
                  </div>
                </div>
              </div>`;
            })()}
            <div class="cw-row qam-compact-row">
              <span class="cw-row-title">机身键盘键呼出屏幕键盘</span>
              ${renderSwitch("swInterceptOsk", interceptOsk)}
            </div>
            ${renderPowerControlSwitchRow(true)}
            ${isPowerControlEnabled() ? `
            <div class="cw-row qam-compact-row">
              <span class="cw-row-title">插拔电自动切功耗 (${settings.batteryTdpWatts || 25}W / ${settings.acTdpWatts || 55}W)</span>
              ${renderSwitch("swPowerLinkage", !!settings.powerLinkageEnabled)}
            </div>` : ""}
            ${!snap.isElevated ? `
            <div class="cw-row qam-compact-row">
              <span class="cw-row-title">管理员权限运行</span>
              <button id="btnRelaunchAdmin" class="btn btn-sm btn-primary" data-focusable="true">以管理员重启</button>
            </div>` : ""}
          </div>

          <div class="qam-section">
            <div class="qam-section-title"><span>布局风格与深浅配色</span></div>
            <div style="display:grid;grid-template-columns:1fr 1fr;gap:6px;margin-bottom:6px;">
              ${UI_LAYOUTS.map((l) => `
                <button class="pill-btn qam-pill ${curLayout === l.id ? "active" : ""}" data-ui-layout="${l.id}" data-focusable="true">${esc(l.label)}</button>
              `).join("")}
            </div>
            <div style="display:grid;grid-template-columns:1fr 1fr;gap:6px;margin-bottom:6px;">
              ${UI_THEMES.map((t) => `
                <button class="skin-swatch-btn ${curTheme === t.id ? "active" : ""}" data-ui-theme="${t.id}" data-focusable="true">
                  <span class="skin-dot ${t.id}"></span>
                  <span>${esc(t.label)}</span>
                </button>
              `).join("")}
            </div>
            <div class="qam-lang-row" style="display:grid;grid-template-columns:1fr 1fr;gap:6px;margin-bottom:8px;">
              <button class="pill-btn qam-pill ${(window.HD_I18N ? window.HD_I18N.getLang() : "zh-CN") === "zh-CN" ? "active" : ""}" data-ui-lang="zh-CN" data-no-i18n="true" data-focusable="true">简体中文</button>
              <button class="pill-btn qam-pill ${(window.HD_I18N ? window.HD_I18N.getLang() : "zh-CN") === "en-US" ? "active" : ""}" data-ui-lang="en-US" data-no-i18n="true" data-focusable="true">English</button>
            </div>
            <button id="btnQamToConsoleControls" class="btn btn-sm" style="width:100%;" data-focusable="true">打开主控台完整设置 ▸</button>
          </div>
        </div>
      `;
    }

    // QAM Tab 2: Unified Game Profile + OptiScaler Tuning <-> Game Picker Drill-Down
    if (state.qamOptiSubView === "games") {
      return `
        <div class="qam-body">
          <div class="qam-game-picker-view">
            <div class="qam-picker-head">
              <button id="btnQamBackToTune" class="btn btn-sm" data-focusable="true">‹ 返回调优</button>
              <strong style="font-size:12.5px;">选择目标 (${games.length})</strong>
              <button id="btnQamRescan" class="btn btn-sm" data-focusable="true">扫描</button>
            </div>
            <div class="qam-game-list">
              ${games.length === 0 ? `
                <div style="padding:18px;text-align:center;color:var(--text-secondary);font-size:12px;">
                  暂无游戏，请点击右上角「扫描」或在主控台添加本地 EXE。
                </div>
              ` : games.map((g) => {
                const isSel = active && active.id === g.id;
                const gInj = g.injection;
                const gSub = gInj?.isInjected
                  ? `已注入 · ${formatConfigSummary(gInj.appliedConfig || DEFAULT_CONFIG, true)}`
                  : `${g.platform} · ${g.engine} · 原生未注入`;
                return `
                  <button class="qam-game-row ${isSel ? "active" : ""}" data-select-game="${esc(g.id)}" data-focusable="true">
                    <div class="qam-game-row-top">
                      <span class="qam-game-row-title">${esc(g.title)}</span>
                      <div style="display:flex;gap:4px;flex-shrink:0;">
                        ${g.isCurrentlyRunning ? `<span class="hh-card-badge live">运行中</span>` : ""}
                        <span class="hh-card-badge ${gInj?.isInjected ? "live" : "warn"}">${gInj?.isInjected ? "已注入" : "未注入"}</span>
                      </div>
                    </div>
                    <span class="qam-game-row-sub">${esc(gSub)}</span>
                  </button>
                `;
              }).join("")}
            </div>
          </div>
        </div>
      `;
    }

    const inj = active?.injection;
    const cfg = state.config;
    const xeFgMult = Math.min(4, Math.max(2, Number(cfg.xeFgMultiplier) || 2));
    const xeFgDmfg = !!cfg.xeFgDynamicMfg;
    const xeFgDmfgTarget = (Number(cfg.xeFgDynamicTargetFps) || 0) >= 10 ? Number(cfg.xeFgDynamicTargetFps) : 0;
    const canLiveToggleFg = !!inj?.isInjected && ((inj.appliedConfig?.fgType || cfg.fgType) !== "nofg");
    const statusText = inj?.isInjected
      ? `已注入 · ${formatConfigSummary(inj.appliedConfig || cfg, true)}`
      : "当前目标原生未注入";

    return `
      <div class="qam-body">
        <div id="qamStatusBanner" class="qam-target-card ${inj?.isInjected ? "injected" : "uninjected"}">
          <div style="display:flex;align-items:center;justify-content:space-between;gap:6px;">
            <strong class="strong-title" style="font-size:13.5px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;">${esc(active?.title || "未选择游戏")}</strong>
            <span class="hh-card-badge ${inj?.isInjected ? "live" : "warn"}">${inj?.isInjected ? "已注入" : "原生未注入"}</span>
          </div>
          <span style="font-size:11px;color:var(--text-secondary);">${esc(statusText)}</span>
          <div style="display:flex;gap:6px;margin-top:4px;">
            ${isPowerControlEnabled() ? `<button class="pill-btn small" data-quick-game-scene="vn" data-focusable="true">10W 省电</button>
            <button class="pill-btn small" data-quick-game-scene="act" data-focusable="true">25W 动作</button>` : ""}
            <button id="btnQamOpenGamePicker" class="btn btn-sm" style="flex:1;justify-content:space-between;" data-focusable="true">
              <span>切换 (${games.length})</span>
              <span>▸</span>
            </button>
          </div>
        </div>

        ${renderMissingComponentsCard(cfg, true)}

        ${IS_GAMEBAR ? renderGbOptiGroups(cfg) : `
        <div class="qam-section">
          <div class="qam-section-title"><span>超分与插帧参数</span></div>
          <div style="display:flex;flex-direction:column;gap:7px;">
            ${renderSegmented("data-sr-mode", [
              { value: "native", label: "关闭" },
              { value: "fsr4_int8", label: "FSR4" },
              { value: "fsr4_int8_lite", label: "4 Lite" },
              { value: "xess", label: "XeSS" },
              { value: "fsr31", label: "FSR3" }
            ], cfg.srMode, "compact")}
            ${renderSegmented("data-fg-type", [
              { value: "xefg", label: "XeFG" },
              { value: "optifg", label: "OptiFG" },
              { value: "nofg", label: "关闭插帧" }
            ], cfg.fgType, "compact")}
            ${cfg.fgType === "xefg" ? `
              <div class="qam-xefg-mfg-row">
                ${renderSegmented("data-xefg-mult", [
                  { value: "2", label: "2X" },
                  { value: "3", label: "3X" },
                  { value: "4", label: "4X" }
                ], String(xeFgMult), "compact")}
                <button id="swXeFgDmfg" class="pill-btn small qam-dmfg-btn ${xeFgDmfg ? "active" : ""}" role="switch" aria-checked="${xeFgDmfg}" data-focusable="true">DMFG ${xeFgDmfg ? "开" : "关"}</button>
              </div>
              ${xeFgDmfg ? renderSegmented("data-xefg-dmfg-fps", [
                { value: "0", label: "DMFG 自动" },
                { value: "60", label: "60" },
                { value: "90", label: "90" },
                { value: "120", label: "120" }
              ], String(xeFgDmfgTarget), "compact") : ""}
            ` : ""}
            ${renderSegmented("data-fps-limit", [
              { value: "0", label: "不限帧" },
              { value: "60", label: "60帧" },
              { value: "90", label: "90帧" },
              { value: "116", label: "116" }
            ], String(cfg.framerateLimit || 0), "compact")}
            ${renderSegmented("data-vsync-mode", [
              { value: "on", label: "防撕裂" },
              { value: "auto", label: "跟随" },
              { value: "off", label: "关VSync" }
            ], cfg.vsyncMode || "on", "compact")}
          </div>
        </div>
        `}

        <div style="display:flex;flex-direction:column;gap:7px;">
          ${IS_GAMEBAR ? `<div class="gb-opti-summary ${gbNothingToInject(cfg) ? "is-empty" : ""}" id="gbOptiSummary">${esc(gbInjectSummary(cfg))}</div>` : ""}
          <button id="btnInject" class="btn btn-primary" data-focusable="true" ${!active || state.busy || (IS_GAMEBAR && gbNothingToInject(cfg)) ? "disabled" : ""}>
            ${svgIcon("bolt")}
            <span>${inj?.isInjected ? "应用参数并重新注入" : "一键注入推荐配置"}</span>
          </button>
          ${canLiveToggleFg ? `
            <div class="qam-live-fg-row ${active?.isCurrentlyRunning ? "has-restart" : ""}">
              <button id="btnToggleLiveFg" class="btn btn-sm xefg-live-fg-btn" data-focusable="true">${svgIcon("bolt")}<span>实时开关 FG (免菜单)</span></button>
              ${active?.isCurrentlyRunning ? `<button id="btnInjectRestart" class="btn btn-sm" data-focusable="true" ${state.busy ? "disabled" : ""}>应用并重开</button>` : ""}
            </div>
            <div class="xefg-mfg-note">开关 FG 游戏内即时生效；改固定倍率需重开，开 DMFG 自动实时变倍</div>
          ` : ""}
          <div style="display:grid;grid-template-columns:1fr 1fr 1fr;gap:6px;">
            <button id="btnLaunchGame" class="btn btn-sm" data-focusable="true" ${!active ? "disabled" : ""}>启动</button>
            <button id="btnSendInsert" class="btn btn-sm" data-focusable="true">游戏内菜单</button>
            <button id="btnRestore" class="btn btn-sm btn-danger-soft" data-focusable="true" ${!inj?.isInjected || state.busy ? "disabled" : ""}>还原原版</button>
          </div>
        </div>
      </div>
    `;
  }

  function renderFooterLegend() {
    const legend = document.getElementById("gamepadLegend");
    if (!legend) return;

    if (IS_GAMEBAR) {
      const sys = state.snapshot?.systemControl || {};
      const apu = sys.apuPowerWatts != null ? `${sys.apuPowerWatts.toFixed(1)}W` : "--W";
      const temp = sys.cpuTempC ? `${sys.cpuTempC}°C` : "--°C";
      if (state.qamTab === "screens") {
        legend.innerHTML = `
        <div class="legend-group">
          <span class="legend-item"><span class="gp-btn-glyph a">A</span>${msState().sheet ? "确认" : "分配"}</span>
          <span class="legend-item"><span class="gp-btn-glyph x">X</span>定位</span>
          <span class="legend-item"><span class="gp-btn-glyph y">Y</span>刷新</span>
          <span class="legend-item"><span class="gp-btn-glyph b">B</span>${msState().sheet ? "关闭" : "返回"}</span>
        </div>`;
        return;
      }
      legend.innerHTML = state.qamTab === "home" ? "" : `
        <div class="legend-group"><span id="gbLegendStat">APU ${apu} · ${temp}</span></div>
        <div class="legend-group">
          <span class="legend-item"><span class="gp-btn-glyph a">A</span>进入</span>
          <span class="legend-item"><span class="gp-btn-glyph b">B</span>返回</span>
          <span class="legend-item"><span class="keycap-pill">LB/RB</span>切换</span>
        </div>
      `;
      return;
    }

    if (IS_QAM) {
      const inGamePicker = state.qamTab === "opti" && state.qamOptiSubView === "games";
      const showXInject = state.qamTab === "opti" && !inGamePicker;
      legend.innerHTML = `
        <div class="legend-group" style="gap:10px;">
          <span class="legend-item"><span class="gp-btn-glyph a">A</span>${inGamePicker ? "选定" : "确认"}</span>
          <span class="legend-item"><span class="gp-btn-glyph b">B</span><span ${inGamePicker ? "" : `data-i18n-en="Close"`}>${inGamePicker ? "返回" : "关闭"}</span></span>
          ${showXInject ? `<span class="legend-item"><span class="gp-btn-glyph x">X</span>注入</span>` : ""}
        </div>
        <div class="legend-group" style="gap:8px;">
          <button id="btnQamShowConsole" class="btn btn-sm" style="padding:3px 8px;font-size:10.5px;">[START] 控制台</button>
          <button id="btnQamClose" class="win-btn" style="width:24px;height:24px;" aria-label="关闭侧栏">
            <svg viewBox="0 0 16 16" width="12" height="12" fill="none" stroke="currentColor" stroke-width="1.8"><line x1="4" y1="4" x2="12" y2="12"></line><line x1="12" y1="4" x2="4" y2="12"></line></svg>
          </button>
        </div>
      `;
      return;
    }

    const runningNow = getRunningGame();
    const inspectTarget = state.tab === "opti" ? getActiveGame() : runningNow;
    const settings = state.snapshot?.settings || {};
    const inOptiTune = state.tab === "opti" && state.optiSubTab === "tune";
    legend.innerHTML = `
      <div class="legend-group">
        <span class="legend-item"><span class="gp-btn-glyph a">A</span>确认 / 选择</span>
        <span class="legend-item"><span class="gp-btn-glyph b">B</span>返回 / 折叠</span>
        ${inOptiTune ? `<span class="legend-item"><span class="gp-btn-glyph x">X</span>一键注入</span>` : ""}
        <span class="legend-item"><span class="gp-btn-glyph y">Y</span>游戏内菜单</span>
        <span class="legend-item"><span class="keycap-pill" style="height:18px;font-size:10px;">LB/RB</span>切换分页</span>
      </div>
      <div class="legend-group" style="color:var(--text-muted);font-size:11px;">
        ${isPowerControlEnabled() ? `<span>TDP 设定: ${settings.currentTdpWatts || 45}W · 风扇: ${esc(formatFanModeLabel(settings.fanMode))}</span>` : ""}
        <span>${inspectTarget ? (runningNow ? `正在运行: ${esc(runningNow.title)}` : `超分目标: ${esc(inspectTarget.title)}`) : "状态: 桌面待命"}</span>
      </div>
    `;
  }

  function getScrollRouteKey() {
    return IS_QAM
      ? `qam:${state.qamTab}:${state.qamOptiSubView}`
      : `con:${state.tab}:${state.tab === "controls" ? state.settingsSubTab : state.optiSubTab}`;
  }

  // ---------------- Main Render & Event Wiring ----------------
  function render() {
    const active = getActiveGame();
    syncAmbientBackdrop(active);

    const rail = document.getElementById("qamRail");
    if (rail) {
      rail.classList.toggle("hidden", !IS_QAM || IS_GAMEBAR);
      rail.querySelectorAll(".qam-rail-btn").forEach((btn) => {
        btn.classList.toggle("active", btn.dataset.qamTab === state.qamTab);
      });
    }

    if (!IS_QAM) {
      document.querySelectorAll(".tab-btn").forEach((btn) => {
        btn.classList.toggle("active", btn.dataset.nav === state.tab);
      });
      const pluginCountEl = document.getElementById("topPluginCount");
      if (pluginCountEl) {
        const enabledCount = (state.snapshot?.plugins || []).filter((p) => p.enabled && p.isValid).length;
        pluginCountEl.textContent = String(enabledCount);
        pluginCountEl.classList.toggle("hidden", enabledCount === 0);
      }
      syncTopAppVersionChip();
    }

    const mainView = document.getElementById("mainView");
    const routeKey = getScrollRouteKey();
    const sameRoute = state.lastScrollRouteKey === routeKey;
    const ms = IS_GAMEBAR && state.qamTab === "screens" ? msState() : null;
    const inSameSheet = ms && state.renderedMsSheet === ms.sheet;
    const keepMsFocus = ms && (ms.restoreFocus !== undefined || (sameRoute && inSameSheet));
    const msKey = keepMsFocus ? ms.restoreFocus ?? msFocusKey(document.querySelector(".gp-focused")) : "";
    if (ms) {
      state.renderedMsSheet = ms.sheet;
      delete ms.restoreFocus;
    }

    if (mainView && sameRoute && mainView.children.length > 0) {
      state.scrollPositions[routeKey] = {
        mainView: mainView.scrollTop,
        pageScroll: mainView.querySelector(".page-scroll")?.scrollTop || 0,
        settingsPane: mainView.querySelector(".settings-pane-scroll")?.scrollTop || 0,
        settingsNav: mainView.querySelector(".settings-nav")?.scrollTop || 0,
        tuneLeft: mainView.querySelector(".tune-left")?.scrollTop || 0,
        tuneRight: mainView.querySelector(".tune-right")?.scrollTop || 0,
        posterGrid: mainView.querySelector(".poster-grid")?.scrollTop || 0,
        qamBody: mainView.querySelector(".qam-body")?.scrollTop || 0,
        qamList: mainView.querySelector(".qam-game-list")?.scrollTop || 0
      };
    }

    if (mainView) {
      // Preserve live mounted plugin <iframe> across background stateChanged telemetry ticks!
      // Otherwise rebuilding innerHTML every 1-2s destroys <input type="color">, <select> popups, and form focus.
      const isViewingPlugin =
        !!state.activePluginId &&
        ((IS_QAM && state.qamTab === "plugins") || (!IS_QAM && state.tab === "plugins"));
      const existingFrame = isViewingPlugin ? document.getElementById("activePluginFrame") : null;
      const activePluginStillValid = isViewingPlugin
        ? (state.snapshot?.plugins || []).some((p) =>
            p.id === state.activePluginId && p.enabled && p.isValid && !p.revokedByStore &&
            (!IS_QAM || (p.mount || []).includes("qam")))
        : false;
      const keepMountedPluginFrame =
        !!existingFrame &&
        activePluginStillValid &&
        existingFrame.dataset.pluginId === state.activePluginId &&
        existingFrame.dataset.reloadNonce === String(state.pluginReloadNonce);

      if (keepMountedPluginFrame) {
        pushThemeToActivePluginFrame();
        renderFooterLegend();
        return;
      }

      if (IS_QAM) {
        mainView.innerHTML = renderQamView();
      } else if (state.tab === "handheld") {
        mainView.innerHTML = renderHandheldView();
      } else if (state.tab === "monitor") {
        mainView.innerHTML = renderMonitorView();
      } else if (state.tab === "controls") {
        mainView.innerHTML = renderControlsView();
      } else if (state.tab === "plugins") {
        mainView.innerHTML = renderPluginsConsoleView();
      } else {
        mainView.innerHTML = renderOptiContainerView();
      }

      const saved = sameRoute ? state.scrollPositions[routeKey] : null;
      if (saved) {
        mainView.scrollTop = saved.mainView;
        const ps = mainView.querySelector(".page-scroll");
        if (ps) ps.scrollTop = saved.pageScroll;
        const sp = mainView.querySelector(".settings-pane-scroll");
        if (sp) sp.scrollTop = saved.settingsPane || 0;
        const sn = mainView.querySelector(".settings-nav");
        if (sn) sn.scrollTop = saved.settingsNav || 0;
        const tl = mainView.querySelector(".tune-left");
        if (tl) tl.scrollTop = saved.tuneLeft || 0;
        const tr = mainView.querySelector(".tune-right");
        if (tr) tr.scrollTop = saved.tuneRight || 0;
        const pg = mainView.querySelector(".poster-grid");
        if (pg) pg.scrollTop = saved.posterGrid || 0;
        const qb = mainView.querySelector(".qam-body");
        if (qb) qb.scrollTop = saved.qamBody;
        const ql = mainView.querySelector(".qam-game-list");
        if (ql) ql.scrollTop = saved.qamList;
      } else {
        mainView.scrollTop = 0;
      }
      state.lastScrollRouteKey = routeKey;
    }

    renderFooterLegend();
    if (mainView) localizeSubtree(mainView);
    localizeSubtree(document.getElementById("gamepadLegend"));
    window.HD_I18N?.localizeChrome();
    bindViewEvents();
    if (IS_GAMEBAR) bindGamebarEvents();
    bindPluginViewEvents();
    if (keepMsFocus) msRestoreFocus(msKey, !!ms.sheet);
    const qamLearnHost = state.recordingTarget === "qam" && state.learningQamKey && document.getElementById("btnLearnQamKey");
    if (state.recordingId && !qamLearnHost && !document.getElementById(comboRecordButton(state.recordingTarget))) cancelComboRecord();
    syncGyroLivePolling();
    applySpatialFocus(false);
  }

  // ---------------- Decky-Style Community Plugin Center & Sandbox Host ----------------

  const PLUGIN_PERM_META = {
    "games:read": { label: "读取游戏库", tier: "t1", desc: "读取已扫描游戏列表、安装路径、运行状态及反作弊标识（只读）。" },
    "telemetry:read": { label: "读取硬件遥测", tier: "t1", desc: "读取实时 FPS、功耗、温度、显存、风扇转速与电量（只读）。" },
    "events:game": { label: "订阅游戏启停事件", tier: "t1", desc: "接收游戏启动与退出通知，用于计时、备忘联动等。" },
    "storage": { label: "插件私有存储", tier: "t1", desc: "读写本插件隔离的数据文件，无法访问其他插件或系统设置。" },
    "shell:openFolder": { label: "打开插件数据目录", tier: "t1", desc: "在系统资源管理器中打开本插件专属数据文件夹。" },
    "shell:openUrl": { label: "打开安全外部链接", tier: "t1", desc: "在系统默认浏览器中打开安全的 https:// 网页（如攻略或项目主页）。" },
    "ui:theme": { label: "自定义界面皮肤", tier: "t1", desc: "安全覆写白名单 CSS 主题变量，停用或卸载自动恢复原样。" },
    "backend": { label: "独立后端进程", tier: "t2", desc: "运行隔离的本地子进程（随主程序退出销毁），具备本地脚本/程序执行能力。" },
    "input:sendKey": { label: "向游戏发送功能键", tier: "t3", desc: "向前台游戏发送白名单功能键（Insert / Home / End / F1–F12）。" }
  };

  const PLUGIN_CATEGORY_TABS = [
    { id: "all", label: "全部" },
    { id: "theme", label: "🎨 主题皮肤" },
    { id: "utility", label: "🧰 实用工具" },
    { id: "monitor", label: "📊 监控诊断" },
    { id: "developer", label: "🛠 开发模板" }
  ];

  function renderPluginTrustBadge(obj) {
    const perms = Array.isArray(obj?.permissions) ? obj.permissions : [];
    const hasBackend = !!obj?.hasBackend || perms.includes("backend");
    const hasInput = perms.includes("input:sendKey");
    const badges = [];
    if (obj?.revokedByStore || obj?.isRevoked) {
      badges.push(`<span class="plugin-trust-pill is-revoked">⚠ 已安全熔断下架</span>`);
    } else if (hasBackend) {
      badges.push(`<span class="plugin-trust-pill is-backend" title="包含独立本地子进程，请确认来源开源可信">含本地后端</span>`);
    } else if (hasInput) {
      badges.push(`<span class="plugin-trust-pill is-backend" title="申请了向游戏发送功能键权限">含输入控制</span>`);
    } else {
      badges.push(`<span class="plugin-trust-pill is-sandbox" title="纯前端运行在受限 iframe 沙箱，无法读写硬盘或执行系统命令">纯前端沙箱</span>`);
    }
    if (obj?.sourceCommit && obj?.isOfficialSource) {
      badges.push(`<span class="plugin-trust-pill is-verified" title="开源 Commit: ${esc(obj.sourceCommit)}">✓ 源码编译</span>`);
    }
    return badges.join("");
  }

  function collectPluginThemePayload() {
    const cs = getComputedStyle(document.body);
    const pick = (name, fallback) => (cs.getPropertyValue(name) || "").trim() || fallback;
    const theme = normalizeUiTheme(document.body.dataset.theme || "aurora");
    const isLight = isLightTheme(theme);
    const isGlass = isGlassTheme(theme);
    return {
      __halodeckPluginTheme: true,
      theme,
      tone: isLight ? "light" : "dark",
      glass: isGlass,
      surface: IS_QAM ? "qam" : "console",
      language: window.HD_I18N ? window.HD_I18N.getLang() : "zh-CN",
      cssVars: {
        "--bg-base": isGlass ? "transparent" : pick("--bg-base", isLight ? "#ebf1f9" : "#0e1014"),
        "--bg-app": isGlass ? "transparent" : pick("--bg-base", isLight ? "#ebf1f9" : "#0e1014"),
        "--bg-elevated": pick("--bg-elevated", isLight ? "rgba(255,255,255,0.92)" : "rgba(20,23,29,0.88)"),
        "--bg-card": isGlass
          ? (isLight ? "rgba(255,255,255,0.56)" : "rgba(18,26,42,0.48)")
          : pick("--bg-card-solid", isLight ? "#ffffff" : "rgba(24,28,35,0.86)"),
        "--bg-row": pick("--bg-row", isLight ? "rgba(232,239,249,0.92)" : "rgba(31,36,45,0.72)"),
        "--bg-subtile": pick("--bg-subtile", isLight ? "rgba(232,239,249,0.88)" : "rgba(31,36,45,0.72)"),
        "--bg-well": pick("--bg-well", isLight ? "rgba(224,233,245,0.88)" : "rgba(11,13,17,0.88)"),
        "--text-primary": pick("--text-primary", isLight ? "#0f172a" : "#f2f5fa"),
        "--text-secondary": pick("--text-secondary", isLight ? "#475569" : "#a7b1c2"),
        "--text-muted": pick("--text-muted", isLight ? "#64748b" : "#6c7688"),
        "--border": pick("--border", isLight ? "rgba(15,23,42,0.11)" : "rgba(255,255,255,0.09)"),
        "--border-strong": pick("--border-strong", isLight ? "rgba(15,23,42,0.20)" : "rgba(255,255,255,0.16)"),
        "--accent": pick("--accent", isLight ? "#2563eb" : "#1a8cff"),
        "--accent-hover": pick("--accent-hover", isLight ? "#1d4ed8" : "#3399ff"),
        "--accent-soft": pick("--accent-soft", isLight ? "rgba(37,99,235,0.14)" : "rgba(26,140,255,0.16)"),
        "--radius-md": pick("--radius-md", isGlass ? "14px" : "10px"),
        "--radius-lg": pick("--radius-lg", isGlass ? "18px" : "14px"),
        "--success": "#22c55e",
        "--warn": "#f59e0b",
        "--danger": "#ef4444"
      }
    };
  }

  let lastPushedPluginThemeSig = "";

  function pushThemeToActivePluginFrame(force = false) {
    const iframe = document.getElementById("activePluginFrame");
    if (!iframe?.contentWindow) return;
    const payload = collectPluginThemePayload();
    const sig = `${iframe.dataset.pluginId || ""}|${iframe.dataset.reloadNonce || ""}|${JSON.stringify(payload)}`;
    if (!force && sig === lastPushedPluginThemeSig) return;
    lastPushedPluginThemeSig = sig;
    try {
      iframe.contentWindow.postMessage(payload, "*");
    } catch {}
  }

  function forwardEventToPluginFrame(pluginId, eventName, data) {
    const iframe = document.getElementById("activePluginFrame");
    if (!iframe?.contentWindow || state.activePluginId !== pluginId) return;
    try {
      iframe.contentWindow.postMessage({ __halodeckPluginEvent: true, eventName, data }, "*");
    } catch {}
  }

  function forwardGamepadToPluginFrame(action) {
    const iframe = document.getElementById("activePluginFrame");
    if (!iframe?.contentWindow) return false;
    try {
      iframe.contentWindow.postMessage({ __halodeckPluginGamepad: true, action }, "*");
      return true;
    } catch {
      return false;
    }
  }

  function buildPluginIframeSrc(plugin) {
    const theme = state.snapshot?.settings?.uiTheme || "aurora";
    const surface = IS_QAM ? "qam" : "console";
    const lang = window.HD_I18N ? window.HD_I18N.getLang() : "zh-CN";
    const sep = plugin.entryUrl.includes("?") ? "&" : "?";
    return `${plugin.entryUrl}${sep}surface=${encodeURIComponent(surface)}&theme=${encodeURIComponent(theme)}&lang=${encodeURIComponent(lang)}&v=${state.pluginReloadNonce}`;
  }

  function renderPluginPermBadges(perms) {
    if (!perms || !perms.length) {
      return `<span class="plugin-perm-pill t1">无特殊权限</span>`;
    }
    return perms.map((p) => {
      const meta = PLUGIN_PERM_META[p] || { label: p, tier: "t2" };
      return `<span class="plugin-perm-pill ${meta.tier}">${esc(meta.label)}</span>`;
    }).join("");
  }

  function renderPluginSandboxShell(plugin, backLabel) {
    const devMode = !!state.snapshot?.settings?.pluginDeveloperMode;
    return `
      <div class="plugin-frame-shell ${IS_QAM ? "is-qam" : ""}">
        <div class="plugin-frame-bar">
          <div style="display:flex;align-items:center;gap:8px;min-width:0;">
            <button id="btnPluginBack" class="btn btn-sm" data-focusable="true">← ${esc(backLabel)} [B]</button>
            <strong class="plugin-frame-title">${esc(plugin.name)}</strong>
            <span class="hh-card-badge">v${esc(plugin.version)}</span>
          </div>
          <div style="display:flex;align-items:center;gap:6px;">
            ${plugin.hasBackend && devMode ? `<button id="btnPluginFrameRestartBackend" class="btn btn-sm" data-focusable="true">重启后端</button>` : ""}
            ${plugin.hasBackend ? `<button id="btnPluginFrameLogs" class="btn btn-sm" data-focusable="true">日志</button>` : ""}
            <button id="btnPluginFrameReload" class="btn btn-sm" data-focusable="true">重载</button>
          </div>
        </div>
        ${IS_GAMEBAR ? renderGameBarPluginFallback(plugin) : `
        <iframe
          id="activePluginFrame"
          class="plugin-iframe"
          data-plugin-id="${esc(plugin.id)}"
          data-reload-nonce="${state.pluginReloadNonce}"
          sandbox="allow-scripts allow-forms"
          src="${esc(buildPluginIframeSrc(plugin))}"
          title="${esc(plugin.name)}">
        </iframe>`}
      </div>
    `;
  }

  // 小组件是 UWP 沙箱进程，读不到 %LOCALAPPDATA%\AllyDeck\plugins 里的插件页面文件，
  // 插件 iframe 无法加载：先降级为提示，引导到主控台打开。
  function renderGameBarPluginFallback(plugin) {
    return `
      <div class="hh-card gamebar-plugin-fallback" style="margin:12px;padding:16px;display:flex;flex-direction:column;gap:10px;align-items:flex-start;">
        <strong>请在主控台中打开</strong>
        <span class="cw-row-sub">插件「${esc(plugin.name)}」的页面暂时无法在 Game Bar 小组件里显示，请在 AllyDeck 主控台中使用。</span>
        <button class="btn btn-sm btn-primary" data-gamebar-open-console="${esc(plugin.id)}" data-focusable="true">打开主控台</button>
      </div>
    `;
  }

  document.addEventListener("click", async (ev) => {
    const btn = ev.target && ev.target.closest ? ev.target.closest("[data-gamebar-open-console]") : null;
    if (!btn) return;
    ev.preventDefault();
    try {
      await rpc("showConsole", { tab: "plugins" });
    } catch (err) {
      showToast(err.message || "无法打开主控台", "error");
    }
  });

  async function ensurePluginStoreLoaded(force = false) {
    if (state.pluginStoreLoading) return;
    if (!force && state.pluginStoreData) return;
    state.pluginStoreLoading = true;
    render();
    try {
      state.pluginStoreData = await rpc("fetchPluginStore", {});
    } catch (err) {
      showToast(err.message || "拉取插件商店失败", "error");
    } finally {
      state.pluginStoreLoading = false;
      render();
    }
  }

  function renderPluginsConsoleView() {
    const plugins = state.snapshot?.plugins || [];
    if (state.activePluginId) {
      const active = plugins.find((p) => p.id === state.activePluginId && p.enabled && p.isValid);
      if (active) {
        return renderPluginSandboxShell(active, "插件中心");
      }
      state.activePluginId = null;
    }

    const sub = state.pluginsSubTab || "installed";
    const storeData = state.pluginStoreData;
    const settings = state.snapshot?.settings || {};
    const customUrls = settings.pluginStoreUrls || [];
    const communityIndexEnabled = storeData?.communityIndexEnabled !== undefined
      ? !!storeData.communityIndexEnabled
      : !!settings.enableCommunityPluginIndex;
    const devMode = !!settings.pluginDeveloperMode;
    const mirrorValue = state.pluginMirrorDraft !== null ? state.pluginMirrorDraft : (settings.pluginDownloadMirrorPrefix || "");
    const dlProg = state.pluginDownloadProgress;

    if (sub === "store" && !storeData && !state.pluginStoreLoading) {
      setTimeout(() => ensurePluginStoreLoaded(false), 0);
    }

    const updatableCount = (storeData?.items || []).filter((x) => x.hasUpdate && !x.isRevoked).length;
    const catFilter = state.pluginStoreCategory || "all";
    const q = (state.pluginStoreSearch || "").trim().toLowerCase();
    const storeItems = (storeData?.items || []).filter((item) => {
      if (catFilter !== "all" && (item.category || "utility").toLowerCase() !== catFilter) return false;
      if (!q) return true;
      return (item.name || "").toLowerCase().includes(q) ||
             (item.id || "").toLowerCase().includes(q) ||
             (item.description || "").toLowerCase().includes(q) ||
             (item.author || "").toLowerCase().includes(q) ||
             (item.sourceName || "").toLowerCase().includes(q) ||
             (item.category || "").toLowerCase().includes(q);
    });

    return `
      <div class="page-scroll">
        <div class="plugins-page">
          <div class="hh-card">
            <div class="hh-card-head">
              <div>
                <span class="hh-card-title">社区插件</span>
                <div class="cw-row-sub" style="margin-top:3px;">零服务器静态源商店 + 隔离前端与独立后端进程；支持开源 Commit 锁包与 SHA-256 校验。</div>
              </div>
              <div style="display:flex;align-items:center;gap:6px;flex-wrap:wrap;">
                <button id="btnTogglePluginDevMode" class="btn btn-sm ${devMode ? "btn-primary" : ""}" data-focusable="true" title="开启后显示本地目录直导、重启后端与快捷目录按钮">${devMode ? "🛠 开发者模式：开" : "🛠 开发者模式"}</button>
                ${devMode ? `<button id="btnInstallPluginFolder" class="btn btn-sm" data-focusable="true">导入本地目录</button>` : ""}
                <button id="btnInstallPluginZip" class="btn btn-sm btn-primary" data-focusable="true">导入本地 .zip</button>
                <button id="btnOpenPluginsFolder" class="btn btn-sm" data-focusable="true">插件目录</button>
                <button id="btnRefreshPlugins" class="btn btn-sm" data-focusable="true">刷新</button>
              </div>
            </div>

            <div class="plugin-subtabs-bar">
              <div class="plugin-subtabs" style="margin-bottom:0;">
                <button class="pill-btn small ${sub === "installed" ? "active" : ""}" data-plugin-subtab="installed" data-focusable="true">已安装 (${plugins.length})</button>
                <button class="pill-btn small ${sub === "store" ? "active" : ""}" data-plugin-subtab="store" data-focusable="true">插件商店${storeData?.items?.length ? ` (${storeData.items.length})` : ""}${updatableCount > 0 ? ` · ${updatableCount} 可更新` : ""}</button>
                <button class="pill-btn small ${sub === "url" ? "active" : ""}" data-plugin-subtab="url" data-focusable="true">链接直装</button>
              </div>
              <div class="global-mirror-bar">
                <span class="global-mirror-dot ${settings.pluginDownloadMirrorPrefix ? "is-mirror" : ""}"></span>
                <span class="global-mirror-text">下载线路：<strong>${esc(resolveMirrorInfo(settings.pluginDownloadMirrorPrefix).shortLabel)}</strong></span>
                <button id="btnPluginsGoMirror" class="bento-link-pill" data-focusable="true">切换线路 →</button>
              </div>
            </div>

            <div id="pluginDlProgressBanner" class="plugin-dl-banner ${dlProg ? "" : "hidden"}">
              ${dlProg ? `正在下载：${esc(dlProg.label)} · ${Math.round(dlProg.percent || 0)}%` : ""}
            </div>

            ${sub === "installed" ? (
              plugins.length === 0 ? `
                <div class="plugins-empty">
                  <div class="plugins-empty-icon">🔌</div>
                  <strong>暂未安装任何社区插件</strong>
                  <p>可切到「插件商店」一键安装官方皮肤/笔记插件，或在「链接直装」粘贴社区作者的 GitHub 仓库（<code>owner/repo</code>）。</p>
                </div>
              ` : `
                <div class="plugin-list">
                  ${plugins.map((p) => `
                    <div class="plugin-card ${p.enabled ? "is-enabled" : ""} ${!p.isValid ? "is-invalid" : ""}">
                      <div class="plugin-card-icon">
                        ${p.iconUrl ? `<img src="${esc(p.iconUrl)}" alt="" />` : `<span>🔌</span>`}
                      </div>
                      <div class="plugin-card-main">
                        <div class="plugin-card-head">
                          <strong>${esc(p.name)}</strong>
                          <span class="hh-card-badge">v${esc(p.version || "1.0.0")}</span>
                          ${p.author ? `<span class="cw-row-sub">by ${esc(p.author)}</span>` : ""}
                          ${renderPluginTrustBadge(p)}
                          ${p.hasBackend && p.backendRunning ? `<span class="hh-card-badge live">后端运行中</span>` : ""}
                        </div>
                        <div class="plugin-card-desc">${esc(p.description || p.id)}</div>
                        ${p.revokedByStore ? `<div class="plugin-card-err">安全熔断：${esc(p.revokedReason || "官方商店已下架此插件，已自动停用")}</div>` : !p.isValid ? `<div class="plugin-card-err">校验失败：${esc(p.validationError)}</div>` : `
                          <div class="plugin-perm-row">
                            ${(p.mount || []).map((m) => `<span class="plugin-mount-pill">${m === "qam" ? "侧栏" : "主界面"}</span>`).join("")}
                            ${renderPluginPermBadges(p.permissions)}
                          </div>
                        `}
                      </div>
                      <div class="plugin-card-actions">
                        ${p.isValid && p.enabled && !p.revokedByStore && (p.mount || []).includes("console") ? `<button class="btn btn-sm btn-primary" data-plugin-open="${esc(p.id)}" data-focusable="true">打开</button>` : ""}
                        ${devMode && p.isValid ? `<button class="btn btn-sm" data-plugin-open-dir="${esc(p.id)}" data-focusable="true">目录</button>` : ""}
                        ${devMode && p.isValid && p.hasBackend ? `<button class="btn btn-sm" data-plugin-restart-backend="${esc(p.id)}" data-focusable="true">重启后端</button>` : ""}
                        ${p.isValid && p.hasBackend ? `<button class="btn btn-sm" data-plugin-logs="${esc(p.id)}" data-focusable="true">日志</button>` : ""}
                        ${p.isValid && !p.revokedByStore ? renderSwitch(`swPlugin_${p.id}`, !!p.enabled) : ""}
                        <button class="btn btn-sm btn-danger-soft" data-plugin-uninstall="${esc(p.id)}" data-focusable="true">卸载</button>
                      </div>
                    </div>
                  `).join("")}
                </div>
              `
            ) : sub === "store" ? `
              <div class="plugin-store-toolbar">
                <input id="pluginStoreSearchInput" class="plugin-text-input" type="text" placeholder="搜索商店插件名称、作者或简介..." value="${esc(state.pluginStoreSearch)}" />
                <button id="btnToggleCommunityIndex" class="plugin-community-toggle ${communityIndexEnabled ? "is-on" : ""}" role="switch" aria-checked="${communityIndexEnabled ? "true" : "false"}" data-focusable="true">
                  <span class="plugin-community-toggle-label">包含社区第三方源（非官方）</span>
                  <span id="swCommunityIndex" class="cw-switch ${communityIndexEnabled ? "on" : ""}" aria-hidden="true"><span class="cw-switch-thumb"></span></span>
                </button>
                ${updatableCount > 0 ? `<button id="btnUpdateAllPlugins" class="btn btn-sm btn-primary" data-focusable="true">一键更新全部 (${updatableCount})</button>` : ""}
                <button id="btnRefreshPluginStore" class="btn btn-sm" data-focusable="true">${state.pluginStoreLoading ? "拉取中..." : "刷新商店"}</button>
              </div>

              <div class="plugin-category-row">
                ${PLUGIN_CATEGORY_TABS.map((cat) => `
                  <button class="pill-btn small ${catFilter === cat.id ? "active" : ""}" data-store-category="${esc(cat.id)}" data-focusable="true">${esc(cat.label)}</button>
                `).join("")}
              </div>

              <div class="plugin-sources-box">
                <div class="plugin-sources-list">
                  ${(storeData?.sources || []).map((s) => `
                    <span class="plugin-source-chip ${s.error ? "is-err" : (s.isOfficial ? "is-official" : (s.isCommunityIndex ? "is-community" : ""))}" title="${esc(s.error || s.sourceUrl)}">
                      ${s.isOfficial ? "官方源" : (s.isCommunityIndex ? "社区源" : "第三方源")} · ${esc(s.storeName)} (${s.count})${s.error ? " ⚠" : ""}
                      ${!s.isOfficial && !s.isCommunityIndex ? `<button class="plugin-source-del" data-remove-store-url="${esc(s.sourceUrl)}" title="移除该商店源">×</button>` : ""}
                    </span>
                  `).join("")}
                </div>
                <div class="plugin-store-add-row">
                  <input id="pluginAddSourceInput" class="plugin-text-input" type="text" placeholder="添加第三方社区 store.json 源地址 (https://...)" value="${esc(state.pluginCustomSourceDraft)}" />
                  <button id="btnAddPluginStoreUrl" class="btn btn-sm" data-focusable="true">+ 订阅源</button>
                </div>
              </div>

              ${communityIndexEnabled ? `
                <div class="plugin-community-disclaimer" role="note">
                  <span class="plugin-community-disclaimer-icon" aria-hidden="true">⚠</span>
                  <span>已开启社区第三方插件源检索：标注「社区第三方 · 非官方」的插件由外部作者独立维护，AllyDeck 不保证其纯净性、安全性或反作弊兼容性，请自行审查源码与权限后按需安装。</span>
                </div>
              ` : ""}

              ${state.pluginStoreLoading && !storeData ? `
                <div class="plugins-empty compact"><p>正在通过 jsDelivr / GitHub 拉取商店目录...</p></div>
              ` : storeItems.length === 0 ? `
                <div class="plugins-empty compact"><p>${storeData?.sources?.some((s) => s.error) ? esc(storeData.sources.find((s) => s.error)?.error || "拉取商店失败") : "暂无匹配的商店插件"}</p></div>
              ` : `
                <div class="plugin-list">
                  ${storeItems.map((item) => `
                    <div class="plugin-card ${item.isInstalled ? "is-enabled" : ""} ${item.isCommunityIndex ? "is-community" : ""}">
                      <div class="plugin-card-icon"><span>${item.category === "theme" ? "🎨" : item.category === "developer" ? "🛠" : item.category === "monitor" ? "📊" : item.category === "trainer" ? "🎮" : "🔌"}</span></div>
                      <div class="plugin-card-main">
                        <div class="plugin-card-head">
                          <strong>${esc(item.name)}</strong>
                          <span class="hh-card-badge">v${esc(item.version)}</span>
                          <span class="cw-row-sub">by ${esc(item.author || "社区")}</span>
                          ${item.isOfficialSource
                            ? `<span class="plugin-source-badge is-official">官方纯净</span>`
                            : item.isCommunityIndex
                              ? `<span class="plugin-source-badge is-community">社区第三方 · 非官方</span>`
                              : `<span class="plugin-mount-pill">${esc(item.sourceName)}</span>`}
                          ${renderPluginTrustBadge(item)}
                        </div>
                        <div class="plugin-card-desc">${esc(item.description || item.id)}</div>
                        ${item.isCommunityIndex && item.communityWarning ? `<div class="plugin-community-card-warn">⚠ ${esc(item.communityWarning)}</div>` : ""}
                        <div class="plugin-perm-row">
                          ${(item.mount || []).map((m) => `<span class="plugin-mount-pill">${m === "qam" ? "侧栏" : "主界面"}</span>`).join("")}
                          ${renderPluginPermBadges(item.permissions)}
                        </div>
                      </div>
                      <div class="plugin-card-actions">
                        <button class="btn btn-sm" data-store-detail="${esc(item.id)}" data-focusable="true">详情</button>
                        ${(() => {
                          const inst = plugins.find((x) => x.id === item.id);
                          if (item.isRevoked) {
                            return inst
                              ? `<button class="btn btn-sm btn-danger-soft" data-plugin-uninstall="${esc(inst.id)}" data-focusable="true">立即卸载</button>`
                              : `<span class="plugin-trust-pill is-revoked">禁止安装</span>`;
                          }
                          const updateBtn = item.hasUpdate
                            ? `<button class="btn btn-sm btn-primary" data-store-install="${esc(item.zipUrl)}" data-store-sha="${esc(item.sha256 || "")}" data-store-name="${esc(item.name)}" data-focusable="true">更新 v${esc(item.version)}</button>`
                            : "";
                          if (item.isInstalled && inst) {
                            return `${updateBtn}
                              <button class="btn btn-sm ${inst.enabled ? "" : "btn-primary"}" data-plugin-toggle="${esc(inst.id)}" data-focusable="true">${inst.enabled ? "停用" : "启用"}</button>
                              <button class="btn btn-sm btn-danger-soft" data-plugin-uninstall="${esc(inst.id)}" data-focusable="true">卸载</button>`;
                          }
                          return `<button class="btn btn-sm btn-primary" data-store-install="${esc(item.zipUrl)}" data-store-sha="${esc(item.sha256 || "")}" data-store-name="${esc(item.name)}" data-focusable="true">安装</button>`;
                        })()}
                      </div>
                    </div>
                  `).join("")}
                </div>
              `}
            ` : `
              <div class="plugin-url-panel">
                <div class="plugin-consent-warn">
                  支持直接粘贴任意社区插件的 <code>https://.../*.zip</code> 下载链接，或 GitHub 仓库名（如 <code>owner/repo</code>，自动解析最新 Release 中的 <code>.zip</code>）。安装后默认处于停用状态，确认权限后才会运行。
                </div>
                <div class="plugin-store-add-row" style="margin-top:8px;">
                  <input id="pluginDirectUrlInput" class="plugin-text-input" type="text" placeholder="例如：owner/halodeck-plugin 或 https://github.com/.../plugin.zip" value="${esc(state.pluginDirectUrlDraft)}" />
                  <input id="pluginDirectSha256Input" class="plugin-text-input" type="text" placeholder="发行方提供的 SHA-256" aria-label="SHA-256" value="${esc(state.pluginDirectSha256Draft || "")}" />
                  <button id="btnInstallPluginFromUrl" class="btn btn-sm btn-primary" data-focusable="true">下载并安装</button>
                </div>
                <div class="plugin-sources-box" style="margin-top:12px;">
                  <div style="display:flex;align-items:center;justify-content:space-between;gap:10px;flex-wrap:wrap;">
                    <div>
                      <div style="font-size:12.5px;font-weight:700;margin-bottom:2px;">当前下载线路：${esc(resolveMirrorInfo(settings.pluginDownloadMirrorPrefix).label)}</div>
                      <div class="cw-row-sub">插件压缩包与商店拉取均使用全局下载加速线路，并强制校验官方 SHA-256 哈希。</div>
                    </div>
                    <button id="btnPluginsGoMirrorUrl" class="btn btn-sm" data-focusable="true">切换线路 →</button>
                  </div>
                </div>
                <div class="cw-row-sub" style="margin-top:8px;">
                  自定义已订阅的第三方商店源（共 ${customUrls.length} 个）：可在「插件商店」页管理增删。
                </div>
              </div>
            `}
          </div>
        </div>
      </div>
    `;
  }

  function renderQamPluginsView() {
    const allPlugins = state.snapshot?.plugins || [];
    const enabledQam = allPlugins.filter((p) => p.enabled && p.isValid && (p.mount || []).includes("qam"));
    if (state.activePluginId) {
      const active = enabledQam.find((p) => p.id === state.activePluginId);
      if (active) {
        return renderPluginSandboxShell(active, "已启用插件");
      }
      state.activePluginId = null;
    }

    const qSub = state.qamPluginSubTab || "enabled";
    const storeData = state.pluginStoreData;
    const settings = state.snapshot?.settings || {};
    const communityIndexEnabled = storeData?.communityIndexEnabled !== undefined
      ? !!storeData.communityIndexEnabled
      : !!settings.enableCommunityPluginIndex;
    const dlProg = state.pluginDownloadProgress;
    if (qSub === "store" && !storeData && !state.pluginStoreLoading) {
      setTimeout(() => ensurePluginStoreLoaded(false), 0);
    }

    const q = (state.pluginStoreSearch || "").trim().toLowerCase();
    const storeItems = (storeData?.items || []).filter((item) => {
      if (!q) return true;
      return (item.name || "").toLowerCase().includes(q) ||
             (item.id || "").toLowerCase().includes(q) ||
             (item.description || "").toLowerCase().includes(q) ||
             (item.author || "").toLowerCase().includes(q) ||
             (item.sourceName || "").toLowerCase().includes(q) ||
             (item.category || "").toLowerCase().includes(q);
    });

    let bodyHtml = "";
    if (qSub === "enabled") {
      bodyHtml = enabledQam.length === 0 ? `
        <div class="plugins-empty compact">
          <p>${allPlugins.length > 0 ? `已安装 ${allPlugins.length} 个插件但尚未启用。` : "暂无已启用的侧栏插件。"}</p>
          <div style="display:flex;gap:6px;justify-content:center;margin-top:8px;flex-wrap:wrap;">
            ${allPlugins.length > 0 ? `<button class="btn btn-sm btn-primary" data-qam-plugin-subtab="manage" data-focusable="true">去管理启用 (${allPlugins.length})</button>` : ""}
            <button class="btn btn-sm" data-qam-plugin-subtab="store" data-focusable="true">逛插件商店</button>
          </div>
        </div>
      ` : `
        <div class="qam-plugin-list">
          ${enabledQam.map((p) => `
            <button class="qam-plugin-item" data-plugin-open="${esc(p.id)}" data-focusable="true">
              <div class="qam-plugin-icon">${p.iconUrl ? `<img src="${esc(p.iconUrl)}" alt="" />` : "🔌"}</div>
              <div class="qam-plugin-copy">
                <strong>${esc(p.name)}</strong>
                <span>${esc(p.description || `v${p.version}`)}</span>
              </div>
              <span class="qam-plugin-arrow">▸</span>
            </button>
          `).join("")}
        </div>
      `;
    } else if (qSub === "manage") {
      bodyHtml = `
        <div style="display:flex;gap:6px;margin-bottom:8px;">
          <button id="btnInstallPluginZip" class="btn btn-sm btn-primary" style="flex:1;" data-focusable="true">导入 .zip</button>
          <button id="btnRefreshPlugins" class="btn btn-sm" data-focusable="true">刷新</button>
        </div>
        ${allPlugins.length === 0 ? `
          <div class="plugins-empty compact">
            <p>尚未安装任何插件，可切到「商店」一键下载安装。</p>
            <button class="btn btn-sm btn-primary" style="margin-top:8px;" data-qam-plugin-subtab="store" data-focusable="true">浏览插件商店</button>
          </div>
        ` : `
          <div class="qam-plugin-list">
            ${allPlugins.map((p) => `
              <div class="qam-plugin-manage-row ${p.enabled ? "is-enabled" : ""}">
                <div class="qam-plugin-manage-top">
                  <div class="qam-plugin-copy">
                    <strong>${esc(p.name)}</strong>
                    <span>v${esc(p.version || "1.0.0")}${p.hasBackend ? " · 独立后端" : ""}${!p.isValid ? ` · ⚠ ${esc(p.validationError)}` : ""}</span>
                  </div>
                  ${p.isValid ? renderSwitch(`swPlugin_${p.id}`, !!p.enabled) : ""}
                </div>
                <div class="qam-plugin-manage-actions">
                  ${p.isValid && p.enabled && (p.mount || []).includes("qam") ? `<button class="btn btn-sm btn-primary" data-plugin-open="${esc(p.id)}" data-focusable="true">打开</button>` : ""}
                  ${p.isValid && p.hasBackend ? `<button class="btn btn-sm" data-plugin-logs="${esc(p.id)}" data-focusable="true">日志</button>` : ""}
                  <button class="btn btn-sm btn-danger-soft" data-plugin-uninstall="${esc(p.id)}" data-focusable="true">卸载</button>
                </div>
              </div>
            `).join("")}
          </div>
        `}
      `;
    } else {
      bodyHtml = `
        <div class="plugin-store-toolbar" style="margin-bottom:6px;">
          <input id="pluginStoreSearchInput" class="plugin-text-input" type="text" placeholder="搜索商店插件..." value="${esc(state.pluginStoreSearch)}" />
          <button id="btnRefreshPluginStore" class="btn btn-sm" data-focusable="true">${state.pluginStoreLoading ? "..." : "刷新"}</button>
        </div>
        <button id="btnToggleCommunityIndex" class="plugin-community-toggle is-qam ${communityIndexEnabled ? "is-on" : ""}" role="switch" aria-checked="${communityIndexEnabled ? "true" : "false"}" data-focusable="true">
          <span class="plugin-community-toggle-label">包含社区第三方源（非官方）</span>
          <span id="swCommunityIndex" class="cw-switch ${communityIndexEnabled ? "on" : ""}" aria-hidden="true"><span class="cw-switch-thumb"></span></span>
        </button>
        ${communityIndexEnabled ? `
          <div class="plugin-community-disclaimer is-qam" role="note">
            <span class="plugin-community-disclaimer-icon" aria-hidden="true">⚠</span>
            <span>已开启社区第三方插件源检索：标注「社区第三方 · 非官方」的插件由外部作者独立维护，AllyDeck 不保证其纯净性、安全性或反作弊兼容性，请自行审查源码与权限后按需安装。</span>
          </div>
        ` : ""}
        <div id="pluginDlProgressBanner" class="plugin-dl-banner ${dlProg ? "" : "hidden"}">
          ${dlProg ? `下载中：${esc(dlProg.label)} · ${Math.round(dlProg.percent || 0)}%` : ""}
        </div>
        ${state.pluginStoreLoading && !storeData ? `
          <div class="plugins-empty compact"><p>正在拉取插件商店目录...</p></div>
        ` : storeItems.length === 0 ? `
          <div class="plugins-empty compact"><p>${storeData?.sources?.some((s) => s.error) ? esc(storeData.sources.find((s) => s.error)?.error || "拉取商店失败") : "暂无匹配的商店插件"}</p></div>
        ` : `
          <div class="qam-plugin-list">
            ${storeItems.map((item) => `
              <div class="qam-plugin-manage-row ${item.isInstalled ? "is-enabled" : ""} ${item.isCommunityIndex ? "is-community" : ""}">
                <div class="qam-plugin-manage-top">
                  <div class="qam-plugin-copy">
                    <strong>${item.category === "theme" ? "🎨 " : item.category === "trainer" ? "🎮 " : "🔌 "}${esc(item.name)}</strong>
                    <span>v${esc(item.version)} · ${esc(item.author || "社区")}${item.isCommunityIndex ? " · 社区第三方 · 非官方" : ""}</span>
                  </div>
                  ${(() => {
                    const inst = allPlugins.find((x) => x.id === item.id);
                    if (item.hasUpdate) {
                      return `<button class="btn btn-sm btn-primary" data-store-install="${esc(item.zipUrl)}" data-store-sha="${esc(item.sha256 || "")}" data-store-name="${esc(item.name)}" data-focusable="true">更新</button>`;
                    }
                    if (item.isInstalled && inst) {
                      return `<div style="display:flex;gap:4px;">
                        <button class="btn btn-sm ${inst.enabled ? "" : "btn-primary"}" data-plugin-toggle="${esc(inst.id)}" data-focusable="true">${inst.enabled ? "停用" : "启用"}</button>
                        <button class="btn btn-sm btn-danger-soft" data-plugin-uninstall="${esc(inst.id)}" data-focusable="true">卸载</button>
                      </div>`;
                    }
                    return `<button class="btn btn-sm btn-primary" data-store-install="${esc(item.zipUrl)}" data-store-sha="${esc(item.sha256 || "")}" data-store-name="${esc(item.name)}" data-focusable="true">安装</button>`;
                  })()}
                </div>
                <div class="qam-plugin-store-desc">${esc(item.description || item.id)}</div>
                ${item.isCommunityIndex && item.communityWarning ? `<div class="plugin-community-card-warn">⚠ ${esc(item.communityWarning)}</div>` : ""}
              </div>
            `).join("")}
          </div>
        `}
      `;
    }

    return `
      <div class="qam-body">
        <div class="qam-section">
          <div class="qam-section-title">
            <span>插件扩展 (Decky)</span>
            <span class="hh-card-badge ${enabledQam.length ? "live" : ""}">${enabledQam.length}/${allPlugins.length} 已启用</span>
          </div>
          <div class="qam-plugin-subtabs">
            <button class="pill-btn qam-pill ${qSub === "enabled" ? "active" : ""}" data-qam-plugin-subtab="enabled" data-focusable="true">已启用 (${enabledQam.length})</button>
            <button class="pill-btn qam-pill ${qSub === "manage" ? "active" : ""}" data-qam-plugin-subtab="manage" data-focusable="true">管理 (${allPlugins.length})</button>
            <button class="pill-btn qam-pill ${qSub === "store" ? "active" : ""}" data-qam-plugin-subtab="store" data-focusable="true">商店</button>
          </div>
          ${bodyHtml}
          <button id="btnQamOpenPluginCenter" class="btn btn-sm" style="width:100%;margin-top:8px;" data-focusable="true">打开主界面「插件扩展」</button>
        </div>
      </div>
    `;
  }

  function openPluginConsentModal(plugin) {
    const modal = document.getElementById("modalBackdrop");
    const title = document.getElementById("modalTitle");
    const sub = document.getElementById("modalSubtitle");
    const body = document.getElementById("modalBody");
    if (!modal || !title || !sub || !body) return;

    title.textContent = `首次启用第三方社区插件：${plugin.name}`;
    sub.textContent = `${plugin.id} · v${plugin.version}${plugin.author ? ` · 作者 ${plugin.author}` : ""}`;
    body.innerHTML = `
      <div style="display:flex;flex-direction:column;gap:12px;">
        <div class="plugin-consent-warn">
          该插件由第三方社区开发者提供。启用后请自行甄别其来源与用途。
        </div>
        ${plugin.hasBackend ? "<p>确认后，此版本可以在本机启动可执行文件或脚本，包括在后台自动启动。</p>" : ""}
        <div>
          <div style="font-size:12px;font-weight:700;margin-bottom:6px;">该插件申请的权限：</div>
          <div class="plugin-perm-row">${renderPluginPermBadges(plugin.permissions)}</div>
        </div>
        <div style="display:flex;justify-content:flex-end;gap:8px;margin-top:6px;">
          <button id="btnPluginConsentCancel" class="btn btn-sm" data-focusable="true">取消</button>
          <button id="btnPluginConsentConfirm" class="btn btn-sm btn-primary" data-focusable="true">我已知晓风险并启用</button>
        </div>
      </div>
    `;

    modal.classList.remove("hidden");
    localizeSubtree(modal);
    document.getElementById("btnPluginConsentCancel")?.addEventListener("click", () => {
      modal.classList.add("hidden");
      applySpatialFocus();
    });
    document.getElementById("btnPluginConsentConfirm")?.addEventListener("click", async () => {
      try {
        await rpc("setPluginEnabled", { pluginId: plugin.id, enabled: true, consentAccepted: true, installRevision: plugin.installRevision });
        modal.classList.add("hidden");
        showToast(`已启用插件：${plugin.name}`, "success");
      } catch (err) {
        showToast(err.message, "error");
      }
    });
    state.focusIndex = 0;
    applySpatialFocus();
  }

  async function openPluginLogsModal(pluginId, pluginName) {
    try {
      const res = await rpc("getPluginLogs", { pluginId });
      const modal = document.getElementById("modalBackdrop");
      const title = document.getElementById("modalTitle");
      const sub = document.getElementById("modalSubtitle");
      const body = document.getElementById("modalBody");
      if (!modal || !title || !sub || !body) return;
      title.textContent = `插件后端日志 · ${pluginName || pluginId}`;
      sub.textContent = res?.running ? "独立后端进程运行中" : "后端进程当前未运行（按需懒启动）";
      const lines = Array.isArray(res?.logs) && res.logs.length ? res.logs.join("\n") : "（暂无 stderr 调试输出）";
      body.innerHTML = `<pre class="log-viewer">${esc(lines)}</pre>`;
      modal.classList.remove("hidden");
      localizeSubtree(modal);
    } catch (err) {
      showToast(err.message, "error");
    }
  }

  async function setPowerAndFanControl(enabled) {
    try {
      const res = await rpc("setPowerAndFanControl", { enabled });
      if (res?.message) showToast(res.message, res.ok === false ? "error" : enabled ? "success" : "info");
    } catch (err) {
      showToast(err.message, "error");
    }
  }

  function openPowerControlConfirmModal() {
    const modal = document.getElementById("modalBackdrop");
    const title = document.getElementById("modalTitle");
    const sub = document.getElementById("modalSubtitle");
    const body = document.getElementById("modalBody");
    if (!modal || !title || !sub || !body) return;
    title.textContent = "由 AllyDeck 管理功耗与风扇";
    sub.textContent = "";
    body.innerHTML = `
      <div class="power-control-confirm">
        <p class="plugin-detail-desc">开启后 AllyDeck 会按自己的设置调节 TDP、风扇和稳帧省电，可能与 Armoury Crate 的设置互相覆盖。建议同时只用一个程序管理功耗与风扇。</p>
        <div class="modal-actions" style="margin-top:12px;">
          <button id="btnPowerControlConfirm" class="btn btn-primary" data-focusable="true">确认开启</button>
          <button id="btnPowerControlCancel" class="btn" data-focusable="true">取消</button>
        </div>
      </div>
    `;
    modal.classList.remove("hidden");
    localizeSubtree(modal);
    const modalItems = getFocusableItems();
    state.focusIndex = Math.max(0, modalItems.indexOf(document.getElementById("btnPowerControlConfirm")));
    applySpatialFocus();
    document.getElementById("btnPowerControlCancel")?.addEventListener("click", () => {
      modal.classList.add("hidden");
      applySpatialFocus();
    });
    document.getElementById("btnPowerControlConfirm")?.addEventListener("click", async () => {
      modal.classList.add("hidden");
      await setPowerAndFanControl(true);
    });
  }

  function openPluginDetailModal(item) {
    const modal = document.getElementById("modalBackdrop");
    const title = document.getElementById("modalTitle");
    const sub = document.getElementById("modalSubtitle");
    const body = document.getElementById("modalBody");
    if (!modal || !title || !sub || !body || !item) return;

    const perms = Array.isArray(item.permissions) ? item.permissions : [];
    const repoUrl = item.sourceRepo || item.homepage || "";
    const commitSha = item.sourceCommit || "";
    const commitUrl = repoUrl && commitSha ? `${repoUrl.replace(/\/$/, "")}/commit/${commitSha}` : "";

    title.textContent = `${item.name} · v${item.version}`;
    sub.textContent = `${item.id} · ${item.isOfficialSource ? "官方纯净商店" : (item.sourceName || "第三方社区源")}`;
    body.innerHTML = `
      <div class="plugin-detail-box">
        <div class="plugin-detail-head">
          ${item.isOfficialSource
            ? `<span class="plugin-source-badge is-official">官方纯净</span>`
            : item.isCommunityIndex
              ? `<span class="plugin-source-badge is-community">社区第三方 · 非官方</span>`
              : ""}
          ${renderPluginTrustBadge(item)}
          <span class="hh-card-badge">作者：${esc(item.author || "社区")}</span>
          ${item.isInstalled ? `<span class="hh-card-badge live">已安装 v${esc(item.installedVersion || item.version)}</span>` : ""}
        </div>
        ${item.isCommunityIndex && item.communityWarning ? `<div class="plugin-community-card-warn">⚠ ${esc(item.communityWarning)}</div>` : ""}
        <p class="plugin-detail-desc">${esc(item.description || "暂无说明")}</p>

        <div class="plugin-detail-meta">
          <div class="plugin-detail-row">
            <span>开源仓库</span>
            ${repoUrl ? `<button class="bento-link-pill" data-open-ext-url="${esc(repoUrl)}" data-focusable="true">${esc(repoUrl)} ↗</button>` : `<span class="cw-row-sub">未提供</span>`}
          </div>
          <div class="plugin-detail-row">
            <span>锁定 Commit</span>
            ${commitSha ? (commitUrl ? `<button class="bento-link-pill" data-open-ext-url="${esc(commitUrl)}" data-focusable="true"><code>${esc(commitSha.slice(0, 12))}</code> ↗</button>` : `<code>${esc(commitSha)}</code>`) : `<span class="cw-row-sub">未锁定</span>`}
          </div>
          <div class="plugin-detail-row">
            <span>SHA-256 校验</span>
            ${item.sha256 ? `<code class="plugin-detail-sha">${esc(item.sha256)}</code>` : `<span class="cw-row-sub">未声明（仅 HTTPS 传输）</span>`}
          </div>
        </div>

        <div class="plugin-detail-perms">
          <div style="font-size:12px;font-weight:700;margin-bottom:6px;">申请权限逐条解读（共 ${perms.length} 项）</div>
          ${perms.length === 0 ? `<div class="cw-row-sub">无需任何特殊系统权限（纯展示沙箱）。</div>` : perms.map((p) => {
            const meta = PLUGIN_PERM_META[p] || { label: p, tier: "t2", desc: "插件自定义权限声明。" };
            return `
              <div class="plugin-detail-perm-item">
                <span class="plugin-perm-pill ${meta.tier}">${esc(meta.label)}</span>
                <span class="cw-row-sub">${esc(meta.desc || "")}</span>
              </div>
            `;
          }).join("")}
        </div>

        <div class="modal-actions" style="margin-top:12px;">
          ${!item.isRevoked && (!item.isInstalled || item.hasUpdate) ? `<button id="btnDetailInstallPlugin" class="btn btn-primary" data-focusable="true">${item.hasUpdate ? `立即更新至 v${esc(item.version)}` : `安装 v${esc(item.version)}`}</button>` : ""}
          <button id="btnDetailClose" class="btn" data-i18n-en="Close" data-focusable="true">关闭</button>
        </div>
      </div>
    `;
    modal.classList.remove("hidden");
    localizeSubtree(modal);

    body.querySelectorAll("[data-open-ext-url]").forEach((btn) => {
      btn.addEventListener("click", async () => {
        try {
          await rpc("openExternalUrl", { url: btn.dataset.openExtUrl });
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });

    document.getElementById("btnDetailInstallPlugin")?.addEventListener("click", async () => {
      modal.classList.add("hidden");
      try {
        const res = await rpc("installPluginFromUrl", {
          url: item.zipUrl,
          sha256: item.sha256 || "",
          name: item.name
        });
        showToast(res?.message || "插件安装完成", "success");
        await ensurePluginStoreLoaded(true);
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.getElementById("btnDetailClose")?.addEventListener("click", () => {
      modal.classList.add("hidden");
    });
  }

  function bindPluginViewEvents() {
    const iframe = document.getElementById("activePluginFrame");
    if (iframe) {
      iframe.addEventListener("load", () => pushThemeToActivePluginFrame(true));
      document.getElementById("btnPluginBack")?.addEventListener("click", () => {
        state.activePluginId = null;
        state.focusIndex = 0;
        render();
      });
      document.getElementById("btnPluginFrameReload")?.addEventListener("click", () => {
        state.pluginReloadNonce++;
        render();
      });
      document.getElementById("btnPluginFrameRestartBackend")?.addEventListener("click", async () => {
        const p = (state.snapshot?.plugins || []).find((x) => x.id === state.activePluginId);
        if (!p) return;
        try {
          const res = await rpc("restartPluginBackend", { pluginId: p.id });
          showToast(res?.message || "已重启插件后端", "info");
          state.pluginReloadNonce++;
          render();
        } catch (err) {
          showToast(err.message, "error");
        }
      });
      document.getElementById("btnPluginFrameLogs")?.addEventListener("click", () => {
        const p = (state.snapshot?.plugins || []).find((x) => x.id === state.activePluginId);
        if (p) openPluginLogsModal(p.id, p.name);
      });
      return;
    }

    document.getElementById("btnTogglePluginDevMode")?.addEventListener("click", async () => {
      const next = !state.snapshot?.settings?.pluginDeveloperMode;
      try {
        await rpc("updatePluginPreferences", { pluginDeveloperMode: next });
        showToast(next ? "已开启插件开发者模式（显示目录直导、重启后端与源码目录入口）" : "已关闭插件开发者模式", "info");
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.getElementById("btnInstallPluginFolder")?.addEventListener("click", async () => {
      try {
        const res = await rpc("installPluginFolder", {});
        if (res?.cancelled) return;
        showToast(res?.message || "已从本地目录同步插件", "success");
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.querySelectorAll("[data-plugin-open-dir]").forEach((btn) => {
      btn.addEventListener("click", async () => {
        try {
          await rpc("openPluginDirectory", { pluginId: btn.dataset.pluginOpenDir });
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });

    document.querySelectorAll("[data-plugin-restart-backend]").forEach((btn) => {
      btn.addEventListener("click", async () => {
        try {
          const res = await rpc("restartPluginBackend", { pluginId: btn.dataset.pluginRestartBackend });
          showToast(res?.message || "已重启插件后端", "info");
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });

    document.querySelectorAll("[data-store-category]").forEach((btn) => {
      btn.addEventListener("click", () => {
        state.pluginStoreCategory = btn.dataset.storeCategory || "all";
        state.focusIndex = 0;
        render();
      });
    });

    document.querySelectorAll("[data-store-detail]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const id = btn.dataset.storeDetail;
        const item = (state.pluginStoreData?.items || []).find((x) => x.id === id);
        if (item) openPluginDetailModal(item);
      });
    });

    document.getElementById("btnUpdateAllPlugins")?.addEventListener("click", async () => {
      try {
        const res = await rpc("updateAllPlugins", {});
        showToast(res?.message || "批量更新完成", res?.ok ? "success" : "warn");
        await ensurePluginStoreLoaded(true);
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.getElementById("pluginMirrorPrefixInput")?.addEventListener("input", (e) => {
      state.pluginMirrorDraft = e.target.value || "";
    });

    document.getElementById("btnSavePluginMirror")?.addEventListener("click", async () => {
      const prefix = (document.getElementById("pluginMirrorPrefixInput")?.value || "").trim();
      try {
        await rpc("updatePluginPreferences", { pluginDownloadMirrorPrefix: prefix });
        state.pluginMirrorDraft = null;
        showToast(prefix ? `已保存 GitHub 镜像加速前缀：${prefix}` : "已切换为 GitHub 直连下载", "success");
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.getElementById("btnClearPluginMirror")?.addEventListener("click", async () => {
      try {
        await rpc("updatePluginPreferences", { pluginDownloadMirrorPrefix: "" });
        state.pluginMirrorDraft = null;
        showToast("已恢复 GitHub 直连下载", "info");
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.getElementById("btnPluginsGoMirror")?.addEventListener("click", () => navigateToSettings("about"));
    document.getElementById("btnPluginsGoMirrorUrl")?.addEventListener("click", () => navigateToSettings("about"));

    document.getElementById("btnInstallPluginZip")?.addEventListener("click", async () => {
      try {
        const res = await rpc("installPluginZip", {});
        if (res?.cancelled) return;
        showToast(res?.message || "插件导入成功", "success");
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.getElementById("btnOpenPluginsFolder")?.addEventListener("click", async () => {
      try {
        await rpc("openPluginsFolder", {});
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.getElementById("btnRefreshPlugins")?.addEventListener("click", async () => {
      try {
        const list = await rpc("listPlugins", {});
        if (state.snapshot) state.snapshot.plugins = list || [];
        if (state.pluginsSubTab === "store") {
          await ensurePluginStoreLoaded(true);
        } else {
          render();
        }
        showToast(`已刷新插件列表（已安装 ${(list || []).length} 个）`, "info");
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.querySelectorAll("[data-plugin-subtab]").forEach((btn) => {
      btn.addEventListener("click", () => {
        state.pluginsSubTab = btn.dataset.pluginSubtab || "installed";
        state.focusIndex = 0;
        render();
        if (state.pluginsSubTab === "store" && !state.pluginStoreData) {
          ensurePluginStoreLoaded(false);
        }
      });
    });

    document.querySelectorAll("[data-qam-plugin-subtab]").forEach((btn) => {
      btn.addEventListener("click", () => {
        state.qamPluginSubTab = btn.dataset.qamPluginSubtab || "enabled";
        state.activePluginId = null;
        state.focusIndex = 0;
        render();
        if (state.qamPluginSubTab === "store" && !state.pluginStoreData) {
          ensurePluginStoreLoaded(false);
        }
      });
    });

    document.getElementById("pluginStoreSearchInput")?.addEventListener("input", (e) => {
      state.pluginStoreSearch = e.target.value || "";
      render();
      const el = document.getElementById("pluginStoreSearchInput");
      if (el) { el.focus(); el.setSelectionRange(el.value.length, el.value.length); }
    });

    document.getElementById("btnRefreshPluginStore")?.addEventListener("click", () => ensurePluginStoreLoaded(true));

    document.getElementById("btnToggleCommunityIndex")?.addEventListener("click", async () => {
      const current = state.pluginStoreData?.communityIndexEnabled !== undefined
        ? !!state.pluginStoreData.communityIndexEnabled
        : !!state.snapshot?.settings?.enableCommunityPluginIndex;
      const next = !current;
      try {
        await rpc("setCommunityPluginIndex", { enabled: next });
        if (state.snapshot?.settings) {
          state.snapshot.settings.enableCommunityPluginIndex = next;
        }
        if (state.pluginStoreData) {
          state.pluginStoreData.communityIndexEnabled = next;
        }
        showToast(
          next
            ? "已开启社区第三方插件源检索（非官方，请自行核验风险）"
            : "已关闭社区第三方插件源，仅显示官方纯净商店与手动订阅源",
          next ? "warn" : "info"
        );
        await ensurePluginStoreLoaded(true);
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.getElementById("pluginAddSourceInput")?.addEventListener("input", (e) => {
      state.pluginCustomSourceDraft = e.target.value || "";
    });

    document.getElementById("btnAddPluginStoreUrl")?.addEventListener("click", async () => {
      const url = (document.getElementById("pluginAddSourceInput")?.value || state.pluginCustomSourceDraft || "").trim();
      if (!url) { showToast("请输入第三方 store.json 地址", "warn"); return; }
      try {
        await rpc("addPluginStoreUrl", { url });
        state.pluginCustomSourceDraft = "";
        showToast("已订阅第三方插件源，正在拉取目录...", "success");
        await ensurePluginStoreLoaded(true);
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.querySelectorAll("[data-remove-store-url]").forEach((btn) => {
      btn.addEventListener("click", async () => {
        const url = btn.dataset.removeStoreUrl;
        try {
          await rpc("removePluginStoreUrl", { url });
          showToast("已移除第三方商店源", "info");
          await ensurePluginStoreLoaded(true);
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });

    document.querySelectorAll("[data-store-install]").forEach((btn) => {
      btn.addEventListener("click", async () => {
        const url = btn.dataset.storeInstall;
        const sha256 = btn.dataset.storeSha || "";
        const name = btn.dataset.storeName || url;
        try {
          const res = await rpc("installPluginFromUrl", { url, sha256, name });
          showToast(res?.message || "插件安装完成", "success");
          await ensurePluginStoreLoaded(true);
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });

    document.getElementById("pluginDirectUrlInput")?.addEventListener("input", (e) => {
      state.pluginDirectUrlDraft = e.target.value || "";
    });
    document.getElementById("pluginDirectSha256Input")?.addEventListener("input", (e) => {
      state.pluginDirectSha256Draft = e.target.value || "";
    });

    document.getElementById("btnInstallPluginFromUrl")?.addEventListener("click", async () => {
      const url = (document.getElementById("pluginDirectUrlInput")?.value || state.pluginDirectUrlDraft || "").trim();
      if (!url) { showToast("请输入插件 .zip 链接或 GitHub owner/repo", "warn"); return; }
      try {
        const sha256 = (document.getElementById("pluginDirectSha256Input")?.value || "").trim();
        if (!/^[a-f0-9]{64}$/i.test(sha256)) {
          showToast("请输入发行方提供的 64 位 SHA-256 校验值", "warn");
          return;
        }
        const res = await rpc("installPluginFromUrl", { url, sha256, name: url });
        state.pluginDirectUrlDraft = "";
        state.pluginDirectSha256Draft = "";
        state.pluginsSubTab = "installed";
        showToast(res?.message || "插件安装完成", "success");
        render();
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.getElementById("btnQamOpenPluginCenter")?.addEventListener("click", () => {
      const subtab = state.qamPluginSubTab === "store" ? "store" : "installed";
      rpc("showConsole", { tab: "plugins", subtab });
    });

    document.querySelectorAll("[data-plugin-open]").forEach((btn) => {
      btn.addEventListener("click", () => {
        state.activePluginId = btn.dataset.pluginOpen || null;
        state.focusIndex = 0;
        render();
      });
    });

    document.querySelectorAll("[data-plugin-logs]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const pid = btn.dataset.pluginLogs;
        const p = (state.snapshot?.plugins || []).find((x) => x.id === pid);
        openPluginLogsModal(pid, p?.name || pid);
      });
    });

    document.querySelectorAll("[data-plugin-uninstall]").forEach((btn) => {
      btn.addEventListener("click", async () => {
        const pid = btn.dataset.pluginUninstall;
        try {
          await rpc("uninstallPlugin", { pluginId: pid, deleteData: false });
          if (state.activePluginId === pid) state.activePluginId = null;
          if (state.pluginStoreData?.items) {
            state.pluginStoreData.items = state.pluginStoreData.items.map((it) =>
              it.id === pid ? { ...it, isInstalled: false, hasUpdate: false } : it
            );
          }
          showToast(`已卸载插件 ${pid}（私有数据已保留在 plugin_data）`, "info");
          render();
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });

    document.querySelectorAll("[data-plugin-toggle]").forEach((btn) => {
      btn.addEventListener("click", async () => {
        const pid = btn.dataset.pluginToggle;
        const p = (state.snapshot?.plugins || []).find((x) => x.id === pid);
        if (!p || !p.isValid) return;
        if (!p.enabled && (!p.consentAccepted || (p.hasBackend && !p.backendConsentAccepted))) {
          openPluginConsentModal(p);
          return;
        }
        try {
          await rpc("setPluginEnabled", { pluginId: p.id, enabled: !p.enabled });
          showToast(!p.enabled ? `已启用插件：${p.name}` : `已停用插件：${p.name}`, "info");
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });

    (state.snapshot?.plugins || []).forEach((p) => {
      if (!p.isValid) return;
      document.getElementById(`swPlugin_${p.id}`)?.addEventListener("click", async () => {
        if (!p.enabled && (!p.consentAccepted || (p.hasBackend && !p.backendConsentAccepted))) {
          openPluginConsentModal(p);
          return;
        }
        try {
          await rpc("setPluginEnabled", { pluginId: p.id, enabled: !p.enabled });
          showToast(!p.enabled ? `已启用插件：${p.name}` : `已停用插件：${p.name}`, "info");
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });
  }

  // Strict sandboxed iframe <-> AllyDeck host bridge (only trusts the currently mounted activePluginFrame)
  window.addEventListener("message", async (event) => {
    const msg = event.data;
    if (!msg || !msg.__halodeckPlugin) return;

    const iframe = document.getElementById("activePluginFrame");
    if (!iframe || event.source !== iframe.contentWindow || !state.activePluginId) {
      return;
    }

    if (msg.action === "sdkLoaded") {
      pushThemeToActivePluginFrame(true);
      return;
    }

    if (msg.action === "toast") {
      showToast(msg.args?.message || "", msg.args?.kind || "info");
      return;
    }

    const pluginId = state.activePluginId;
    try {
      const result = await rpc("pluginHostApi", {
        pluginId,
        action: msg.action,
        args: msg.args || {}
      });
      if (msg.id && iframe.contentWindow) {
        iframe.contentWindow.postMessage({ __halodeckPluginReply: true, id: msg.id, ok: true, result }, "*");
      }
    } catch (err) {
      if (msg.id && iframe.contentWindow) {
        iframe.contentWindow.postMessage({
          __halodeckPluginReply: true,
          id: msg.id,
          ok: false,
          error: err?.message || String(err)
        }, "*");
      }
    }
  });

  function armKillGame() {
    if (state.killArmed) {
      state.killArmed = false;
      if (state.killArmTimer) clearTimeout(state.killArmTimer);
      state.killArmTimer = null;
      return true;
    }
    state.killArmed = true;
    if (state.killArmTimer) clearTimeout(state.killArmTimer);
    state.killArmTimer = setTimeout(() => {
      state.killArmed = false;
      state.killArmTimer = null;
      render();
    }, 3500);
    render();
    showToast("再次点击「确认关闭」将在 3.5 秒内结束当前游戏进程", "warn");
    return false;
  }

  const controlCoalescers = new Map();

  function scheduleCoalescedControl(key, rpcFactory, minIntervalMs = 45, immediate = false) {
    let entry = controlCoalescers.get(key);
    if (!entry) {
      entry = { inFlight: false, hasPending: false, pendingFactory: null, timer: null, lastSentAt: 0 };
      controlCoalescers.set(key, entry);
    }
    entry.pendingFactory = rpcFactory;
    entry.hasPending = true;
    if (entry.timer) {
      clearTimeout(entry.timer);
      entry.timer = null;
    }

    const pump = () => {
      if (entry.inFlight || !entry.hasPending) return;
      const elapsed = Date.now() - entry.lastSentAt;
      if (!immediate && elapsed < minIntervalMs) {
        entry.timer = setTimeout(() => {
          entry.timer = null;
          pump();
        }, minIntervalMs - elapsed);
        return;
      }
      const fn = entry.pendingFactory;
      entry.hasPending = false;
      entry.pendingFactory = null;
      entry.inFlight = true;
      entry.lastSentAt = Date.now();
      Promise.resolve()
        .then(() => fn())
        .catch((err) => {
          if (err?.message) showToast(err.message, "error");
        })
        .finally(() => {
          entry.inFlight = false;
          if (entry.hasPending) {
            immediate = false;
            pump();
          }
        });
    };

    pump();
  }

  function updateTdpUiImmediate(watts) {
    if (!isPowerControlEnabled()) return;
    const w = Math.max(8, Math.min(120, Math.round(Number(watts) || 40)));
    if (state.snapshot?.settings) {
      state.snapshot.settings.currentTdpWatts = w;
    }
    const rangeEl = document.getElementById("tdpRangeInput");
    if (rangeEl && document.activeElement !== rangeEl) rangeEl.value = String(w);
    const numEl = document.getElementById("tdpNumberInput");
    if (numEl && document.activeElement !== numEl) numEl.value = String(w);
    const heroVal = document.getElementById("bentoTdpHeroVal");
    if (heroVal) heroVal.textContent = String(w);
    const trackFill = document.getElementById("tdpTrackFill");
    if (trackFill) {
      const pct = Math.max(0, Math.min(100, ((w - 8) / (120 - 8)) * 100));
      trackFill.style.width = `${pct.toFixed(1)}%`;
    }

    const hw = state.snapshot?.systemControl?.hardwareService || {};
    const consoleBadge = document.getElementById("consoleTdpBadge");
    if (consoleBadge) {
      const isCockpit = state.snapshot?.settings?.uiLayout === "cockpit";
      consoleBadge.textContent = tr(isCockpit
        ? (hw.smuReady ? `目标 ${w}W` : `设定 ${w}W`)
        : resolveTdpSceneLabel(w));
    }
    const qamReadout = document.getElementById("qamTdpReadout");
    if (qamReadout) {
      qamReadout.textContent = `${w}W · ${tr(resolveTdpSceneLabel(w))}`;
    }
    const apuNow = state.snapshot?.systemControl?.apuPowerWatts;
    const qamStripApu = document.getElementById("qamStripApu");
    if (qamStripApu && apuNow != null) {
      qamStripApu.textContent = `${apuNow.toFixed(1)}W / ${w}W`;
    }
    const kpiApuSub = document.getElementById("kpiApuSub");
    if (kpiApuSub) {
      kpiApuSub.textContent = tr(`设定 ${w}W · ${state.snapshot?.systemControl?.adlAvailable ? "ADL2 采样" : "待命"}`);
    }
    const pmLine = document.getElementById("pmReadbackLine");
    if (pmLine && !state.snapshot?.settings?.unlockThreeStagePower) {
      pmLine.textContent = tr(`SMU 目标：SPL ${w}W · sPPT ${w}W · fPPT ${Math.min(140, w + 2)}W`);
    }
    document.querySelectorAll("[data-tdp-watt]").forEach((btn) => {
      btn.classList.toggle("active", Number(btn.dataset.tdpWatt) === w);
    });
  }

  function updateBrightnessUiImmediate(pct) {
    const p = Math.max(5, Math.min(100, Math.round(Number(pct) || 70)));
    if (state.snapshot?.systemControl) {
      state.snapshot.systemControl.brightnessPercent = p;
    }
    const fill = document.getElementById("brightFill");
    if (fill) fill.style.width = `${p}%`;
    const valEl = document.getElementById("brightVal");
    if (valEl) {
      const supported = state.snapshot?.systemControl?.brightnessSupported !== false;
      valEl.textContent = tr(supported ? `亮度 ${p}%` : "外接屏不支持");
    }
    const rangeEl = document.getElementById("brightRange");
    if (rangeEl && state.activeSliderDrag !== "bright") rangeEl.value = String(p);
  }

  function updateVolumeUiImmediate(pct, isMuted = false) {
    const p = Math.max(0, Math.min(100, Math.round(Number(pct) || 0)));
    if (state.snapshot?.systemControl) {
      state.snapshot.systemControl.volumePercent = p;
      state.snapshot.systemControl.isMuted = !!isMuted;
    }
    const fill = document.getElementById("volFill");
    if (fill) fill.style.width = `${isMuted ? 0 : p}%`;
    const valEl = document.getElementById("volVal");
    if (valEl) valEl.textContent = tr(isMuted ? "静音" : `${p}%`);
    const rangeEl = document.getElementById("volRange");
    if (rangeEl && state.activeSliderDrag !== "vol") rangeEl.value = String(p);
    const muteBtn = document.getElementById("btnToggleMute");
    if (muteBtn) {
      muteBtn.classList.toggle("active", !!isMuted);
      muteBtn.textContent = tr(isMuted ? "静音" : "🔊");
    }
  }

  function bindViewEvents() {
    const applySys = async (method, payload, okMsg = null) => {
      try {
        const updated = await rpc(method, payload);
        if (state.snapshot && updated) state.snapshot.systemControl = updated;
        render();
        if (okMsg) showToast(okMsg, "success");
      } catch (err) {
        showToast(err.message, "error");
      }
    };

    const setTdpWatts = (watts, showFeedback = false) => {
      const clamped = Math.max(8, Math.min(120, Math.round(watts)));
      updateTdpUiImmediate(clamped);
      scheduleCoalescedControl("tdp", async () => {
        const res = await rpc("setTdp", { watts: clamped });
        if (showFeedback) {
          showToast(res?.message || `目标 TDP 已设为 ${clamped}W`, res?.hardwareApplied ? "success" : "info");
        }
      }, 0, true);
    };

    // Handheld Open Power, 3-Stage PPT, Fan Direct % & Curves, Toolbox
    document.querySelectorAll("[data-tdp-watt]").forEach((el) => {
      el.addEventListener("click", () => {
        const watts = Number(el.dataset.tdpWatt);
        if (watts > 0) setTdpWatts(watts, true);
      });
    });

    document.getElementById("btnAddTdpPreset")?.addEventListener("click", async () => {
      const s = state.snapshot?.settings || {};
      const curW = s.currentTdpWatts || 40;
      const list = Array.isArray(s.customTdpPresets) ? [...s.customTdpPresets] : [15, 25, 35, 45, 60, 80, 100];
      if (!list.includes(curW)) list.push(curW);
      list.sort((a, b) => a - b);
      await rpc("savePowerConfig", { customTdpPresets: list });
      showToast(`已将 ${curW}W 添加到自定义档位组`, "success");
    });

    document.getElementById("btnDelTdpPreset")?.addEventListener("click", async () => {
      const s = state.snapshot?.settings || {};
      const curW = s.currentTdpWatts || 40;
      const list = (s.customTdpPresets || []).filter((w) => w !== curW);
      if (list.length > 0) {
        await rpc("savePowerConfig", { customTdpPresets: list });
        showToast(`已从档位组移除 ${curW}W`, "info");
      }
    });

    document.getElementById("btnOpenSettingsJson")?.addEventListener("click", async () => {
      try {
        const res = await rpc("openSettingsJson", {});
        showToast(res?.message || "已在记事本打开 settings.json", "info");
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.getElementById("btnReloadSettingsJson")?.addEventListener("click", async () => {
      try {
        const res = await rpc("reloadSettingsJson", {});
        showToast(res?.message || "已重载 settings.json", "success");
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    const tdpRange = document.getElementById("tdpRangeInput");
    const tdpNum = document.getElementById("tdpNumberInput");
    tdpRange?.addEventListener("input", () => {
      const val = Number(tdpRange.value);
      updateTdpUiImmediate(val);
      scheduleCoalescedControl("tdp", () => rpc("setTdp", { watts: val, silent: true }), 45);
    });
    tdpRange?.addEventListener("change", () => setTdpWatts(Number(tdpRange.value), false));
    tdpNum?.addEventListener("change", () => setTdpWatts(Number(tdpNum.value), true));

    document.getElementById("btnTdpDec")?.addEventListener("click", () => {
      setTdpWatts((state.snapshot?.settings?.currentTdpWatts || 40) - 1, false);
    });
    document.getElementById("btnTdpInc")?.addEventListener("click", () => {
      setTdpWatts((state.snapshot?.settings?.currentTdpWatts || 40) + 1, false);
    });

    const toggleFlatPowerLock = async () => {
      const s = state.snapshot?.settings || {};
      const next = !s.flatPowerLock;
      await rpc("savePowerConfig", { flatPowerLock: next, applyNow: true });
      showToast(next ? `已启用稳态功耗锁：SPL = sPPT = fPPT = ${s.currentTdpWatts || 40}W` : "已恢复默认平滑双段功耗", next ? "success" : "info");
    };
    document.getElementById("swFlatLock")?.addEventListener("click", toggleFlatPowerLock);
    document.getElementById("btnFlatLockQuick")?.addEventListener("click", toggleFlatPowerLock);

    document.getElementById("swUnlockThreeStage")?.addEventListener("click", async () => {
      const s = state.snapshot?.settings || {};
      const next = !s.unlockThreeStagePower;
      await rpc("savePowerConfig", { unlockThreeStagePower: next, applyNow: true });
      showToast(next ? "已解锁独立三段功耗 (SPL / sPPT / fPPT)" : "已恢复联动双段功耗", "info");
    });

    const slowRange = document.getElementById("slowPptRange");
    const fastRange = document.getElementById("fastPptRange");
    slowRange?.addEventListener("input", () => {
      const el = document.getElementById("slowPptVal");
      if (el) el.textContent = `${slowRange.value} W`;
    });
    slowRange?.addEventListener("change", () => rpc("savePowerConfig", { slowPptWatts: Number(slowRange.value), applyNow: true }));
    fastRange?.addEventListener("input", () => {
      const el = document.getElementById("fastPptVal");
      if (el) el.textContent = `${fastRange.value} W`;
    });
    fastRange?.addEventListener("change", () => rpc("savePowerConfig", { fastPptWatts: Number(fastRange.value), applyNow: true }));
    document.querySelectorAll("[data-stage-step]").forEach((el) => {
      el.addEventListener("click", async () => {
        const [kind, dStr] = el.dataset.stageStep.split(":");
        const delta = Number(dStr);
        const s = state.snapshot?.settings || {};
        if (kind === "slow") {
          const next = Math.max(8, Math.min(130, (s.slowPptWatts || 45) + delta));
          await rpc("savePowerConfig", { slowPptWatts: next, applyNow: true });
        } else {
          const next = Math.max(8, Math.min(140, (s.fastPptWatts || 50) + delta));
          await rpc("savePowerConfig", { fastPptWatts: next, applyNow: true });
        }
      });
    });

    document.getElementById("btnEditPowerLinkage")?.addEventListener("click", () => {
      navigateToSettings("system");
    });

    document.getElementById("swPowerLinkage")?.addEventListener("click", async () => {
      const s = state.snapshot?.settings || {};
      const nextEnabled = !s.powerLinkageEnabled;
      const batW = s.batteryTdpWatts || 25;
      const acW = s.acTdpWatts || 55;
      await rpc("setPowerLinkage", {
        enabled: nextEnabled,
        batteryWatts: batW,
        acWatts: acW
      });
      showToast(nextEnabled ? `已开启插拔电自动切（离电 ${batW}W / 插电 ${acW}W，点左侧文字可改档）` : "已关闭插拔电自动切换", "info");
    });

    const stepLinkage = async (isAc, delta) => {
      const s = state.snapshot?.settings || {};
      const bat = isAc ? (s.batteryTdpWatts || 25) : Math.max(8, Math.min(120, (s.batteryTdpWatts || 25) + delta));
      const ac = isAc ? Math.max(8, Math.min(120, (s.acTdpWatts || 55) + delta)) : (s.acTdpWatts || 55);
      await rpc("setPowerLinkage", { enabled: !!s.powerLinkageEnabled, batteryWatts: bat, acWatts: ac });
    };
    document.getElementById("btnBatTdpDec")?.addEventListener("click", () => stepLinkage(false, -1));
    document.getElementById("btnBatTdpInc")?.addEventListener("click", () => stepLinkage(false, 1));
    document.getElementById("btnAcTdpDec")?.addEventListener("click", () => stepLinkage(true, -1));
    document.getElementById("btnAcTdpInc")?.addEventListener("click", () => stepLinkage(true, 1));

    document.querySelectorAll("[data-fan-mode]").forEach((el) => {
      el.addEventListener("click", async () => {
        try {
          const mode = el.dataset.fanMode;
          const hw = state.snapshot?.systemControl?.hardwareService || {};
          if (isBiosAutoFanMode(hw) && mode !== "auto") {
            showToast("当前主板已安全保持 BIOS 自动温控，可在「设置 → 更新与诊断」复制诊断提交风扇适配", "info");
            return;
          }
          const s = state.snapshot?.settings || {};
          const res = await rpc("setFanMode", {
            mode,
            manualPercent: s.manualFanPercent || 55,
            curveId: s.activeFanCurveId || "linear_60"
          });
          showToast(res?.message || `风扇模式已切换为 ${formatFanModeLabel(mode)}`, res?.gpdConflict ? "warn" : (res?.hardwareApplied ? "success" : "info"));
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });

    const applyDirectFanPct = async (pct) => {
      const hw = state.snapshot?.systemControl?.hardwareService || {};
      if (isBiosAutoFanMode(hw)) {
        showToast("当前主板已安全保持 BIOS 自动温控，可在「设置 → 更新与诊断」复制诊断提交风扇适配", "info");
        return;
      }
      const clamped = Math.max(20, Math.min(100, Math.round(pct)));
      try {
        const res = await rpc("setFanMode", { mode: "manual", manualPercent: clamped });
        showToast(res?.message || `风扇直接百分比已设为 ${clamped}%`, res?.gpdConflict ? "warn" : (res?.hardwareApplied ? "success" : "info"));
      } catch (err) {
        showToast(err.message, "error");
      }
    };

    const fanRange = document.getElementById("fanManualRange");
    const beginFanDrag = () => {
      state.isDraggingRange = true;
      state.dragCooldownUntil = Date.now() + 900;
    };
    const endFanDrag = () => {
      state.isDraggingRange = false;
      state.dragCooldownUntil = Date.now() + 250;
      if (state.pendingSnapshot) {
        const nextSnap = state.pendingSnapshot;
        state.pendingSnapshot = null;
        applySnapshot(nextSnap);
      }
    };
    fanRange?.addEventListener("pointerdown", beginFanDrag);
    fanRange?.addEventListener("mousedown", beginFanDrag);
    fanRange?.addEventListener("touchstart", beginFanDrag, { passive: true });
    fanRange?.addEventListener("input", () => {
      state.isDraggingRange = true;
      state.dragCooldownUntil = Date.now() + 600;
      const val = document.getElementById("fanManualVal");
      if (val) val.textContent = `${fanRange.value}%`;
    });
    fanRange?.addEventListener("change", async () => {
      const targetVal = Number(fanRange.value);
      state.isDraggingRange = false;
      state.dragCooldownUntil = Date.now() + 250;
      await applyDirectFanPct(targetVal);
    });
    fanRange?.addEventListener("pointerup", endFanDrag);
    fanRange?.addEventListener("touchend", endFanDrag);
    document.getElementById("btnFanPctDec")?.addEventListener("click", () => applyDirectFanPct((state.snapshot?.settings?.manualFanPercent || 55) - 5));
    document.getElementById("btnFanPctInc")?.addEventListener("click", () => applyDirectFanPct((state.snapshot?.settings?.manualFanPercent || 55) + 5));
    document.querySelectorAll("[data-fan-quick-pct]").forEach((el) => {
      el.addEventListener("click", () => applyDirectFanPct(Number(el.dataset.fanQuickPct)));
    });

    document.querySelectorAll("[data-select-fan-curve]").forEach((el) => {
      el.addEventListener("click", async () => {
        try {
          const curveId = el.dataset.selectFanCurve;
          const res = await rpc("setFanMode", { mode: "curve", curveId });
          showToast(res?.message || "已应用所选风扇温度曲线", res?.hardwareApplied ? "success" : "info");
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });

    document.getElementById("btnAddFanCurve")?.addEventListener("click", async () => {
      const s = state.snapshot?.settings || {};
      const curves = (s.fanCurves && s.fanCurves.length ? s.fanCurves : getDefaultFanCurves()).map((c) => ({
        ...c,
        points: (c.points || []).map((p) => ({ ...p }))
      }));
      const base = getActiveFanCurve(s);
      const newId = `custom_${Date.now().toString(36).slice(-4)}`;
      const nextCurve = {
        id: newId,
        name: `自定义曲线 ${curves.length + 1}`,
        points: (base.points || []).map((p) => ({ ...p }))
      };
      curves.push(nextCurve);
      await rpc("saveFanCurves", { curves, activeCurveId: newId, activate: true });
      showToast(`已新建并启用「${nextCurve.name}」`, "success");
    });

    document.getElementById("btnDelFanCurve")?.addEventListener("click", async () => {
      const s = state.snapshot?.settings || {};
      const curves = (s.fanCurves || []).filter((c) => c.id !== s.activeFanCurveId);
      if (curves.length === 0) return;
      await rpc("saveFanCurves", { curves, activeCurveId: curves[0].id, activate: s.fanMode === "curve" });
      showToast("已删除当前风扇曲线", "info");
    });

    document.querySelectorAll("[data-curve-node-adj]").forEach((el) => {
      el.addEventListener("click", async () => {
        const [idxStr, field, deltaStr] = el.dataset.curveNodeAdj.split(":");
        const idx = Number(idxStr);
        const delta = Number(deltaStr);
        const s = state.snapshot?.settings || {};
        const curves = (s.fanCurves && s.fanCurves.length ? s.fanCurves : getDefaultFanCurves()).map((c) => ({
          ...c,
          points: (c.points || []).map((p) => ({ ...p }))
        }));
        const cur = curves.find((c) => c.id === s.activeFanCurveId) || curves[0];
        if (!cur || !cur.points[idx]) return;
        if (field === "tempC") {
          cur.points[idx].tempC = Math.max(25, Math.min(95, cur.points[idx].tempC + delta));
        } else {
          cur.points[idx].fanPercent = Math.max(20, Math.min(100, cur.points[idx].fanPercent + delta));
        }
        cur.points.sort((a, b) => a.tempC - b.tempC);
        await rpc("saveFanCurves", { curves, activeCurveId: cur.id, activate: false });
      });
    });

    document.getElementById("btnTogglePowerAdv")?.addEventListener("click", () => {
      state.powerAdvancedOpen = !state.powerAdvancedOpen;
      render();
    });
    document.getElementById("btnToggleCurveNodes")?.addEventListener("click", () => {
      state.fanNodesOpen = !state.fanNodesOpen;
      render();
    });
    document.getElementById("btnToggleCpuAdv")?.addEventListener("click", () => {
      state.cpuAdvancedOpen = !state.cpuAdvancedOpen;
      render();
    });

    document.querySelectorAll("[data-ui-layout]").forEach((el) => {
      el.addEventListener("click", async () => {
        const layoutId = el.dataset.uiLayout === "cockpit" ? "cockpit" : "bento";
        syncLayoutDom(layoutId);
        if (state.snapshot?.settings) state.snapshot.settings.uiLayout = layoutId;
        render();
        await rpc("setUiLayout", { layout: layoutId });
        const meta = UI_LAYOUTS.find((l) => l.id === layoutId);
        showToast(`已切换布局风格：${meta?.label || layoutId}`, "info");
      });
    });

    document.querySelectorAll("[data-ui-theme]").forEach((el) => {
      el.addEventListener("click", async () => {
        const themeId = el.dataset.uiTheme || "aurora";
        syncThemeDom(themeId);
        if (state.snapshot?.settings) state.snapshot.settings.uiTheme = themeId;
        render();
        await rpc("setUiTheme", { theme: themeId });
        const meta = UI_THEMES.find((t) => t.id === themeId);
        showToast(`已切换界面皮肤：${meta?.label || themeId}`, "info");
      });
    });

    document.querySelectorAll("[data-ui-lang]").forEach((el) => {
      el.addEventListener("click", async () => {
        const nextPref = window.HD_I18N
          ? window.HD_I18N.normalizePref(el.dataset.uiLang || "auto")
          : (el.dataset.uiLang || "auto");
        if (state.snapshot?.settings) {
          state.snapshot.settings.uiLanguage = nextPref;
        }
        const effective = syncLanguageDom(nextPref, state.snapshot?.systemLanguage);
        render();
        pushThemeToActivePluginFrame(true);
        try {
          if (state.snapshot?.settings) {
            await rpc("saveSettings", { ...state.snapshot.settings, uiLanguage: nextPref });
          } else {
            await rpc("setUiLanguage", { language: nextPref });
          }
        } catch (err) {
          showToast(err.message || "操作失败", "error");
          return;
        }
        const toastMsg = nextPref === "auto"
          ? (effective === "en-US" ? "Language: System Default (English)" : "已切换界面语言：跟随系统 (简体中文)")
          : (nextPref === "en-US" ? "Interface language set to English" : "已切换界面语言：简体中文");
        showToast(toastMsg, "info");
      });
    });

    const installHwSvcHandler = async () => {
      try {
        showToast("正在请求一次性管理员授权并检查 PawnIO 驱动...");
        const res = await rpc("installHardwareService", {});
        showToast(res?.message || "底层硬件服务已启用", res?.ok === false ? "warn" : "success");
      } catch (err) {
        showToast(err.message, "error");
      }
    };
    document.getElementById("btnInstallHwSvc")?.addEventListener("click", installHwSvcHandler);
    document.getElementById("btnRetryPawnIoSvc")?.addEventListener("click", installHwSvcHandler);
    document.getElementById("btnOpenPawnIo")?.addEventListener("click", async () => {
      try {
        await rpc("openPawnIoDownload", {});
        showToast("已打开官方 PawnIO 驱动下载页，安装后重启电脑即可直控功耗", "info");
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.getElementById("btnToggleGpdSvc")?.addEventListener("click", async () => {
      try {
        const running = !!state.snapshot?.systemControl?.hardwareService?.gpdServiceRunning;
        const res = await rpc("toggleGpdService", { paused: running });
        showToast(res?.message || "已完成服务切换", "success");
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.querySelectorAll("[data-cpu-max-mhz]").forEach((el) => {
      el.addEventListener("click", async () => {
        const mhz = Number(el.dataset.cpuMaxMhz);
        await applySys("setCpuMaxFreq", { mhz }, mhz === 0 ? "CPU 频率上限已恢复不限" : `CPU 最大频率已限为 ${(mhz / 1000).toFixed(1)} GHz`);
      });
    });

    const patchSteadyEco = async (patch, showFeedback = true) => {
      try {
        const res = await rpc("setSteadyEco", patch);
        if (showFeedback && res?.message) {
          showToast(res.message, res.steadyEcoActive ? "success" : "info");
        }
      } catch (err) {
        showToast(err.message, "error");
      }
    };

    document.querySelectorAll("[data-steady-mode]").forEach((el) => {
      el.addEventListener("click", () => {
        patchSteadyEco({ mode: el.dataset.steadyMode }, true);
      });
    });

    document.querySelectorAll("[data-steady-epp]").forEach((el) => {
      el.addEventListener("click", () => {
        const epp = Number(el.dataset.steadyEpp);
        patchSteadyEco({ cpuEpp: epp }, false);
        showToast(`稳帧净空 EPP 能效偏置已设为 ${epp}`, "info");
      });
    });

    document.getElementById("swSteadyCpu")?.addEventListener("click", () => {
      const s = state.snapshot?.settings || {};
      patchSteadyEco({ cpuEnabled: !(s.steadyEcoCpuEnabled !== false) }, false);
    });
    document.getElementById("swSteadyBg")?.addEventListener("click", () => {
      const s = state.snapshot?.settings || {};
      patchSteadyEco({ backgroundEnabled: !(s.steadyEcoBackgroundEnabled !== false) }, false);
    });
    document.getElementById("swSteadyPer")?.addEventListener("click", () => {
      const s = state.snapshot?.settings || {};
      patchSteadyEco({ peripheralEnabled: !(s.steadyEcoPeripheralEnabled !== false) }, false);
    });

    document.querySelectorAll("[data-steady-sub]").forEach((el) => {
      el.addEventListener("click", () => {
        const key = el.dataset.steadySub;
        const s = state.snapshot?.settings || {};
        if (key === "cpuEnabled") {
          patchSteadyEco({ cpuEnabled: !(s.steadyEcoCpuEnabled !== false) }, false);
        } else if (key === "backgroundEnabled") {
          patchSteadyEco({ backgroundEnabled: !(s.steadyEcoBackgroundEnabled !== false) }, false);
        } else if (key === "peripheralEnabled") {
          patchSteadyEco({ peripheralEnabled: !(s.steadyEcoPeripheralEnabled !== false) }, false);
        }
      });
    });

    document.getElementById("btnToggleOfflineWifi")?.addEventListener("click", async () => {
      try {
        const res = await rpc("toggleOfflineWifi", {});
        showToast(res?.message || "已切换离线 Wi-Fi 状态", res?.wifiRadioOff ? "success" : "info");
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.querySelectorAll("[data-toolbox]").forEach((el) => {
      el.addEventListener("click", async () => {
        try {
          const res = await rpc("runToolboxAction", { action: el.dataset.toolbox, fromQam: IS_QAM });
          showToast(res?.message || "操作完成", "info");
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });

    document.querySelectorAll("[data-custom-app]").forEach((el) => {
      el.addEventListener("click", async () => {
        const id = el.dataset.customApp;
        if (!id) return;
        try {
          const res = await rpc("launchCustomAction", { id, fromQam: IS_QAM });
          showToast(res?.message || "已启动自定义程序", "success");
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });

    document.querySelectorAll("[data-open-custom-apps]").forEach((el) => {
      el.addEventListener("click", () => {
        openCustomActionsModal();
      });
    });

    document.querySelectorAll("[data-rtss-limit]").forEach((el) => {
      el.addEventListener("click", async () => {
        const limit = Number(el.dataset.rtssLimit || 0);
        const sysNow = state.snapshot?.systemControl || {};
        if (limit > 0 && sysNow.rtssInstalled && !sysNow.rtssRunning) {
          showToast("正在自动启动 RTSS 并应用全局锁帧...", "info");
        }
        try {
          const res = await rpc("setRtssFpsLimit", { limit, allowInstall: false });
          showToast(
            res?.message || (limit > 0 ? `已开启 RTSS 全局锁帧：${limit} FPS` : "已关闭 RTSS 全局锁帧"),
            res?.ok ? "success" : "warn"
          );
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });

    document.querySelectorAll("[data-rtss-custom]").forEach((el) => {
      el.addEventListener("click", () => {
        openCustomRtssModal();
      });
    });

    document.querySelectorAll("[data-rtss-install]").forEach((el) => {
      el.addEventListener("click", async () => {
        const sysNow = state.snapshot?.systemControl || {};
        showToast(sysNow.rtssInstalled
          ? "正在启动本机 RTSS..."
          : "正在通过 winget 自动安装并启动 RTSS（请留意系统授权弹窗）...", "info");
        try {
          const res = await rpc("ensureRtssReady", {});
          showToast(res?.message || (res?.rtssRunning ? "RTSS 已启动就绪" : "RTSS 暂未就绪"), res?.rtssRunning ? "success" : "warn");
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });

    document.querySelectorAll("[data-resume-pid]").forEach((el) => {
      el.addEventListener("click", async () => {
        try {
          const res = await rpc("runToolboxAction", { action: "toggle_fridge", pid: Number(el.dataset.resumePid) });
          showToast(res?.message || "已唤醒挂起游戏", "success");
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });

    document.getElementById("btnKillGame")?.addEventListener("click", async () => {
      if (!armKillGame()) return;
      try {
        const res = await rpc("runToolboxAction", { action: "kill_game" });
        showToast(res?.message || "已强关游戏", "success");
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    const toggleMouseMode = async () => {
      const enabled = !state.snapshot?.settings?.gamepadMouseModeEnabled;
      await rpc("setGamepadMouseMode", { enabled });
      showToast(enabled ? "已开启手柄桌面鼠标模式" : "已关闭手柄桌面鼠标模式", enabled ? "success" : "info");
    };
    document.getElementById("btnToolboxMouse")?.addEventListener("click", toggleMouseMode);
    document.getElementById("swMouseMode")?.addEventListener("click", toggleMouseMode);

    // Per-game performance profile (adjusting Watts or Hz automatically enables & persists the profile)
    const resolveGamePerfTarget = () => (IS_QAM || state.tab === "handheld") ? getRunningGame() : getActiveGame();
    const saveGamePerf = async (patch) => {
      const active = resolveGamePerfTarget();
      if (!active) return;
      const curMap = state.snapshot?.settings?.perGameProfiles || {};
      const existing = curMap[active.id] || {
        gameId: active.id,
        gameName: active.title,
        enabled: false,
        tdpWatts: state.snapshot?.settings?.currentTdpWatts || 25,
        refreshRateHz: 0,
        cpuMaxFreqMhz: 0,
        gyroModeOverride: "",
        gyroSensitivityScale: 1.0
      };
      await rpc("saveGamePerfProfile", { ...existing, ...patch, gameId: active.id, gameName: active.title });
    };
    document.getElementById("swGamePerfEnabled")?.addEventListener("click", () => {
      const active = resolveGamePerfTarget();
      const cur = state.snapshot?.settings?.perGameProfiles?.[active?.id]?.enabled;
      saveGamePerf({ enabled: !cur });
    });
    document.getElementById("btnGamePerfTdpDec")?.addEventListener("click", () => {
      const active = resolveGamePerfTarget();
      const curW = state.snapshot?.settings?.perGameProfiles?.[active?.id]?.tdpWatts || state.snapshot?.settings?.currentTdpWatts || 40;
      saveGamePerf({ enabled: true, tdpWatts: Math.max(8, curW - 1) });
    });
    document.getElementById("btnGamePerfTdpInc")?.addEventListener("click", () => {
      const active = resolveGamePerfTarget();
      const curW = state.snapshot?.settings?.perGameProfiles?.[active?.id]?.tdpWatts || state.snapshot?.settings?.currentTdpWatts || 40;
      saveGamePerf({ enabled: true, tdpWatts: Math.min(120, curW + 1) });
    });
    document.querySelectorAll("[data-game-perf-hz]").forEach((el) => {
      el.addEventListener("click", () => saveGamePerf({ enabled: true, refreshRateHz: Number(el.dataset.gamePerfHz) }));
    });
    document.querySelectorAll("[data-game-perf-gyro]").forEach((el) => {
      el.addEventListener("click", () => saveGamePerf({ enabled: true, gyroModeOverride: el.dataset.gamePerfGyro || "" }));
    });
    document.getElementById("btnHomeGoOpti")?.addEventListener("click", () => {
      state.tab = "opti";
      state.optiSubTab = "tune";
      state.focusIndex = 0;
      render();
    });
    document.getElementById("btnHomeGoLibrary")?.addEventListener("click", () => {
      state.tab = "opti";
      state.optiSubTab = "library";
      state.focusIndex = 0;
      render();
    });
    document.getElementById("btnHomeScanGames")?.addEventListener("click", async () => {
      showToast("正在扫描 Steam 与本地游戏库...");
      await rpc("scanGames");
      showToast("游戏库扫描完成", "success");
    });
    document.querySelectorAll("[data-ql-launch]").forEach((el) => {
      el.addEventListener("click", async () => {
        const gameId = el.dataset.qlLaunch;
        const g = (state.snapshot?.games || []).find((x) => x.id === gameId);
        if (!gameId) return;
        try {
          await rpc("launchGame", { gameId });
          showToast(`正在启动 ${g?.title || "游戏"}`, "info");
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });

    // Monitor & OSD events
    document.getElementById("btnCycleOsdPos")?.addEventListener("click", async () => {
      const order = ["top-left", "top-center", "top-right"];
      const cur = state.snapshot?.settings?.overlayPosition || "top-center";
      const next = order[(order.indexOf(cur) + 1) % order.length];
      await rpc("setOverlayHud", { position: next });
    });
    document.querySelectorAll("[data-osd-level]").forEach((el) => {
      el.addEventListener("click", async () => {
        await rpc("setOverlayHud", { level: Number(el.dataset.osdLevel) });
      });
    });
    document.querySelectorAll("[data-osd-pos]").forEach((el) => {
      el.addEventListener("click", async () => {
        await rpc("setOverlayHud", { position: el.dataset.osdPos });
      });
    });
    document.querySelectorAll("[data-osd-opacity]").forEach((el) => {
      el.addEventListener("click", async () => {
        await rpc("setOverlayHud", { opacity: Number(el.dataset.osdOpacity) });
      });
    });
    document.querySelectorAll("[data-osd-renderer]").forEach((el) => {
      el.addEventListener("click", async () => {
        const mode = el.dataset.osdRenderer;
        const sysNow = state.snapshot?.systemControl || {};
        if (mode !== "native" && !sysNow.rtssRunning) {
          showToast(sysNow.rtssInstalled
            ? "检测到已安装 RTSS，正在自动启动并接入共享内存..."
            : "未检测到 RTSS，正在自动下载安装并启动（请留意系统授权弹窗）...", "info");
        }
        try {
          const res = await rpc("setOverlayHud", { renderer: mode, autoPrepareRtss: true });
          if (mode === "native") {
            showToast("OSD 已切换为原生悬浮窗模式", "info");
          } else if (res?.rtssRunning) {
            const prefix = mode === "auto_rtss"
              ? "智能回退已就绪（独占全屏自动切 RTSS）"
              : "RTSS 共享内存穿透已启用";
            showToast(res?.launched || res?.installedNow ? `${res.message}` : prefix, "success");
          } else {
            showToast(res?.message || "未检测到 RTSS 运行，暂以原生悬浮窗兜底", "warn");
          }
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });
    document.getElementById("btnEnsureRtss")?.addEventListener("click", async () => {
      const sysNow = state.snapshot?.systemControl || {};
      showToast(sysNow.rtssInstalled
        ? "正在启动本机 RTSS..."
        : "正在通过 winget 自动安装并启动 RTSS（请留意系统授权弹窗）...", "info");
      try {
        const res = await rpc("ensureRtssReady", {});
        showToast(res?.message || (res?.rtssRunning ? "RTSS 已启动就绪" : "RTSS 暂未就绪"), res?.rtssRunning ? "success" : "warn");
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    // Controls & GPD V2 events
    document.getElementById("btnReadGpd")?.addEventListener("click", async () => {
      try {
        const res = await rpc("getGpdController", { forceRefresh: true });
        if (state.snapshot && res) {
          state.snapshot.gpdController = res;
          syncGpdDraft(res);
          state.gpdLoaded = true;
        }
        showToast(res?.statusMessage || "已刷新 GPD 手柄配置", res?.connected ? "success" : "warn");
        render();
      } catch (err) {
        showToast(err.message, "error");
      }
    });
    document.getElementById("btnPickL4")?.addEventListener("click", () => openBackKeyPickerModal("l4"));
    document.getElementById("btnPickR4")?.addEventListener("click", () => openBackKeyPickerModal("r4"));
    document.getElementById("btnToggleControlsAdv")?.addEventListener("click", () => {
      state.controlsAdvancedOpen = !state.controlsAdvancedOpen;
      render();
    });
    document.querySelectorAll("[data-gpd-rumble]").forEach((el) => {
      el.addEventListener("click", () => {
        state.gpdDraft.rumble = Number(el.dataset.gpdRumble);
        render();
      });
    });
    document.getElementById("btnGpdLdzDec")?.addEventListener("click", () => {
      state.gpdDraft.leftDeadzone = Math.max(-10, state.gpdDraft.leftDeadzone - 1);
      render();
    });
    document.getElementById("btnGpdLdzInc")?.addEventListener("click", () => {
      state.gpdDraft.leftDeadzone = Math.min(10, state.gpdDraft.leftDeadzone + 1);
      render();
    });
    document.getElementById("btnGpdRdzDec")?.addEventListener("click", () => {
      state.gpdDraft.rightDeadzone = Math.max(-10, state.gpdDraft.rightDeadzone - 1);
      render();
    });
    document.getElementById("btnGpdRdzInc")?.addEventListener("click", () => {
      state.gpdDraft.rightDeadzone = Math.min(10, state.gpdDraft.rightDeadzone + 1);
      render();
    });
    document.getElementById("swInterceptOsk")?.addEventListener("click", async () => {
      const s = state.snapshot?.settings;
      if (!s) return;
      const next = !(s.interceptPhysicalOskButton !== false);
      await rpc("saveSettings", { ...s, interceptPhysicalOskButton: next });
      showToast(next ? "已开启机身键盘键 (Ctrl+Win+O) 接管" : "已恢复系统默认键盘键响应", "info");
    });
    document.getElementById("swMuteGameGamepad")?.addEventListener("click", async () => {
      const s = state.snapshot?.settings;
      if (!s) return;
      const next = !s.muteGameGamepadInOverlay;
      await rpc("saveSettings", { ...s, muteGameGamepadInOverlay: next });
      showToast(next ? "已开启侧栏期间屏蔽游戏后台手柄输入" : "已关闭游戏后台手柄屏蔽（更兼容《剑星》等游戏）", "info");
    });
    const togglePhysicalMenuQam = async () => {
      const s = state.snapshot?.settings;
      if (!s) return;
      const curOn = s.interceptPhysicalMenuButton !== false;
      const next = !curOn;
      await rpc("saveSettings", { ...s, interceptPhysicalMenuButton: next });
      showToast(next ? "已开启机身切换鼠标键短按呼出快捷侧栏" : "已关闭机身切换鼠标键呼出侧栏", "info");
    };
    document.getElementById("swPhysicalMenuQam")?.addEventListener("click", togglePhysicalMenuQam);
    document.getElementById("swInterceptMenuBtn")?.addEventListener("click", togglePhysicalMenuQam);
    document.getElementById("swInterceptGuideBtn")?.addEventListener("click", async () => {
      const s = state.snapshot?.settings;
      if (!s) return;
      const next = !s.interceptGuideMenuButton;
      await rpc("saveSettings", { ...s, interceptGuideMenuButton: next });
      showToast(next ? "已开启手柄 Menu / Guide 键短按呼出侧栏" : "已关闭手柄 Menu / Guide 键接管", "info");
    });

    // Built-in IMU Gyroscope events (Console + QAM Tab 4)
    const commitGyroPatch = async (patch, deferSave = false, toastMsg = null) => {
      if (!state.snapshot) state.snapshot = {};
      if (!state.snapshot.settings) state.snapshot.settings = {};
      const nextGyro = { ...getGyroSettings(), ...patch };
      state.snapshot.settings.gyro = nextGyro;
      try {
        const res = await rpc("updateGyroSettings", { ...patch, deferSave });
        if (res?.gyro && state.snapshot?.settings) state.snapshot.settings.gyro = res.gyro;
        if (res?.gyroStatus && state.snapshot) state.snapshot.gyroStatus = res.gyroStatus;
        if (toastMsg) showToast(toastMsg, "info");
        if (!deferSave && !state.isDraggingRange) render();
      } catch (err) {
        showToast(err.message || "保存陀螺仪设置失败", "error");
      }
    };
    const scheduleGyroSliderPatch = (patch) => {
      if (state.gyroSaveTimer) clearTimeout(state.gyroSaveTimer);
      state.gyroSaveTimer = setTimeout(() => {
        state.gyroSaveTimer = null;
        commitGyroPatch(patch, true);
      }, 45);
    };
    const updateGyroRangeCssPct = (el) => {
      if (!el) return;
      const min = Number(el.min) || 0;
      const max = Number(el.max) || 100;
      const val = Number(el.value) || 0;
      const pct = max > min ? ((val - min) / (max - min)) * 100 : 0;
      el.style.setProperty("--pct", `${Math.max(0, Math.min(100, pct)).toFixed(1)}%`);
    };

    const toggleGyroMouse = async () => {
      const cur = getGyroSettings();
      const nextMouse = !cur.mouseEnabled;
      const mode = composeGyroMode(nextMouse, cur.dsuEnabled);
      await commitGyroPatch({ mouseEnabled: nextMouse, mode }, false, nextMouse ? "已开启体感模拟鼠标" : "已关闭体感模拟鼠标");
      syncGyroLivePolling();
    };
    const toggleGyroDsu = async () => {
      const cur = getGyroSettings();
      const nextDsu = !cur.dsuEnabled;
      const mode = composeGyroMode(cur.mouseEnabled, nextDsu);
      await commitGyroPatch({ dsuEnabled: nextDsu, mode }, false, nextDsu ? `已开启模拟器 DSU 服务 (UDP ${cur.dsuPort})` : "已关闭模拟器 DSU 服务");
      syncGyroLivePolling();
    };
    document.getElementById("swGyroMouse")?.addEventListener("click", toggleGyroMouse);
    document.getElementById("swQamGyroMouse")?.addEventListener("click", toggleGyroMouse);
    document.getElementById("swGyroDsu")?.addEventListener("click", toggleGyroDsu);
    document.getElementById("swQamGyroDsu")?.addEventListener("click", toggleGyroDsu);

    document.querySelectorAll("[data-gyro-behavior]").forEach((el) => {
      el.addEventListener("click", () => commitGyroPatch({ triggerBehavior: el.dataset.gyroBehavior || "hold" }, false));
    });
    document.getElementById("btnQamCycleGyroBehavior")?.addEventListener("click", () => {
      const order = ["hold", "hold_pause", "toggle"];
      const cur = getGyroSettings().triggerBehavior;
      const next = order[(order.indexOf(cur) + 1) % order.length];
      commitGyroPatch({ triggerBehavior: next }, false, `触发方式已切换为：${formatGyroBehaviorLabel(next)}`);
    });
    document.getElementById("btnRecordGyroTrigger")?.addEventListener("click", async () => {
      if (state.gyroRecordingTrigger) {
        state.gyroRecordingTrigger = false;
        await rpc("cancelRecordGyroTrigger").catch(() => {});
        render();
        showToast("已取消体感触发键录制", "info");
        return;
      }
      state.gyroRecordingTrigger = true;
      render();
      showToast("请按下任意手柄按键、L4/R4 或键盘按键作为体感触发键（按 Esc 取消）", "info");
      try {
        await rpc("beginRecordGyroTrigger");
      } catch (err) {
        state.gyroRecordingTrigger = false;
        render();
        showToast(err.message || "无法启动按键录制", "error");
      }
    });
    document.getElementById("btnResetGyroTrigger")?.addEventListener("click", () => {
      commitGyroPatch({ activation: "lt" }, false, "已恢复默认触发键 LT");
    });
    document.querySelectorAll("[data-gyro-act]").forEach((el) => {
      el.addEventListener("click", () => commitGyroPatch({ activation: el.dataset.gyroAct || "lt" }, false));
    });
    document.querySelectorAll("[data-gyro-axis]").forEach((el) => {
      el.addEventListener("click", () => commitGyroPatch({ horizontalAxis: el.dataset.gyroAxis || "yaw" }, false));
    });
    document.getElementById("btnGyroInvertX")?.addEventListener("click", () => {
      commitGyroPatch({ invertX: !getGyroSettings().invertX }, false);
    });
    document.getElementById("btnGyroInvertY")?.addEventListener("click", () => {
      commitGyroPatch({ invertY: !getGyroSettings().invertY }, false);
    });
    document.getElementById("btnGyroSwapXY")?.addEventListener("click", () => {
      commitGyroPatch({ swapXY: !getGyroSettings().swapXY }, false);
    });

    const wireGyroRange = (id, computePatch, updateLabel) => {
      const el = document.getElementById(id);
      if (!el) return;
      const begin = () => {
        state.isDraggingRange = true;
        state.activeSliderDrag = id;
        state.dragCooldownUntil = Date.now() + 900;
      };
      el.addEventListener("pointerdown", begin);
      el.addEventListener("mousedown", begin);
      el.addEventListener("touchstart", begin, { passive: true });
      el.addEventListener("input", () => {
        state.isDraggingRange = true;
        state.activeSliderDrag = id;
        state.dragCooldownUntil = Date.now() + 600;
        const patch = computePatch(Number(el.value));
        updateGyroRangeCssPct(el);
        updateLabel(Number(el.value), patch);
        if (state.snapshot?.settings) {
          state.snapshot.settings.gyro = { ...getGyroSettings(), ...patch };
        }
        scheduleGyroSliderPatch(patch);
      });
      el.addEventListener("change", async () => {
        if (state.gyroSaveTimer) {
          clearTimeout(state.gyroSaveTimer);
          state.gyroSaveTimer = null;
        }
        const patch = computePatch(Number(el.value));
        updateGyroRangeCssPct(el);
        updateLabel(Number(el.value), patch);
        state.isDraggingRange = false;
        state.activeSliderDrag = null;
        state.dragCooldownUntil = Date.now() + 260;
        await commitGyroPatch(patch, false);
      });
    };

    wireGyroRange(
      "gyroSensRange",
      (v) => {
        const cur = getGyroSettings();
        const ratio = cur.sensitivityY / Math.max(0.1, cur.sensitivityX);
        const sx = Math.max(0.2, Math.min(3.5, Math.round(v * 20) / 20));
        const sy = Math.max(0.1, Math.min(5.0, Math.round(sx * ratio * 100) / 100));
        return { sensitivityX: sx, sensitivityY: sy };
      },
      (v) => {
        const valEl = document.getElementById("gyroSensVal");
        if (valEl) valEl.textContent = `${v.toFixed(2)}×`;
      }
    );
    wireGyroRange(
      "gyroRatioRange",
      (v) => {
        const cur = getGyroSettings();
        const ratio = Math.max(0.4, Math.min(1.6, v));
        const sy = Math.max(0.1, Math.min(5.0, Math.round(cur.sensitivityX * ratio * 100) / 100));
        return { sensitivityY: sy };
      },
      (v) => {
        const valEl = document.getElementById("gyroRatioVal");
        if (valEl) valEl.textContent = `${Math.round(v * 100)}%`;
      }
    );
    wireGyroRange(
      "gyroSmoothRange",
      (v) => ({ smoothing: Math.max(0, Math.min(0.85, Math.round(v * 20) / 20)) }),
      (v) => {
        const valEl = document.getElementById("gyroSmoothVal");
        if (valEl) valEl.textContent = `${Math.round(v * 100)}%`;
      }
    );
    wireGyroRange(
      "gyroDeadzoneRange",
      (v) => ({ deadzoneDegPerSec: Math.max(0, Math.min(5.0, Math.round(v * 10) / 10)) }),
      (v) => {
        const valEl = document.getElementById("gyroDeadzoneVal");
        if (valEl) valEl.textContent = `${v.toFixed(1)} °/s`;
      }
    );

    const applyGyroDsuPort = async () => {
      const input = document.getElementById("gyroDsuPortInput");
      if (!input) return;
      const port = Math.max(1024, Math.min(65535, Math.round(Number(input.value) || 26760)));
      input.value = String(port);
      await commitGyroPatch({ dsuPort: port }, false, `Cemuhook DSU 端口已设为 UDP ${port}`);
    };
    document.getElementById("btnGyroDsuApply")?.addEventListener("click", applyGyroDsuPort);
    document.getElementById("gyroDsuPortInput")?.addEventListener("keydown", (e) => {
      if (e.key === "Enter") applyGyroDsuPort();
    });

    document.getElementById("btnGyroCalibrate")?.addEventListener("click", async () => {
      if (state.gyroCalibrating) return;
      state.gyroCalibrating = true;
      render();
      showToast("请将掌机平放桌面保持静止 2 秒，正在采集零漂基准...", "info");
      try {
        const res = await rpc("calibrateGyro");
        if (res?.gyroStatus && state.snapshot) state.snapshot.gyroStatus = res.gyroStatus;
        showToast(res?.message || "陀螺仪零漂校准完成", "success");
      } catch (err) {
        showToast(err.message || "零漂校准失败", "error");
      } finally {
        state.gyroCalibrating = false;
        render();
      }
    });
    document.getElementById("btnMenuKeyDiag")?.addEventListener("click", async () => {
      if (state.menuKeyDiagRunning) return;
      state.menuKeyDiagRunning = true;
      state.menuKeyDiagSecLeft = 5;
      state.menuKeyDiagReport = null;
      render();
      showToast("开始 5 秒抓包：请立即短按一次机身切换鼠标键", "info");
      const timer = setInterval(() => {
        if (!state.menuKeyDiagRunning) {
          clearInterval(timer);
          return;
        }
        state.menuKeyDiagSecLeft = Math.max(1, (state.menuKeyDiagSecLeft || 1) - 1);
        const btn = document.getElementById("btnMenuKeyDiag");
        if (btn) btn.textContent = `抓包中 (${state.menuKeyDiagSecLeft}s)... 请按切换鼠标键`;
        const ttl = document.querySelector("#menuKeyDiagPanel .diag-capture-title");
        if (ttl) ttl.textContent = `正在监听实体按键原始信号（剩余 ${state.menuKeyDiagSecLeft}s）...`;
      }, 1000);
      try {
        const rep = await rpc("runMenuKeyDiagnostic", { durationMs: 5000 });
        state.menuKeyDiagReport = rep;
        const cnt = rep?.events?.length ?? 0;
        showToast(cnt > 0 ? `抓包完成：共捕获 ${cnt} 条硬件信号` : "抓包完成：5 秒内未检测到信号，请查看状态或复制报告", cnt > 0 ? "success" : "warn");
      } catch (err) {
        showToast(err.message || "信号抓包诊断失败", "error");
      } finally {
        clearInterval(timer);
        state.menuKeyDiagRunning = false;
        state.menuKeyDiagSecLeft = 0;
        render();
      }
    });
    document.getElementById("btnCopyMenuKeyDiag")?.addEventListener("click", async () => {
      const txt = state.menuKeyDiagReport?.copyableReport;
      if (!txt) return;
      try {
        if (navigator.clipboard?.writeText) {
          await navigator.clipboard.writeText(txt);
        } else {
          const ta = document.createElement("textarea");
          ta.value = txt;
          ta.style.position = "fixed";
          ta.style.opacity = "0";
          document.body.appendChild(ta);
          ta.select();
          document.execCommand("copy");
          ta.remove();
        }
        showToast("已复制实体按键诊断报告到剪贴板", "success");
      } catch (err) {
        showToast(`复制失败: ${err.message || err}`, "error");
      }
    });
    document.getElementById("btnClearMenuKeyDiag")?.addEventListener("click", () => {
      state.menuKeyDiagReport = null;
      render();
    });
    document.getElementById("btnTogglePrereleaseCheck")?.addEventListener("click", () => {
      state.appUpdateIncludePrerelease = !state.appUpdateIncludePrerelease;
      render();
    });

    // Settings Center Navigation, Global Download Mirror, Update & Diagnostics, Community
    document.querySelectorAll("[data-settings-sub]").forEach((el) => {
      el.addEventListener("click", () => {
        const nextSub = el.dataset.settingsSub;
        if (SETTINGS_SUB_TABS.includes(nextSub)) {
          state.settingsSubTab = nextSub;
          state.mirrorDropdownOpen = false;
          state.focusIndex = 0;
          render();
        }
      });
    });

    document.getElementById("btnOptiGoSettingsComps")?.addEventListener("click", () => navigateToSettings("components"));

    document.getElementById("btnMirrorSelect")?.addEventListener("click", (e) => {
      e.stopPropagation();
      state.mirrorDropdownOpen = !state.mirrorDropdownOpen;
      render();
    });

    document.querySelectorAll("[data-mirror-preset]").forEach((el) => {
      el.addEventListener("click", async (e) => {
        e.stopPropagation();
        const presetId = el.dataset.mirrorPreset;
        const preset = MIRROR_PRESETS.find((p) => p.id === presetId);
        state.mirrorDropdownOpen = false;
        if (!preset) {
          render();
          return;
        }
        if (preset.id === "custom") {
          state.mirrorCustomOpen = true;
          state.mirrorCustomDraft = state.snapshot?.settings?.pluginDownloadMirrorPrefix || "";
          render();
          return;
        }
        state.mirrorCustomOpen = false;
        try {
          await rpc("setDownloadMirror", { prefix: preset.prefix, preset: preset.id });
          if (state.snapshot?.settings) state.snapshot.settings.pluginDownloadMirrorPrefix = preset.prefix;
          showToast(`下载加速线路已切换为：${preset.label}`, "success");
          render();
        } catch (err) {
          showToast(err.message || "保存下载线路失败", "error");
        }
      });
    });

    document.getElementById("settingsMirrorCustomInput")?.addEventListener("input", (e) => {
      state.mirrorCustomDraft = e.target.value || "";
    });

    document.getElementById("btnSaveSettingsMirror")?.addEventListener("click", async () => {
      const raw = (document.getElementById("settingsMirrorCustomInput")?.value || state.mirrorCustomDraft || "").trim();
      const normalized = raw ? (raw.endsWith("/") ? raw : `${raw}/`) : "";
      try {
        await rpc("setDownloadMirror", { prefix: normalized });
        if (state.snapshot?.settings) state.snapshot.settings.pluginDownloadMirrorPrefix = normalized;
        state.mirrorCustomOpen = false;
        state.mirrorCustomDraft = "";
        showToast(normalized ? `已保存自定义镜像前缀：${normalized}` : "已切换为 GitHub 官方直连", "success");
        render();
      } catch (err) {
        showToast(err.message || "保存镜像前缀失败", "error");
      }
    });

    document.getElementById("btnCancelSettingsMirror")?.addEventListener("click", () => {
      state.mirrorCustomOpen = false;
      state.mirrorCustomDraft = "";
      render();
    });

    document.querySelectorAll("[data-update-channel]").forEach((el) => {
      el.addEventListener("click", () => {
        state.appUpdateIncludePrerelease = el.dataset.updateChannel === "prerelease";
        render();
      });
    });

    document.getElementById("swAutoCheckUpdates")?.addEventListener("click", async () => {
      const s = state.snapshot?.settings;
      if (!s) return;
      const next = s.autoCheckUpdatesOnStartup === false;
      await rpc("saveSettings", { ...s, autoCheckUpdatesOnStartup: next });
      showToast(next ? "已开启启动时自动检测更新" : "已关闭启动时自动检测更新", "info");
    });

    const fetchSanitizedDiagnosticReport = async () => {
      try {
        const res = await rpc("getDiagnosticReport", {});
        if (res?.report) return res.report;
      } catch {
        // Fallback when offline or bridge unavailable
      }
      return buildDiagnosticSummaryText();
    };

    document.getElementById("btnCopyFullDiag")?.addEventListener("click", async () => {
      try {
        const report = await fetchSanitizedDiagnosticReport();
        await copyTextToClipboard(report);
        showToast("已复制完整脱敏诊断信息到剪贴板", "success");
      } catch (err) {
        showToast(`复制失败：${err.message || err}`, "error");
      }
    });

    document.querySelectorAll("[data-run-hw-probe]").forEach((el) => {
      el.addEventListener("click", () => openHardwareCompatProbeModal());
    });

    document.getElementById("btnCopyCompatDiag")?.addEventListener("click", async () => {
      try {
        const report = await fetchSanitizedDiagnosticReport();
        await copyTextToClipboard(report);
        showToast("已复制设备诊断信息，欢迎提交至 GitHub Issues 帮助适配本机背键与风扇", "success");
      } catch (err) {
        showToast(`复制失败：${err.message || err}`, "error");
      }
    });

    document.getElementById("btnLearnQamKey")?.addEventListener("click", async () => {
      if (state.learningQamKey) {
        stopLearnQamCountdown();
        state.qamLearnSilentCancel = true;
        await rpc("cancelLearnQamKey").catch(() => {});
        if (state.recordingTarget === "qam") await cancelComboRecord();
        render();
        showToast("已取消侧栏快捷键学习", "info");
        return;
      }
      stopLearnQamCountdown();
      state.qamLearnSilentCancel = false;
      state.learningQamKey = true;
      state.learnQamSecLeft = 6;
      render();
      showToast("请在 6 秒内按下机身快捷键、键盘组合键，或同时按下手柄组合键后松开", "info");
      state.learnQamTimer = setInterval(() => {
        if (!state.learningQamKey) {
          stopLearnQamCountdown();
          return;
        }
        state.learnQamSecLeft = Math.max(1, (state.learnQamSecLeft || 1) - 1);
        const btn = document.getElementById("btnLearnQamKey");
        if (btn) btn.textContent = tr(`请按键盘或手柄 (${state.learnQamSecLeft}s)...`);
      }, 1000);
      // 键盘/机身键与手柄组合同时监听，先到者生效。
      if (state.recordingTarget !== "qam") startRecordCombo("qam", { quiet: true });
      try {
        await rpc("beginLearnQamKey");
      } catch (err) {
        // 键盘学习不可用时仍保留手柄录制。
        if (state.recordingTarget !== "qam") {
          stopLearnQamCountdown();
          render();
          showToast(err.message || "无法启动快捷键学习", "error");
        }
      }
    });

    document.getElementById("btnResetQamKey")?.addEventListener("click", async () => {
      if (state.learningQamKey) {
        stopLearnQamCountdown();
        state.qamLearnSilentCancel = true;
        await rpc("cancelLearnQamKey").catch(() => {});
        if (state.recordingTarget === "qam") await cancelComboRecord();
      }
      const s = state.snapshot?.settings;
      if (!s) return;
      const def = { modifiers: 3, virtualKey: 0x4F, displayText: "Ctrl + Alt + O" };
      await rpc("saveSettings", { ...s, qamHotkey: def });
      showToast("已恢复默认侧栏快捷键：Ctrl + Alt + O", "success");
    });

    document.getElementById("btnReportIssue")?.addEventListener("click", async () => {
      try {
        const report = await fetchSanitizedDiagnosticReport();
        await copyTextToClipboard(report);
        showToast("已复制脱敏诊断摘要，正在打开 GitHub Issues...", "success");
      } catch {
        // Non-fatal clipboard failure
      }
      try {
        await rpc("openExternalUrl", { url: "https://github.com/davidd4242/AllyDeck/issues/new" });
      } catch (err) {
        showToast(err.message || "无法打开外部链接", "error");
      }
    });

    document.getElementById("btnOpenLogsDir")?.addEventListener("click", async () => {
      try {
        const res = await rpc("openLogsDirectory", {});
        showToast(res?.path ? `已打开日志目录：${res.path}` : "已打开运行日志目录", "info");
      } catch (err) {
        showToast(err.message || "无法打开日志目录", "error");
      }
    });

    document.getElementById("btnOpenUserDataDir")?.addEventListener("click", async () => {
      try {
        const res = await rpc("openUserDataDirectory", {});
        showToast(res?.path ? `已打开用户数据目录：${res.path}` : "已打开用户数据目录", "info");
      } catch (err) {
        showToast(err.message || "无法打开用户数据目录", "error");
      }
    });

    document.getElementById("btnOpenComponentsDir")?.addEventListener("click", async () => {
      try {
        const res = await rpc("openComponentsDirectory", {});
        showToast(res?.path ? `已打开组件目录：${res.path}` : "已打开组件目录", "info");
      } catch (err) {
        showToast(err.message || "无法打开组件目录", "error");
      }
    });

    document.querySelectorAll("[data-open-url]").forEach((el) => {
      el.addEventListener("click", async () => {
        const url = el.dataset.openUrl;
        if (!url) return;
        try {
          await rpc("openExternalUrl", { url });
        } catch (err) {
          showToast(err.message || "无法打开外部链接", "error");
        }
      });
    });
    document.getElementById("btnCheckAppUpdate")?.addEventListener("click", async () => {
      if (state.appUpdateChecking) return;
      state.appUpdateChecking = true;
      render();
      try {
        const res = await rpc("checkAppUpdate", { includePrerelease: !!state.appUpdateIncludePrerelease });
        showToast(res?.message || "检查更新完成", res?.update?.hasUpdate ? "success" : "info");
      } catch (err) {
        showToast(err.message || "检查更新失败", "error");
      } finally {
        state.appUpdateChecking = false;
        render();
      }
    });
    document.getElementById("btnApplyAppUpdate")?.addEventListener("click", async () => {
      if (state.appUpdateProgress) return;
      const upd = state.snapshot?.latestUpdate;
      const targetVer = upd?.latestVersion || "";
      state.appUpdateProgress = { version: targetVer, percent: 0, status: "downloading" };
      render();
      showToast(
        targetVer
          ? `已在后台开始下载 v${targetVer}，下载期间可自由切换页面`
          : "已在后台开始下载更新，下载期间可自由切换页面",
        "info"
      );
      try {
        const res = await rpc("downloadAndApplyAppUpdate", { includePrerelease: !!state.appUpdateIncludePrerelease });
        if (res && res.ok === false) {
          state.appUpdateProgress = null;
          render();
        }
        showToast(res?.message || "正在重启并应用更新...", res?.ok ? "success" : "warn");
      } catch (err) {
        state.appUpdateProgress = null;
        showToast(err.message || "下载或应用更新失败", "error");
        render();
      }
    });
    document.getElementById("btnOpenUpdateNotes")?.addEventListener("click", async () => {
      const url = state.snapshot?.latestUpdate?.htmlUrl || "https://github.com/davidd4242/AllyDeck/releases";
      try {
        await rpc("openExternalUrl", { url });
      } catch (err) {
        showToast(err.message, "error");
      }
    });
    document.getElementById("swBackButtonHotkeys")?.addEventListener("click", async () => {
      const s = state.snapshot?.settings;
      if (!s) return;
      const next = !s.enableBackButtonHotkeys;
      await rpc("saveSettings", { ...s, enableBackButtonHotkeys: next });
      showToast(next ? "已开启背键 F14–F16 快捷呼出接管" : "已释放背键 F14–F16，游戏可直接使用原生背键", "info");
    });
    document.getElementById("btnResetGamepadCombos")?.addEventListener("click", async () => {
      const s = state.snapshot?.settings;
      if (!s) return;
      if (state.recordingTarget) await cancelComboRecord();
      await rpc("saveSettings", {
        ...s,
        consoleGamepadCombo: { buttons: ["BACK", "LB"] },
        qamGamepadCombo: { buttons: ["BACK", "RB"] },
        osdGamepadCombo: { buttons: ["BACK", "Y"] },
        insertGamepadCombo: { buttons: ["BACK", "START"] },
        consoleHotkey: { modifiers: 6, virtualKey: 0x4F, displayText: "Ctrl + Shift + O" },
        qamHotkey: { modifiers: 3, virtualKey: 0x4F, displayText: "Ctrl + Alt + O" },
        osdHotkey: { modifiers: 3, virtualKey: 0x4D, displayText: "Ctrl + Alt + M" },
        insertHotkey: { modifiers: 3, virtualKey: 0x49, displayText: "Ctrl + Alt + I" }
      });
      showToast("已恢复默认手柄组合键（Select+LB 主界面 / Select+RB 侧栏）与键盘热键", "success");
    });
    document.getElementById("btnTestOsk")?.addEventListener("click", async () => {
      try {
        const res = await rpc("runToolboxAction", { action: "osk", fromQam: IS_QAM });
        showToast(res?.message || "已切换屏幕键盘", "info");
      } catch (err) {
        showToast(err.message, "error");
      }
    });
    document.getElementById("btnQamToConsoleControls")?.addEventListener("click", () => {
      rpc("showConsole", { tab: "controls" });
    });
    document.getElementById("btnResetGpdFactory")?.addEventListener("click", async () => {
      if (state.gpdSaving) return;
      state.gpdSaving = true;
      render();
      try {
        const res = await rpc("saveGpdController", {
          l4Key: 0,
          r4Key: 0,
          l4Combo: null,
          r4Combo: null,
          rumble: 1,
          leftDeadzone: 0,
          rightDeadzone: 0
        });
        if (res && state.snapshot) {
          state.snapshot.gpdController = res;
          syncGpdDraft(res);
        }
        showToast("已恢复背键原厂默认（L4/R4 清空为 NC，震动=弱，死区=0）", "success");
      } catch (err) {
        showToast(err.message, "error");
      } finally {
        state.gpdSaving = false;
        render();
      }
    });
    document.getElementById("btnSaveGpd")?.addEventListener("click", async () => {
      if (state.gpdSaving) return;
      state.gpdSaving = true;
      render();
      try {
        const l4Combo = Array.isArray(state.gpdDraft.l4Combo) ? normalizeComboCodesList(state.gpdDraft.l4Combo) : [];
        const r4Combo = Array.isArray(state.gpdDraft.r4Combo) ? normalizeComboCodesList(state.gpdDraft.r4Combo) : [];
        const l4Single = l4Combo.length === 1 ? l4Combo[0] : (l4Combo.length >= 2 ? null : (state.gpdDraft.l4Key >= 0 ? state.gpdDraft.l4Key : null));
        const r4Single = r4Combo.length === 1 ? r4Combo[0] : (r4Combo.length >= 2 ? null : (state.gpdDraft.r4Key >= 0 ? state.gpdDraft.r4Key : null));
        const res = await rpc("saveGpdController", {
          l4Key: l4Single,
          r4Key: r4Single,
          l4Combo: l4Combo.length >= 2 ? l4Combo : null,
          r4Combo: r4Combo.length >= 2 ? r4Combo : null,
          rumble: state.gpdDraft.rumble,
          leftDeadzone: state.gpdDraft.leftDeadzone,
          rightDeadzone: state.gpdDraft.rightDeadzone
        });
        if (res && state.snapshot) {
          state.snapshot.gpdController = res;
          syncGpdDraft(res);
        }
        showToast(res?.statusMessage || "已应用背键与震动到手柄", "success");
      } catch (err) {
        showToast(err.message, "error");
      } finally {
        state.gpdSaving = false;
        render();
      }
    });

    // Hotkeys & Settings
    document.getElementById("btnRecordConsoleCombo")?.addEventListener("click", () => startRecordCombo("console"));
    document.getElementById("btnRecordQamCombo")?.addEventListener("click", () => startRecordCombo("qam"));
    document.getElementById("btnRecordOsdCombo")?.addEventListener("click", () => startRecordCombo("osd"));
    document.getElementById("btnRecordInsCombo")?.addEventListener("click", () => startRecordCombo("insert"));
    document.getElementById("btnClearConsoleCombo")?.addEventListener("click", () => clearGamepadCombo("console"));
    document.getElementById("btnClearQamCombo")?.addEventListener("click", () => clearGamepadCombo("qam"));
    document.getElementById("btnClearOsdCombo")?.addEventListener("click", () => clearGamepadCombo("osd"));
    document.getElementById("btnClearInsCombo")?.addEventListener("click", () => clearGamepadCombo("insert"));

    document.getElementById("btnHotkeyConsole")?.addEventListener("click", async () => {
      const choices = [
        { modifiers: 6, virtualKey: 0x4F, displayText: "Ctrl + Shift + O" },
        { modifiers: 3, virtualKey: 0x48, displayText: "Ctrl + Alt + H" },
        { modifiers: 0, virtualKey: 0x7B, displayText: "F12" },
        { modifiers: 0, virtualKey: 0, displayText: "已关闭" }
      ];
      const s = state.snapshot.settings;
      const curIdx = choices.findIndex((c) => c.displayText === s.consoleHotkey?.displayText);
      const next = choices[(curIdx + 1) % choices.length];
      await rpc("saveSettings", { ...s, consoleHotkey: next });
      showToast(next.virtualKey === 0 ? "已取消前端主界面键盘热键" : `前端主界面键盘热键已切换为 ${next.displayText}`, next.virtualKey === 0 ? "info" : "success");
    });

    document.getElementById("btnHotkeyQam")?.addEventListener("click", async () => {
      const choices = [
        { modifiers: 3, virtualKey: 0x4F, displayText: "Ctrl + Alt + O" },
        { modifiers: 6, virtualKey: 0x4F, displayText: "Ctrl + Shift + O" },
        { modifiers: 3, virtualKey: 0x51, displayText: "Ctrl + Alt + Q" },
        { modifiers: 0, virtualKey: 0, displayText: "已关闭" }
      ];
      const s = state.snapshot.settings;
      const curIdx = choices.findIndex((c) => c.displayText === s.qamHotkey?.displayText);
      const next = choices[(curIdx + 1) % choices.length];
      await rpc("saveSettings", { ...s, qamHotkey: next });
      showToast(next.virtualKey === 0 ? "已取消快捷侧栏键盘热键" : `QAM 键盘热键已切换为 ${next.displayText}`, next.virtualKey === 0 ? "info" : "success");
    });

    document.getElementById("btnHotkeyOsd")?.addEventListener("click", async () => {
      const choices = [
        { modifiers: 3, virtualKey: 0x4D, displayText: "Ctrl + Alt + M" },
        { modifiers: 6, virtualKey: 0x4D, displayText: "Ctrl + Shift + M" },
        { modifiers: 0, virtualKey: 0x79, displayText: "F10" },
        { modifiers: 0, virtualKey: 0, displayText: "已关闭" }
      ];
      const s = state.snapshot.settings;
      const curIdx = choices.findIndex((c) => c.displayText === s.osdHotkey?.displayText);
      const next = choices[(curIdx + 1) % choices.length];
      await rpc("saveSettings", { ...s, osdHotkey: next });
      showToast(next.virtualKey === 0 ? "已取消 OSD 键盘热键" : `OSD 键盘热键已切换为 ${next.displayText}`, next.virtualKey === 0 ? "info" : "success");
    });

    document.getElementById("btnHotkeyIns")?.addEventListener("click", async () => {
      const choices = [
        { modifiers: 3, virtualKey: 0x49, displayText: "Ctrl + Alt + I" },
        { modifiers: 6, virtualKey: 0x49, displayText: "Ctrl + Shift + I" },
        { modifiers: 0, virtualKey: 0x7A, displayText: "F11" },
        { modifiers: 0, virtualKey: 0, displayText: "已关闭" }
      ];
      const s = state.snapshot.settings;
      const curIdx = choices.findIndex((c) => c.displayText === s.insertHotkey?.displayText);
      const next = choices[(curIdx + 1) % choices.length];
      await rpc("saveSettings", { ...s, insertHotkey: next });
      showToast(next.virtualKey === 0 ? "已取消菜单键盘热键" : `菜单键盘热键已切换为 ${next.displayText}`, next.virtualKey === 0 ? "info" : "success");
    });

    document.getElementById("setFullscreenBoot")?.addEventListener("click", async () => {
      const s = state.snapshot.settings;
      await rpc("saveSettings", { ...s, launchConsoleFullscreen: !s.launchConsoleFullscreen });
    });
    document.getElementById("setAutoInject")?.addEventListener("click", async () => {
      const s = state.snapshot.settings;
      await rpc("saveSettings", { ...s, backgroundAutoInjectEnabled: !s.backgroundAutoInjectEnabled });
    });
    document.getElementById("setStartup")?.addEventListener("click", async () => {
      const s = state.snapshot.settings;
      await rpc("saveSettings", { ...s, launchAtWindowsStartup: !s.launchAtWindowsStartup });
    });
    document.querySelectorAll("[data-open-power-control-setting]").forEach((el) => {
      el.addEventListener("click", () => {
        if (IS_QAM) {
          state.qamTab = "controls";
          state.focusIndex = 0;
          render();
        } else {
          navigateToSettings("system");
        }
      });
    });
    document.querySelectorAll("[data-power-owner]").forEach((el) => {
      el.addEventListener("click", () => {
        const wantAllyDeck = el.dataset.powerOwner === "allydeck";
        if (wantAllyDeck === isPowerControlEnabled()) return;
        if (wantAllyDeck) openPowerControlConfirmModal();
        else setPowerAndFanControl(false);
      });
    });
    document.querySelectorAll("[data-open-qam-sidebar]").forEach((el) => {
      el.addEventListener("click", () => {
        rpc("toggleQam").catch((err) => showToast(err?.message || "呼出快捷侧栏失败", "error"));
      });
    });
    document.getElementById("swPowerControl")?.addEventListener("click", () => {
      if (isPowerControlEnabled()) {
        setPowerAndFanControl(false);
      } else {
        openPowerControlConfirmModal();
      }
    });
    document.getElementById("swRunAsAdmin")?.addEventListener("click", async () => {
      const s = state.snapshot?.settings;
      if (!s) return;
      const next = !s.runAsAdministrator;
      await rpc("saveSettings", { ...s, runAsAdministrator: next });
      if (next && !state.snapshot?.isElevated) {
        showToast("已开启默认管理员权限运行；点击「立即提权重启」即可立即生效", "info");
      } else {
        showToast(next ? "已开启默认管理员权限运行（开机自启将自动使用免 UAC 计划任务）" : "已关闭默认管理员权限运行，下次启动恢复普通权限", "info");
      }
    });
    document.getElementById("btnRelaunchAdmin")?.addEventListener("click", async () => {
      try {
        // On-demand single-session elevation (persist: false) so normal launches remain non-elevated and Steam Big Picture friendly.
        const res = await rpc("relaunchAsAdmin", { persist: false });
        if (res?.message) showToast(res.message, res.ok ? "success" : "warn");
      } catch (err) {
        showToast(err.message, "error");
      }
    });
    document.getElementById("btnRunAutoInject")?.addEventListener("click", async () => {
      const ev = await rpc("runAutoInjectNow");
      showToast(`后台自动注入检查完成（处理 ${ev?.length || 0} 项）`, "success");
    });

    // Display / Audio / CPU system controls (used across Handheld & QAM)
    document.querySelectorAll("[data-refresh-hz]").forEach((el) => {
      el.addEventListener("click", () => {
        const raw = el.dataset.refreshHz;
        if (raw === "drr") {
          const ceilingHz = state.snapshot?.systemControl?.dynamicCeilingHz || 120;
          const baseHz = Math.round(ceilingHz / 2);
          applySys("setRefreshRate", { hz: ceilingHz, dynamic: true }, `已开启系统动态刷新率 (${baseHz}–${ceilingHz}Hz · VRR 自适应)`);
          return;
        }
        const hz = Number(raw);
        const supportsDrr = !!(state.snapshot?.systemControl?.dynamicRefreshSupported);
        const toastMsg = supportsDrr && hz >= 100
          ? `已锁定固定 ${hz}Hz（点选「动态」可恢复系统 DRR）`
          : `屏幕刷新率已切换为 ${hz}Hz`;
        applySys("setRefreshRate", { hz, dynamic: false }, toastMsg);
      });
    });
    document.querySelectorAll("[data-res-mode]").forEach((el) => {
      el.addEventListener("click", () => {
        const resolution = el.dataset.resMode;
        applySys("setResolution", { resolution }, `系统分辨率已切换为 ${formatResShort(resolution)}`);
      });
    });
    document.querySelectorAll("[data-cpu-boost]").forEach((el) => {
      el.addEventListener("click", () => {
        const mode = el.dataset.cpuBoost;
        const label = mode === "off" ? "关睿频省电" : mode === "efficient" ? "高效平衡" : "满血积极";
        applySys("setCpuBoost", { mode }, `CPU 睿频已切换为 ${label}`);
      });
    });
    const setBrightnessSmooth = (pct, immediateFlush = false) => {
      const clamped = Math.max(5, Math.min(100, Math.round(pct)));
      updateBrightnessUiImmediate(clamped);
      scheduleCoalescedControl("bright", () => rpc("setBrightness", { percent: clamped }), immediateFlush ? 0 : 35, immediateFlush);
    };
    const setVolumeSmooth = (pct, immediateFlush = false) => {
      const clamped = Math.max(0, Math.min(100, Math.round(pct)));
      updateVolumeUiImmediate(clamped, false);
      scheduleCoalescedControl("vol", () => rpc("setVolume", { percent: clamped }), immediateFlush ? 0 : 35, immediateFlush);
    };

    const brightRange = document.getElementById("brightRange");
    brightRange?.addEventListener("input", () => setBrightnessSmooth(Number(brightRange.value), false));
    brightRange?.addEventListener("change", () => setBrightnessSmooth(Number(brightRange.value), true));
    document.getElementById("brightDec")?.addEventListener("click", () => {
      const cur = state.snapshot?.systemControl?.brightnessPercent ?? 70;
      setBrightnessSmooth(cur - 5, true);
    });
    document.getElementById("brightInc")?.addEventListener("click", () => {
      const cur = state.snapshot?.systemControl?.brightnessPercent ?? 70;
      setBrightnessSmooth(cur + 5, true);
    });

    const volRange = document.getElementById("volRange");
    volRange?.addEventListener("input", () => setVolumeSmooth(Number(volRange.value), false));
    volRange?.addEventListener("change", () => setVolumeSmooth(Number(volRange.value), true));
    document.getElementById("volDec")?.addEventListener("click", () => {
      const cur = state.snapshot?.systemControl?.volumePercent ?? 50;
      setVolumeSmooth(cur - 5, true);
    });
    document.getElementById("volInc")?.addEventListener("click", () => {
      const cur = state.snapshot?.systemControl?.volumePercent ?? 50;
      setVolumeSmooth(cur + 5, true);
    });
    document.getElementById("btnToggleMute")?.addEventListener("click", () => {
      const muted = !!state.snapshot?.systemControl?.isMuted;
      applySys("setMute", { muted: !muted });
    });
    document.getElementById("btnSysEnableVrr")?.addEventListener("click", async () => {
      try {
        const res = await rpc("enableWindowedVrr");
        if (state.snapshot) state.snapshot.vrrWindowedEnabled = true;
        showToast(res?.message || "已开启 Win11 窗口化 VRR 优化", "success");
        render();
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    // OptiScaler Sub-navigation
    document.querySelectorAll("[data-opti-sub]").forEach((el) => {
      el.addEventListener("click", () => {
        state.optiSubTab = el.dataset.optiSub;
        state.focusIndex = 0;
        render();
      });
    });

    // OptiScaler Tune / Library / Components events
    document.querySelectorAll("[data-preset]").forEach((el) => {
      el.addEventListener("click", () => applyPreset(el.dataset.preset));
    });
    document.querySelectorAll("[data-sr-mode]").forEach((el) => {
      el.addEventListener("click", () => {
        syncSrModeConfig(el.dataset.srMode);
        render();
      });
    });
    document.querySelectorAll("[data-fg-type]").forEach((el) => {
      el.addEventListener("click", () => {
        state.selectedPresetId = "custom";
        state._userModifiedConfig = true;
        state.config.fgType = el.dataset.fgType;
        render();
      });
    });
    document.querySelectorAll("[data-xefg-mult]").forEach((el) => {
      el.addEventListener("click", () => {
        state.selectedPresetId = "custom";
        state._userModifiedConfig = true;
        state.config.xeFgMultiplier = Math.min(4, Math.max(2, parseInt(el.dataset.xefgMult, 10) || 2));
        render();
      });
    });
    document.getElementById("swXeFgDmfg")?.addEventListener("click", () => {
      state.selectedPresetId = "custom";
      state._userModifiedConfig = true;
      state.config.xeFgDynamicMfg = !state.config.xeFgDynamicMfg;
      render();
    });
    document.querySelectorAll("[data-xefg-dmfg-fps]").forEach((el) => {
      el.addEventListener("click", () => {
        state.selectedPresetId = "custom";
        state._userModifiedConfig = true;
        const val = parseInt(el.dataset.xefgDmfgFps, 10) || 0;
        state.config.xeFgDynamicTargetFps = val >= 10 ? val : 0;
        render();
      });
    });
    document.getElementById("btnInstallMissingComps")?.addEventListener("click", () => {
      installMissingComponentsForCurrentConfig();
    });
    document.getElementById("btnGoMissingComps")?.addEventListener("click", () => {
      navigateToSettings("components");
    });
    document.getElementById("btnQamGoMissingComps")?.addEventListener("click", () => {
      rpc("showConsole", { tab: "controls", subtab: "components" });
    });
    document.querySelectorAll("[data-fps-limit]").forEach((el) => {
      el.addEventListener("click", () => {
        state.selectedPresetId = "custom";
        state._userModifiedConfig = true;
        state.config.framerateLimit = parseInt(el.dataset.fpsLimit, 10) || 0;
        render();
      });
    });
    document.querySelectorAll("[data-vsync-mode]").forEach((el) => {
      el.addEventListener("click", () => {
        state.selectedPresetId = "custom";
        state._userModifiedConfig = true;
        state.config.vsyncMode = el.dataset.vsyncMode;
        render();
      });
    });
    document.getElementById("btnEnableVrr")?.addEventListener("click", async () => {
      try {
        const res = await rpc("enableWindowedVrr", {});
        if (state.snapshot) state.snapshot.vrrWindowedEnabled = true;
        showToast(res?.message || "已开启窗口化 VRR", "success");
        render();
      } catch (err) {
        showToast(err.message, "error");
      }
    });
    document.querySelectorAll("[data-fg-input]").forEach((el) => {
      el.addEventListener("click", () => {
        state.selectedPresetId = "custom";
        state._userModifiedConfig = true;
        state.config.fgInputMode = el.dataset.fgInput;
        render();
      });
    });
    document.querySelectorAll("[data-proxy-dll]").forEach((el) => {
      el.addEventListener("click", () => {
        const val = el.dataset.proxyDll;
        state.selectedPresetId = "custom";
        state._userModifiedConfig = true;
        state.config.proxyDllName = val === "dxgi" ? "dxgi.dll" : val === "version" ? "version.dll" : val;
        render();
      });
    });
    document.getElementById("swFakenvapi")?.addEventListener("click", () => {
      state.selectedPresetId = "custom";
      state._userModifiedConfig = true;
      state.config.enableFakenvapi = !state.config.enableFakenvapi;
      render();
    });
    document.getElementById("swWatermark")?.addEventListener("click", () => {
      state.selectedPresetId = "custom";
      state._userModifiedConfig = true;
      state.config.fsr4Watermark = !state.config.fsr4Watermark;
      render();
    });
    document.getElementById("swOptiPatcher")?.addEventListener("click", () => {
      state.selectedPresetId = "custom";
      state._userModifiedConfig = true;
      state.config.enableOptiPatcher = !state.config.enableOptiPatcher;
      render();
    });
    document.getElementById("swSpoofDxgi")?.addEventListener("click", () => {
      state.selectedPresetId = "custom";
      state._userModifiedConfig = true;
      state.config.spoofDxgi = !state.config.spoofDxgi;
      render();
    });
    document.getElementById("btnToggleAdvanced")?.addEventListener("click", () => {
      state.advancedOpen = !state.advancedOpen;
      render();
      if (state.advancedOpen) {
        requestAnimationFrame(() => {
          const tr = document.querySelector(".tune-right");
          if (tr) tr.scrollTop = tr.scrollHeight;
        });
      }
    });
    document.getElementById("btnExpandPagefile")?.addEventListener("click", async () => {
      try {
        const res = await rpc("expandPagefile", {});
        if (res?.memoryHealth && state.snapshot) state.snapshot.memoryHealth = res.memoryHealth;
        showToast(res?.message || "已扩容虚拟内存分页文件，请重启后生效", "success");
        render();
      } catch (err) {
        showToast(err.message, "error");
      }
    });

    document.querySelectorAll("[data-select-game]").forEach((el) => {
      el.addEventListener("click", async () => {
        state._userModifiedConfig = false;
        await rpc("selectRunningFallback", { gameId: el.dataset.selectGame });
        if (IS_QAM) {
          state.qamTab = "opti";
          state.qamOptiSubView = "tune";
          state.focusIndex = 0;
        }
        syncConfigFromActiveGame(state.snapshot);
        render();
      });
    });

    document.getElementById("btnOpenConsoleGamePicker")?.addEventListener("click", () => {
      state.tab = "opti";
      state.optiSubTab = "library";
      state.focusIndex = 0;
      render();
    });

    document.getElementById("btnLibBackToTune")?.addEventListener("click", () => {
      state.tab = "opti";
      state.optiSubTab = "tune";
      state.focusIndex = 0;
      render();
    });

    document.querySelectorAll("[data-lib-layout]").forEach((el) => {
      el.addEventListener("click", () => {
        state.libraryLayout = el.dataset.libLayout || "posters";
        state.focusIndex = 0;
        render();
      });
    });

    document.getElementById("btnQamOpenGamePicker")?.addEventListener("click", () => {
      state.qamOptiSubView = "games";
      state.focusIndex = 0;
      render();
    });

    document.getElementById("btnQamBackToTune")?.addEventListener("click", () => {
      state.qamOptiSubView = "tune";
      state.focusIndex = 0;
      render();
    });

    document.getElementById("btnQamRescan")?.addEventListener("click", async () => {
      showToast("正在扫描已安装游戏...");
      await rpc("scanGames");
      showToast("游戏列表已刷新", "success");
    });

    document.getElementById("btnInject")?.addEventListener("click", () => executeInject(false));
    document.getElementById("btnInjectRestart")?.addEventListener("click", () => executeInject(true));
    document.getElementById("btnRestore")?.addEventListener("click", () => executeRestore());
    document.getElementById("btnSendInsert")?.addEventListener("click", () => rpc("sendInsertKey"));
    document.getElementById("btnToggleLiveFg")?.addEventListener("click", () => rpc("toggleLiveFg"));

    document.getElementById("btnLaunchGame")?.addEventListener("click", async () => {
      const g = getActiveGame();
      if (!g) return;
      try {
        await rpc("launchGame", { gameId: g.id });
        showToast(`正在启动 ${g.title}`, "info");
      } catch (err) {
        showToast(err.message, "error");
      }
    });
    document.getElementById("btnOpenFolder")?.addEventListener("click", () => {
      const g = getActiveGame();
      if (g) rpc("openFolder", { path: g.targetRenderDirectory });
    });
    document.getElementById("btnInspectLog")?.addEventListener("click", openDiagnosticsModal);

    // Library
    const searchInput = document.getElementById("libSearchInput");
    searchInput?.addEventListener("input", (e) => {
      state.searchQuery = e.target.value;
      const cursor = searchInput.selectionStart;
      render();
      const nextInput = document.getElementById("libSearchInput");
      if (nextInput) {
        nextInput.focus();
        nextInput.setSelectionRange(cursor, cursor);
      }
    });
    document.querySelectorAll("[data-lib-filter]").forEach((el) => {
      el.addEventListener("click", () => {
        state.libraryFilter = el.dataset.libFilter;
        state.focusIndex = 0;
        render();
      });
    });
    document.querySelectorAll("[data-open-game]").forEach((el) => {
      el.addEventListener("click", async () => {
        state._userModifiedConfig = false;
        await rpc("selectRunningFallback", { gameId: el.dataset.openGame });
        state.tab = "opti";
        state.optiSubTab = "tune";
        state.focusIndex = 0;
        syncConfigFromActiveGame(state.snapshot);
        render();
      });
    });
    document.getElementById("btnScanGames")?.addEventListener("click", async () => {
      showToast("正在扫描 Steam 与本地游戏目录...");
      await rpc("scanGames");
      showToast("游戏库扫描完成", "success");
    });
    const addExeHandler = async () => {
      const entry = await rpc("addCustomGameByBrowse", { pickFolder: false });
      if (entry?.id) {
        await rpc("selectRunningFallback", { gameId: entry.id });
        state.tab = "opti";
        state.optiSubTab = "tune";
        render();
        showToast(`已添加 ${entry.title}`, "success");
      }
    };
    document.getElementById("btnAddExeInline")?.addEventListener("click", addExeHandler);
    document.getElementById("btnAddExeLib")?.addEventListener("click", addExeHandler);

    // Components
    document.querySelectorAll("[data-active-slot]").forEach((el) => {
      el.addEventListener("click", async () => {
        const nextSettings = { ...state.snapshot.settings, activeOptiScalerSlot: el.dataset.activeSlot };
        await rpc("saveSettings", nextSettings);
        showToast(`默认核心已切换为 ${el.dataset.activeSlot}`, "success");
      });
    });
    document.getElementById("btnRefreshComps")?.addEventListener("click", async () => {
      showToast("正在从 GitHub 获取最新组件版本...");
      await rpc("refreshComponents");
      const snap = await rpc("getSnapshot");
      applySnapshot(snap);
      showToast("组件目录已刷新", "success");
    });
    document.querySelectorAll("[data-install-comp]").forEach((el) => {
      el.addEventListener("click", async () => {
        const slot = el.dataset.installComp;
        try {
          showToast(`正在下载并校验 ${slot}...`);
          await rpc("installComponent", { slot });
          showToast(`${slot} 安装更新完成`, "success");
        } catch (err) {
          showToast(err.message, "error");
        }
      });
    });
    document.querySelectorAll("[data-import-comp]").forEach((el) => {
      el.addEventListener("click", async () => {
        const slot = el.dataset.importComp;
        const info = await rpc("importComponentFile", { slot });
        if (info) showToast(`已导入 ${slot} 离线包`, "success");
      });
    });
    document.getElementById("btnImportExt")?.addEventListener("click", async () => {
      const ext = await rpc("importCustomExtension");
      if (ext) showToast(`已导入扩展 ${ext.fileName}`, "success");
    });
    (state.snapshot?.customExtensions || []).forEach((ext) => {
      document.getElementById(`ext_${ext.fileName}`)?.addEventListener("click", async () => {
        await rpc("toggleCustomExtension", { fileName: ext.fileName, enabled: !ext.enabled });
      });
    });
    document.querySelectorAll("[data-delete-ext]").forEach((el) => {
      el.addEventListener("click", async () => {
        await rpc("deleteCustomExtension", { fileName: el.dataset.deleteExt });
        showToast("已移除自定义扩展");
      });
    });

    // QAM Footer
    document.getElementById("btnQamShowConsole")?.addEventListener("click", () => rpc("showConsole"));
    document.getElementById("btnQamClose")?.addEventListener("click", () => rpc("hideQam"));
  }

  async function executeInject(restartRunning) {
    const active = getActiveGame();
    if (!active || state.busy) return;
    if (active.antiCheat?.riskLevel === "HighRisk") {
      showToast(`该游戏检测到内核反作弊 (${active.antiCheat.detectedSystems?.join(", ")})，已安全拦截`, "error");
      return;
    }

    if (gbNothingToInject(state.config)) {
      showToast("超分和插帧都已关闭，无需注入", "info");
      return;
    }

    const missing = getMissingComponentsForConfig(state.config);
    if (missing.hasMissingCore) {
      showToast("尚未安装 OptiScaler 超分内核，已为你打开「设置 → 组件与许可」", "warn");
      if (IS_QAM) {
        rpc("showConsole", { tab: "controls", subtab: "components" });
      } else {
        navigateToSettings("components");
      }
      return;
    }

    state.busy = true;
    render();
    try {
      const method = restartRunning ? "injectAndRestartGame" : "injectGame";
      const res = await rpc(method, {
        gameId: active.id,
        presetId: state.selectedPresetId,
        config: state.config
      });
      if (res?.success) {
        state._userModifiedConfig = false;
        syncConfigFromActiveGame(state.snapshot);
      }
      if (!res?.success && (res?.errorCode === "nothing_to_inject" || /nothing_to_inject/.test(`${res?.code || ""} ${res?.error || ""} ${res?.message || ""}`))) {
        showToast("超分和插帧都已关闭，无需注入", "info");
      } else {
        showToast(res?.message || "注入完成", res?.success ? "success" : "error");
      }
    } catch (err) {
      showToast(/nothing_to_inject/.test(err.message || "") ? "超分和插帧都已关闭，无需注入" : err.message, /nothing_to_inject/.test(err.message || "") ? "info" : "error");
    } finally {
      state.busy = false;
      render();
    }
  }

  async function executeRestore() {
    const active = getActiveGame();
    if (!active || state.busy) return;
    state.busy = true;
    render();
    try {
      const res = await rpc("restoreGame", { gameId: active.id });
      if (res?.success) {
        state._userModifiedConfig = false;
        syncConfigFromActiveGame(state.snapshot);
      }
      showToast(res?.message || "已还原至纯净原版", res?.success ? "success" : "info");
    } catch (err) {
      showToast(err.message, "error");
    } finally {
      state.busy = false;
      render();
    }
  }

  async function openDiagnosticsModal() {
    const active = getActiveGame();
    if (!active) return;
    try {
      const data = await rpc("readGameConfigAndLog", { gameId: active.id });
      document.getElementById("modalTitle").textContent = `${active.title} · 注入配置与运行日志`;
      document.getElementById("modalSubtitle").textContent = `渲染目录：${active.targetRenderDirectory}`;
      const body = document.getElementById("modalBody");
      const deployed = data?.manifest?.createdFiles || data?.manifest?.deployedFiles || [];
      const filesLine = deployed.length
        ? `已部署文件 (${deployed.length})：${deployed.join(", ")}`
        : "当前尚未通过 AllyDeck 写入注入清单。";
      body.innerHTML = `
        <div class="pill-badge ${data?.iniExists ? "blue" : ""}" style="align-self:flex-start">${esc(filesLine)}</div>
        <div class="section-label" style="margin-top:4px;"><span>OptiScaler.ini 内容预览</span></div>
        <pre class="code-block">${esc(data?.iniPreview || "尚未生成 OptiScaler.ini（请先点击「一键注入推荐配置」）")}</pre>
        <div class="section-label"><span>OptiScaler.log 最近输出</span></div>
        <pre class="code-block">${esc(data?.logSnippet || "未发现 OptiScaler.log（注入后进入游戏一次即可产生诊断日志）")}</pre>
      `;
      const modal = document.getElementById("modalBackdrop");
      modal.classList.remove("hidden");
      localizeSubtree(modal);
      applySpatialFocus();
    } catch (err) {
      showToast(err.message, "error");
    }
  }

  const activeRecordKeySet = new Set();
  let burstRecordKeySet = new Set();

  function cleanupBackModal() {
    const wasRecording = state.backModal.recordingActive || state.backModal.tab === "record";
    state.backModal.open = false;
    state.backModal.recordingActive = false;
    activeRecordKeySet.clear();
    burstRecordKeySet.clear();
    window.__hoRefreshBackModal = null;
    if (wasRecording) {
      rpc("cancelRecordBackButton").catch(() => {});
    }
    document.getElementById("modalBackdrop")?.classList.add("hidden");
  }

  function applyBackSlotSingle(slot, singleCode) {
    if (slot === "l4") {
      state.gpdDraft.l4Key = singleCode;
      state.gpdDraft.l4Combo = [];
    } else {
      state.gpdDraft.r4Key = singleCode;
      state.gpdDraft.r4Combo = [];
    }
    cleanupBackModal();
    render();
    applySpatialFocus();
    showToast(`已暂存${slot === "l4" ? " L4 " : " R4 "}映射，请点击「应用修改到手柄」写入芯片`, "info");
  }

  function applyBackSlotCombo(slot, codes) {
    const norm = normalizeComboCodesList(codes);
    if (norm.length === 1) {
      applyBackSlotSingle(slot, norm[0]);
      return;
    }
    if (norm.length >= 2) {
      if (slot === "l4") {
        state.gpdDraft.l4Key = 0;
        state.gpdDraft.l4Combo = norm;
      } else {
        state.gpdDraft.r4Key = 0;
        state.gpdDraft.r4Combo = norm;
      }
      cleanupBackModal();
      render();
      applySpatialFocus();
      showToast(`已暂存${slot === "l4" ? " L4 " : " R4 "}组合键（${norm.map(resolveShortHidLabel).join(" + ")}），请点击「应用修改到手柄」写入芯片`, "info");
    }
  }

  function openBackKeyPickerModal(slot) {
    const slotTitle = slot === "l4" ? "L4 左背键" : "R4 右背键";
    const curSingle = slot === "l4" ? state.gpdDraft.l4Key : state.gpdDraft.r4Key;
    const curCombo = slot === "l4" ? [...(state.gpdDraft.l4Combo || [])] : [...(state.gpdDraft.r4Combo || [])];
    const curDesc = resolveBackSlotLabel(curSingle, curCombo);

    activeRecordKeySet.clear();
    burstRecordKeySet.clear();
    state.backModal = {
      open: true,
      slot,
      tab: "single",
      recordingActive: false,
      recordedCodes: curCombo.length ? [...curCombo] : [],
      comboCodes: curCombo.length ? [...curCombo] : (curSingle > 0 ? [curSingle] : [])
    };

    document.getElementById("modalTitle").textContent = `配置${slotTitle}映射`;
    document.getElementById("modalSubtitle").textContent = `当前草稿：${curDesc}（选中后请点击「应用到手柄」写入 Flash）`;
    const body = document.getElementById("modalBody");

    const startLiveRecording = () => {
      activeRecordKeySet.clear();
      burstRecordKeySet.clear();
      state.backModal.recordingActive = true;
      state.backModal.recordedCodes = [];
      rpc("beginRecordBackButton").catch(() => {});
      renderModalContent();
    };

    const stopLiveRecording = () => {
      state.backModal.recordingActive = false;
      activeRecordKeySet.clear();
      rpc("cancelRecordBackButton").catch(() => {});
      renderModalContent();
    };

    const quickComboPresets = [
      { label: "Alt + F4 (关闭窗口)", codes: [0x00E2, 0x003D] },
      { label: "Alt + Tab (切换窗口)", codes: [0x00E2, 0x002B] },
      { label: "Win + D (返回桌面)", codes: [0x00E3, 0x0007] },
      { label: "Ctrl + Shift + Esc (任务管理)", codes: [0x00E0, 0x00E1, 0x0029] },
      { label: "Win + Alt + B (HDR 开关)", codes: [0x00E3, 0x00E2, 0x0005] }
    ];

    const renderQuickPresetsRow = () => `
      <div class="gpd-key-group-label" style="margin-top:8px;">掌机常用组合快捷键（一键选用）</div>
      <div class="backkey-picker-grid" style="margin-bottom:6px;">
        ${quickComboPresets.map((p, idx) => `
          <button class="pill-btn small" data-quick-back-combo="${idx}" data-focusable="true">${esc(p.label)}</button>
        `).join("")}
      </div>
    `;

    const renderModalContent = () => {
      const bm = state.backModal;
      const singleSelectedVal = curCombo.length >= 2 ? -999 : curSingle;
      const tabsHtml = `
        <div class="backkey-modal-tabs">
          <button class="pill-btn small ${bm.tab === "single" ? "active" : ""}" data-back-modal-tab="single" data-focusable="true">单键点选</button>
          <button class="pill-btn small ${bm.tab === "record" ? "active" : ""}" data-back-modal-tab="record" data-focusable="true">录制按键 / 组合键</button>
          <button class="pill-btn small ${bm.tab === "combo" ? "active" : ""}" data-back-modal-tab="combo" data-focusable="true">手动组合键</button>
        </div>
      `;

      let tabBody = "";
      if (bm.tab === "single") {
        tabBody = `
          <div class="backkey-picker-section">
            <div style="display:flex;align-items:center;justify-content:space-between;gap:8px;margin-bottom:4px;">
              <div class="gpd-key-group-label" style="margin:0;">手柄按键</div>
              <button class="pill-btn small ${singleSelectedVal === 0 ? "active" : ""}" data-pick-back-key="0" data-pick-slot="${slot}" data-focusable="true">恢复原厂 / 清空背键 (NC)</button>
            </div>
            <div class="backkey-picker-grid">
              ${GPD_BACK_GAMEPAD_OPTIONS.map((opt) => `
                <button class="pill-btn small ${singleSelectedVal === opt.value ? "active" : ""}" data-pick-back-key="${opt.value}" data-pick-slot="${slot}" data-focusable="true">${esc(opt.label)}</button>
              `).join("")}
            </div>
          </div>
          ${GPD_FULL_KEYBOARD_GROUPS.map((grp) => `
            <div class="backkey-picker-section">
              <div class="gpd-key-group-label">${esc(grp.title)}</div>
              <div class="full-kb-grid">
                ${grp.keys.map((opt) => `
                  <button class="pill-btn small kb-key-btn ${opt.special ? "is-special-fn" : ""} ${singleSelectedVal === opt.value ? "active" : ""}" data-pick-back-key="${opt.value}" data-pick-slot="${slot}" data-focusable="true">${esc(opt.label)}</button>
                `).join("")}
              </div>
            </div>
          `).join("")}
        `;
      } else if (bm.tab === "record") {
        const recChips = bm.recordedCodes.length
          ? bm.recordedCodes.map((c) => `<span class="combo-chip-pill">${esc(resolveShortHidLabel(c))}</span>`).join(`<span class="keycap-plus">+</span>`)
          : `<span style="font-size:12px;color:var(--text-muted);">${bm.recordingActive ? "等待按键中：可直接同时按下手柄键或键盘组合键..." : "点击下方「开始录制」，按下单键或最多 4 个组合键后松开"}</span>`;
        tabBody = `
          <div class="backkey-picker-section">
            <div class="gpd-key-group-label">实时录制手柄组合或键盘快捷键（最多 4 键）</div>
            <div id="recordStageBox" class="record-stage-box ${bm.recordingActive ? "recording" : ""}">
              <div class="combo-preview-bar">${recChips}</div>
              <div style="font-size:11px;color:${bm.recordingActive ? "#8dc7ff" : "var(--text-muted)"};">
                ${bm.recordingActive ? "● 正在监听物理手柄与键盘输入（按下全部目标键后松开即可自动完成）" : (bm.recordedCodes.length ? `已捕获 ${bm.recordedCodes.length} 键，点击右侧按钮确认使用` : "支持手柄按键/扳机与全键盘按键自由录制")}
              </div>
            </div>
            <div style="display:flex;gap:8px;justify-content:flex-end;flex-wrap:wrap;margin-top:6px;">
              <button id="btnToggleBackRecord" class="btn btn-sm ${bm.recordingActive ? "btn-armed-danger" : ""}" data-focusable="true">${bm.recordingActive ? "停止录制" : (bm.recordedCodes.length ? "重新录制" : "开始录制")}</button>
              <button id="btnApplyRecordedBack" class="btn btn-sm btn-primary" data-focusable="true" ${bm.recordedCodes.length ? "" : "disabled"}>确认录制结果 (${bm.recordedCodes.length} 键)</button>
            </div>
            ${renderQuickPresetsRow()}
          </div>
        `;
      } else {
        const cList = bm.comboCodes || [];
        const comboChips = cList.length
          ? cList.map((c, idx) => `<button class="combo-chip-pill interactive" data-combo-remove-idx="${idx}" title="点击移除" data-focusable="true">${esc(resolveShortHidLabel(c))} ×</button>`).join(`<span class="keycap-plus">+</span>`)
          : `<span style="font-size:11.5px;color:var(--text-muted);">依次点选下方手柄键或全键盘按键，自由拼接最多 4 键组合宏</span>`;
        tabBody = `
          <div class="backkey-picker-section">
            <div class="gpd-key-group-label">自由组合构建器（已选 ${cList.length}/4 键）</div>
            <div id="comboPreviewBar" class="combo-preview-bar">${comboChips}</div>
            <div style="display:flex;gap:8px;justify-content:flex-end;margin-bottom:4px;">
              <button id="btnClearManualCombo" class="btn btn-sm" data-focusable="true" ${cList.length ? "" : "disabled"}>清空已选</button>
              <button id="btnApplyManualCombo" class="btn btn-sm btn-primary" data-focusable="true" ${cList.length ? "" : "disabled"}>确认组合 (${cList.length} 键)</button>
            </div>
            ${renderQuickPresetsRow()}
            <div class="gpd-key-group-label">手柄按键</div>
            <div class="backkey-picker-grid">
              ${GPD_BACK_GAMEPAD_OPTIONS.map((opt) => `
                <button class="pill-btn small ${cList.includes(opt.value) ? "active" : ""}" data-combo-toggle-code="${opt.value}" data-focusable="true">${esc(opt.label)}</button>
              `).join("")}
            </div>
            ${GPD_FULL_KEYBOARD_GROUPS.map((grp) => `
              <div class="gpd-key-group-label" style="margin-top:6px;">${esc(grp.title)}</div>
              <div class="full-kb-grid">
                ${grp.keys.map((opt) => `
                  <button class="pill-btn small kb-key-btn ${opt.special ? "is-special-fn" : ""} ${cList.includes(opt.value) ? "active" : ""}" data-combo-toggle-code="${opt.value}" data-focusable="true">${esc(opt.label)}</button>
                `).join("")}
              </div>
            `).join("")}
          </div>
        `;
      }

      body.innerHTML = tabsHtml + tabBody;

      body.querySelectorAll("[data-back-modal-tab]").forEach((btn) => {
        btn.addEventListener("click", () => {
          const nextTab = btn.dataset.backModalTab;
          if (!nextTab || nextTab === bm.tab) return;
          if (bm.recordingActive) {
            bm.recordingActive = false;
            rpc("cancelRecordBackButton").catch(() => {});
          }
          bm.tab = nextTab;
          if (nextTab === "record") {
            startLiveRecording();
          } else {
            renderModalContent();
          }
        });
      });

      body.querySelectorAll("[data-pick-back-key]").forEach((btn) => {
        btn.addEventListener("click", () => {
          applyBackSlotSingle(slot, Number(btn.dataset.pickBackKey));
        });
      });

      body.querySelectorAll("[data-quick-back-combo]").forEach((btn) => {
        btn.addEventListener("click", () => {
          const preset = quickComboPresets[Number(btn.dataset.quickBackCombo)];
          if (preset?.codes?.length) {
            applyBackSlotCombo(slot, preset.codes);
          }
        });
      });

      document.getElementById("btnToggleBackRecord")?.addEventListener("click", () => {
        if (state.backModal.recordingActive) stopLiveRecording();
        else startLiveRecording();
      });
      document.getElementById("btnApplyRecordedBack")?.addEventListener("click", () => {
        if (state.backModal.recordedCodes.length) {
          applyBackSlotCombo(slot, state.backModal.recordedCodes);
        }
      });

      body.querySelectorAll("[data-combo-remove-idx]").forEach((btn) => {
        btn.addEventListener("click", () => {
          const idx = Number(btn.dataset.comboRemoveIdx);
          if (idx >= 0 && idx < bm.comboCodes.length) {
            bm.comboCodes.splice(idx, 1);
            renderModalContent();
          }
        });
      });

      body.querySelectorAll("[data-combo-toggle-code]").forEach((btn) => {
        btn.addEventListener("click", () => {
          const code = Number(btn.dataset.comboToggleCode);
          const pos = bm.comboCodes.indexOf(code);
          if (pos >= 0) {
            bm.comboCodes.splice(pos, 1);
          } else if (bm.comboCodes.length < 4) {
            bm.comboCodes = normalizeComboCodesList([...bm.comboCodes, code]);
          } else {
            showToast("单个背键最多支持 4 键同时触发", "warn");
          }
          renderModalContent();
        });
      });

      document.getElementById("btnClearManualCombo")?.addEventListener("click", () => {
        bm.comboCodes = [];
        renderModalContent();
      });
      document.getElementById("btnApplyManualCombo")?.addEventListener("click", () => {
        if (bm.comboCodes.length) {
          applyBackSlotCombo(slot, bm.comboCodes);
        }
      });

      localizeSubtree(document.getElementById("modalBackdrop"));
      applySpatialFocus();
    };

    window.__hoRefreshBackModal = renderModalContent;
    document.getElementById("modalBackdrop").classList.remove("hidden");
    state.focusIndex = 0;
    renderModalContent();
  }

  function comboRecordButton(target) {
    return ({ console: "btnRecordConsoleCombo", qam: "btnRecordQamCombo", osd: "btnRecordOsdCombo", insert: "btnRecordInsCombo", mouse: "btnRecordMouseCombo" })[target];
  }

  function cancelComboRecord() {
    const recordingId = state.recordingId;
    state.recordingId = null;
    state.recordingTarget = null;
    if (!recordingId) return Promise.resolve();
    return rpc("cancelRecordGamepadCombo", { recordingId }, 2500).catch(() => {});
  }

  async function startRecordCombo(target, { quiet = false } = {}) {
    if (state.recordingTarget === target) {
      await cancelComboRecord();
      render();
      showToast("已取消组合键录制", "info");
      return;
    }
    if (state.recordingId) await cancelComboRecord();
    const recordingId = crypto.randomUUID();
    state.recordingId = recordingId;
    state.recordingTarget = target;
    render();
    try {
      await rpc("beginRecordGamepadCombo", { recordingId }, 2500);
      if (state.recordingId === recordingId && !quiet) showToast("请在手柄上同时按下目标组合键后松开", "info");
    } catch (err) {
      if (state.recordingId !== recordingId) return;
      await cancelComboRecord();
      render();
      showToast(err.message, "error");
    }
  }

  window.addEventListener("pagehide", cancelComboRecord);
  window.addEventListener("blur", () => {
    if (state.recordingId) {
      cancelComboRecord();
      render();
    }
  });
  document.addEventListener("visibilitychange", () => {
    if (document.hidden && state.recordingId) {
      cancelComboRecord();
      render();
    }
  });

  async function clearGamepadCombo(target) {
    if (!state.snapshot?.settings) return;
    if (state.recordingTarget === target) await cancelComboRecord();
    const next = { ...state.snapshot.settings };
    const labels = {
      console: "打开主界面",
      qam: "呼出快捷侧栏",
      osd: "切换帧率悬浮窗",
      mouse: "手柄鼠标模式",
      insert: "呼出超分菜单"
    };
    if (target === "console") next.consoleGamepadCombo = { buttons: [] };
    else if (target === "qam") next.qamGamepadCombo = { buttons: [] };
    else if (target === "osd") next.osdGamepadCombo = { buttons: [] };
    else if (target === "mouse") next.mouseModeGamepadCombo = { buttons: [] };
    else if (target === "insert") next.insertGamepadCombo = { buttons: [] };
    await rpc("saveSettings", next);
    const backHint = next.enableBackButtonHotkeys && target !== "mouse"
      ? "（若背键仍触发 F14/F15，请关闭上方「接管背键 F14–F16」开关，或点击「应用到手柄」以新版 V2 协议重写背键）"
      : "";
    showToast(`已取消「${labels[target] || target}」手柄快捷键${backHint}`, "info");
  }

  async function finishGamepadComboRecord(buttons) {
    const target = state.recordingTarget;
    state.recordingTarget = null;
    state.recordingId = null;
    if (target === "qam" && state.learningQamKey) {
      if (buttons?.length === 1) {
        // 单键不合格：键盘学习和倒计时继续，手柄重新开始录制。
        showToast("手柄请至少同时按下 2 个按键（如 View + RB）", "warn");
        startRecordCombo("qam", { quiet: true });
        return;
      }
      // 手柄组合先到（或手柄录制结束）：结束同时进行的键盘学习，不再提示“已取消”。
      stopLearnQamCountdown();
      state.qamLearnSilentCancel = true;
      rpc("cancelLearnQamKey").catch(() => {});
    }
    if (target && !buttons) {
      render();
      showToast("手柄组合键录制超时", "warn");
      return;
    }
    if (target && buttons?.length && buttons.length < 2) {
      render();
      showToast("为避免占用游戏内单键（如 Start/A/B），全局快捷键请至少同时按下 2 个按键组合", "warn");
      return;
    }
    if (target && buttons?.length >= 2 && state.snapshot?.settings) {
      const next = { ...state.snapshot.settings };
      if (target === "console") next.consoleGamepadCombo = { buttons };
      else if (target === "qam") next.qamGamepadCombo = { buttons };
      else if (target === "osd") next.osdGamepadCombo = { buttons };
      else if (target === "mouse") next.mouseModeGamepadCombo = { buttons };
      else if (target === "insert") next.insertGamepadCombo = { buttons };
      try {
        await rpc("saveSettings", next);
        showToast(`已保存手柄组合键：${buttons.join(" + ")}`, "success");
      } catch (err) {
        render();
        showToast(err.message, "warn");
      }
    } else {
      render();
    }
  }

  // ---------------- Spatial Controller & Keyboard Navigation ----------------
  function getFocusableItems() {
    const modal = document.getElementById("modalBackdrop");
    const gbSheet = IS_GAMEBAR ? document.getElementById("gbSheet") : null;
    const root = gbSheet || (modal && !modal.classList.contains("hidden") ? modal : document);
    return Array.from(root.querySelectorAll('[data-focusable="true"]')).filter((el) => {
      if (el.disabled || el.offsetParent === null) return false;
      const rect = el.getBoundingClientRect();
      return rect.width > 0 && rect.height > 0;
    });
  }

  function applySpatialFocus(shouldScroll = false) {
    document.querySelectorAll(".gp-focused").forEach((el) => el.classList.remove("gp-focused"));
    const items = getFocusableItems();
    if (!items.length) return;
    if (state.focusIndex >= items.length) state.focusIndex = 0;
    if (state.focusIndex < 0) state.focusIndex = items.length - 1;
    const target = items[state.focusIndex];
    target.classList.add("gp-focused");
    if (shouldScroll) {
      target.scrollIntoView({ block: "nearest", inline: "nearest" });
    }
  }

  function restoreLosslessTileFocus(modal) {
    if (!IS_GAMEBAR || !modal.querySelector("[data-ls-retry]")) return;
    const index = getFocusableItems().findIndex(el => el.dataset.lsToggle);
    if (index >= 0) state.focusIndex = index;
  }

  function moveSpatial(dir) {
    state.lastInputModality = "gamepad";
    const items = getFocusableItems();
    if (!items.length) return;

    const curr = items[state.focusIndex] || items[0];
    if (curr.dataset?.vslider && (dir === "UP" || dir === "DOWN")) {
      // 竖向滑条：上/下调节数值，左右才离开
      const range = curr.querySelector("input[type=range]");
      if (range && !range.disabled) {
        const next = Number(range.value) + (dir === "UP" ? 5 : -5);
        const v = Math.max(Number(range.min), Math.min(100, next));
        range.value = String(v);
        range.dispatchEvent(new Event("input", { bubbles: true }));
        range.dispatchEvent(new Event("change", { bubbles: true }));
      }
      return;
    }
    const cr = curr.getBoundingClientRect();
    const cx = cr.left + cr.width / 2;
    const cy = cr.top + cr.height / 2;

    if (dir === "UP" || dir === "DOWN") {
      const inQamBody = IS_QAM && !IS_GAMEBAR && cx > 52;
      const candidates = [];
      items.forEach((cand, idx) => {
        if (idx === state.focusIndex) return;
        const r = cand.getBoundingClientRect();
        const x = r.left + r.width / 2;
        const y = r.top + r.height / 2;
        const dy = y - cy;
        if (dir === "DOWN" && dy <= 8) return;
        if (dir === "UP" && dy >= -8) return;
        const dx = Math.abs(x - cx);
        candidates.push({
          idx,
          samePane: !inQamBody || x > 52,
          score: Math.abs(dy) * 2.2 + dx * 0.75
        });
      });

      const paneCandidates = candidates.filter((c) => c.samePane);
      const pool = paneCandidates.length ? paneCandidates : candidates;
      if (pool.length) {
        pool.sort((a, b) => a.score - b.score);
        state.focusIndex = pool[0].idx;
      } else {
        state.focusIndex = dir === "DOWN" ? 0 : items.length - 1;
      }
      applySpatialFocus(true);
      return;
    }

    const rowTolerance = Math.max(cr.height, 28) * 0.9;
    let sameRowBest = -1;
    let sameRowScore = Infinity;
    let anyBest = -1;
    let anyScore = Infinity;

    items.forEach((cand, idx) => {
      if (idx === state.focusIndex) return;
      const r = cand.getBoundingClientRect();
      const x = r.left + r.width / 2;
      const y = r.top + r.height / 2;
      const dx = x - cx;
      const dy = Math.abs(y - cy);
      if (dir === "RIGHT" && dx <= 4) return;
      if (dir === "LEFT" && dx >= -4) return;
      const score = Math.abs(dx) + dy * 2.4;
      if (dy <= rowTolerance && score < sameRowScore) {
        sameRowScore = score;
        sameRowBest = idx;
      }
      if (score < anyScore) {
        anyScore = score;
        anyBest = idx;
      }
    });

    const bestIdx = sameRowBest !== -1 ? sameRowBest : anyBest;
    if (bestIdx !== -1) state.focusIndex = bestIdx;
    else state.focusIndex = (state.focusIndex + (dir === "RIGHT" ? 1 : -1) + items.length) % items.length;
    applySpatialFocus(true);
  }

  function handleGamepadAction(action) {
    state.lastInputModality = "gamepad";
    const modal = document.getElementById("modalBackdrop");
    const modalOpen = modal && !modal.classList.contains("hidden");

    switch (action) {
      case "UP":
      case "DOWN":
      case "LEFT":
      case "RIGHT":
        if (!modalOpen && state.activePluginId && document.getElementById("activePluginFrame")) {
          forwardGamepadToPluginFrame(action);
        } else {
          moveSpatial(action);
        }
        break;
      case "A": {
        if (!modalOpen && state.activePluginId && document.getElementById("activePluginFrame")) {
          forwardGamepadToPluginFrame("A");
        } else {
          const items = getFocusableItems();
          items[state.focusIndex]?.click();
        }
        break;
      }
      case "B":
        if (msHandleBack()) break;
        if (modalOpen) {
          if (state.backModal.open) {
            cleanupBackModal();
          } else {
            modal.classList.add("hidden");
            restoreLosslessTileFocus(modal);
          }
          applySpatialFocus();
        } else if (state.mirrorDropdownOpen) {
          state.mirrorDropdownOpen = false;
          render();
        } else if (state.activePluginId) {
          state.activePluginId = null;
          state.focusIndex = 0;
          render();
        } else if (!IS_QAM && state.tab === "plugins") {
          state.tab = "handheld";
          state.focusIndex = 0;
          render();
        } else if (!IS_QAM && state.tab === "opti" && state.optiSubTab === "library") {
          state.optiSubTab = "tune";
          state.focusIndex = 0;
          render();
        } else if (state.advancedOpen && !IS_QAM) {
          state.advancedOpen = false;
          render();
        } else if (IS_QAM && state.qamTab === "opti" && state.qamOptiSubView === "games") {
          state.qamOptiSubView = "tune";
          state.focusIndex = 0;
          render();
        } else if (IS_GAMEBAR) {
          if (state.qamTab !== "home") gamebarGoHome();
        } else if (IS_QAM) {
          rpc("hideQam");
        }
        break;
      case "X":
        if (IS_GAMEBAR && state.qamTab === "screens") { if (!msState().sheet) msFlashFocused(); break; }
        if (!modalOpen && ((state.tab === "opti" && state.optiSubTab === "tune") || (IS_QAM && state.qamTab === "opti"))) {
          executeInject(false);
        }
        break;
      case "Y":
        if (IS_GAMEBAR && state.qamTab === "screens") { if (!msState().sheet) msRefreshNow(); break; }
        if (!modalOpen) rpc("sendInsertKey");
        break;
      case "LB":
      case "RB":
        if (!modalOpen && !(IS_GAMEBAR && msState().sheet)) {
          const step = action === "RB" ? 1 : -1;
          if (IS_GAMEBAR) {
            if (!QAM_TABS.includes(state.qamTab)) break;
            state.activePluginId = null;
            state.qamTab = QAM_TABS[(QAM_TABS.indexOf(state.qamTab) + step + QAM_TABS.length) % QAM_TABS.length];
            state.focusIndex = 0;
          } else if (IS_QAM) {
            state.qamTab = QAM_TABS[(QAM_TABS.indexOf(state.qamTab) + step + QAM_TABS.length) % QAM_TABS.length];
            state.focusIndex = Math.max(0, QAM_TABS.indexOf(state.qamTab));
          } else {
            state.tab = CONSOLE_TABS[(CONSOLE_TABS.indexOf(state.tab) + step + CONSOLE_TABS.length) % CONSOLE_TABS.length];
            state.focusIndex = Math.max(0, CONSOLE_TABS.indexOf(state.tab));
          }
          render();
        }
        break;
      case "START":
        if (IS_QAM) rpc("showConsole");
        break;
    }
  }

  // ---------------- Global Static Listeners & Boot ----------------
  document.querySelectorAll(".tab-btn").forEach((btn) => {
    btn.addEventListener("click", () => {
      state.tab = btn.dataset.nav || "handheld";
      state.activePluginId = null;
      state.focusIndex = Math.max(0, CONSOLE_TABS.indexOf(state.tab));
      render();
    });
  });

  document.querySelectorAll(".qam-rail-btn").forEach((btn) => {
    btn.addEventListener("click", () => {
      state.qamTab = btn.dataset.qamTab || "handheld";
      if (state.qamTab !== "opti") {
        state.qamOptiSubView = "tune";
      }
      if (state.qamTab !== "plugins") {
        state.activePluginId = null;
      }
      state.focusIndex = 0;
      render();
    });
  });

  document.getElementById("topApuChip")?.addEventListener("click", () => {
    state.tab = "monitor";
    state.focusIndex = Math.max(0, CONSOLE_TABS.indexOf("monitor"));
    render();
  });

  document.getElementById("topSysChip")?.addEventListener("click", () => {
    state.tab = "handheld";
    state.focusIndex = 0;
    render();
  });

  document.getElementById("btnLayoutSwitch")?.addEventListener("click", async () => {
    const cur = state.snapshot?.settings?.uiLayout || document.body.dataset.layout || "bento";
    const next = cur === "cockpit" ? "bento" : "cockpit";
    syncLayoutDom(next);
    if (state.snapshot?.settings) state.snapshot.settings.uiLayout = next;
    render();
    await rpc("setUiLayout", { layout: next });
    const meta = UI_LAYOUTS.find((l) => l.id === next);
    showToast(`已切换布局风格：${meta?.label || next}`, "info");
  });

  document.getElementById("btnThemeSwitch")?.addEventListener("click", async () => {
    const cur = state.snapshot?.settings?.uiTheme || document.body.dataset.theme || "aurora";
    const idx = UI_THEMES.findIndex((t) => t.id === cur);
    const next = UI_THEMES[(idx + 1) % UI_THEMES.length];
    syncThemeDom(next.id);
    if (state.snapshot?.settings) state.snapshot.settings.uiTheme = next.id;
    render();
    pushThemeToActivePluginFrame();
    await rpc("setUiTheme", { theme: next.id });
    showToast(`已切换界面皮肤：${next.label}`, "info");
  });

  function renderAppUpdateModalBody() {
    const modal = document.getElementById("modalBackdrop");
    const title = document.getElementById("modalTitle");
    const sub = document.getElementById("modalSubtitle");
    const body = document.getElementById("modalBody");
    if (!modal || !title || !sub || !body) return;

    const curVer = state.snapshot?.appVersion || "0.6.3";
    const upd = state.snapshot?.latestUpdate;
    const hasUpd = !!(upd && upd.hasUpdate);
    const prog = state.appUpdateProgress;
    const includePre = !!state.appUpdateIncludePrerelease;

    title.textContent = "AllyDeck 在线检查与自我更新";
    sub.textContent = `当前版本 v${curVer} · GitHub Releases 安全更新通道（支持镜像加速与 SHA-256 校验）`;

    body.innerHTML = `
      <div class="update-modal-layout">
        <div class="plugin-detail-head">
          <span class="hh-card-badge">当前版本：v${esc(curVer)}</span>
          ${upd ? `<span class="hh-card-badge ${hasUpd ? "live" : ""}">${hasUpd ? `发现新版：v${esc(upd.latestVersion)}${upd.isPrerelease ? " (测试版)" : ""}` : `最新版本：v${esc(upd.latestVersion)}（已是最新）`}</span>` : `<span class="hh-card-badge">尚未检查</span>`}
          <button id="btnModalTogglePre" class="pill-btn small ${includePre ? "active" : ""}" data-focusable="true">${includePre ? "通道：含测试版 (-rc)" : "通道：仅正式版"}</button>
        </div>

        <div id="appUpdateModalProg" class="plugin-dl-banner ${prog ? "" : "hidden"}">
          ${prog ? (prog.status === "applying" ? "SHA-256 校验通过，正在重启原地更新..." : `正在下载 v${esc(prog.version)} · ${Math.round(prog.percent || 0)}%`) : ""}
        </div>

        ${upd?.releaseNotes ? `
          <div class="update-notes-card">
            <div class="update-notes-title">${esc(upd.title || `v${upd.latestVersion}`)} 更新说明</div>
            <pre class="update-notes-pre">${esc(upd.releaseNotes)}</pre>
          </div>
        ` : `
          <div class="update-notes-card">
            <div class="cw-row-sub">点击下方「立即检查更新」即可获取最新版本；如需切换下载加速线路，可前往「设置 → 更新与诊断」配置全局镜像。</div>
          </div>
        `}

        <div class="update-modal-footer">
          <button id="btnModalCheckAppUpdate" class="btn" data-focusable="true" ${state.appUpdateChecking ? "disabled" : ""}>${state.appUpdateChecking ? "检查中..." : "立即检查更新"}</button>
          ${hasUpd && upd.downloadUrl && canSelfUpdateApp() ? `<button id="btnModalApplyAppUpdate" class="btn btn-primary" data-focusable="true" ${prog ? "disabled" : ""}>${prog ? "更新中..." : `一键下载并更新 v${esc(upd.latestVersion)}`}</button>` : ""}
          <button id="btnModalOpenReleases" class="btn" data-focusable="true">前往 Release 页面 ↗</button>
        </div>
      </div>
    `;
    body.scrollTop = 0;
    localizeSubtree(modal);

    document.getElementById("btnModalTogglePre")?.addEventListener("click", async () => {
      state.appUpdateIncludePrerelease = !state.appUpdateIncludePrerelease;
      renderAppUpdateModalBody();
      await runAppUpdateCheck(true);
    });
    document.getElementById("btnModalCheckAppUpdate")?.addEventListener("click", () => runAppUpdateCheck(true));
    document.getElementById("btnModalApplyAppUpdate")?.addEventListener("click", async () => {
      if (state.appUpdateProgress) return;
      const upd = state.snapshot?.latestUpdate;
      const targetVer = upd?.latestVersion || "";
      state.appUpdateProgress = { version: targetVer, percent: 0, status: "downloading" };
      syncTopAppVersionChip();
      renderAppUpdateModalBody();
      showToast(
        targetVer
          ? `已在后台开始下载 v${targetVer}，下载期间可自由切换页面`
          : "已在后台开始下载更新，下载期间可自由切换页面",
        "info"
      );
      try {
        const res = await rpc("downloadAndApplyAppUpdate", { includePrerelease: !!state.appUpdateIncludePrerelease });
        if (res && res.ok === false) {
          state.appUpdateProgress = null;
          syncTopAppVersionChip();
          renderAppUpdateModalBody();
        }
        showToast(res?.message || "正在重启并应用更新...", res?.ok ? "success" : "warn");
      } catch (err) {
        state.appUpdateProgress = null;
        syncTopAppVersionChip();
        showToast(err.message || "下载或应用更新失败", "error");
        renderAppUpdateModalBody();
      }
    });
    document.getElementById("btnModalOpenReleases")?.addEventListener("click", async () => {
      const url = state.snapshot?.latestUpdate?.htmlUrl || "https://github.com/davidd4242/AllyDeck/releases";
      try { await rpc("openExternalUrl", { url }); } catch (err) { showToast(err.message, "error"); }
    });
  }

  async function runAppUpdateCheck(refreshModal = false) {
    if (state.appUpdateChecking) return;
    state.appUpdateChecking = true;
    if (refreshModal) renderAppUpdateModalBody();
    else render();
    try {
      const res = await rpc("checkAppUpdate", { includePrerelease: !!state.appUpdateIncludePrerelease });
      if (res?.update && state.snapshot) {
        state.snapshot.latestUpdate = res.update;
      }
      showToast(res?.message || "检查更新完成", res?.update?.hasUpdate ? "success" : "info");
    } catch (err) {
      showToast(err.message || "检查更新失败", "error");
    } finally {
      state.appUpdateChecking = false;
      render();
      if (refreshModal) renderAppUpdateModalBody();
    }
  }

  function openCustomRtssModal() {
    const modal = document.getElementById("modalBackdrop");
    if (!modal) return;
    const sysNow = state.snapshot?.systemControl || {};
    const curRaw = Number(sysNow.rtssFpsLimit ?? state.snapshot?.settings?.rtssFpsLimit ?? 0);
    let val = curRaw >= 15 && curRaw <= 300 ? curRaw : 60;

    const applyLimit = async (targetLimit) => {
      const lim = targetLimit <= 0 ? 0 : Math.min(300, Math.max(15, Math.round(targetLimit)));
      if (lim > 0 && sysNow.rtssInstalled && !sysNow.rtssRunning) {
        showToast("正在自动启动 RTSS 并应用全局锁帧...", "info");
      }
      try {
        const res = await rpc("setRtssFpsLimit", { limit: lim, allowInstall: false });
        showToast(
          res?.message || (lim > 0 ? `已开启 RTSS 全局锁帧：${lim} FPS` : "已关闭 RTSS 全局锁帧"),
          res?.ok ? "success" : "warn"
        );
        if (res?.ok) {
          modal.classList.add("hidden");
          applySpatialFocus();
        }
      } catch (err) {
        showToast(err.message || "设置 RTSS 锁帧失败", "error");
      }
    };

    const quickList = [30, 36, 40, 45, 48, 50, 60, 72, 75, 80, 90, 100, 116, 120, 144];

    document.getElementById("modalTitle").textContent = "自定义 RTSS 锁帧";
    document.getElementById("modalSubtitle").textContent = "输入或拖动 15–300 FPS 任意上限，通过 RTSS 实时写入全局配置，无需重启游戏";
    const body = document.getElementById("modalBody");
    body.innerHTML = `
      <div class="rtss-custom-modal">
        <div class="rtss-custom-hero">
          <button id="btnRtssDec5" class="step-btn" data-focusable="true">−5</button>
          <button id="btnRtssDec1" class="step-btn" data-focusable="true">−1</button>
          <div class="rtss-custom-num-wrap">
            <input id="inpRtssCustomVal" class="rtss-custom-input" type="number" min="15" max="300" step="1" value="${val}" />
            <span class="rtss-custom-unit">FPS</span>
          </div>
          <button id="btnRtssInc1" class="step-btn" data-focusable="true">+1</button>
          <button id="btnRtssInc5" class="step-btn" data-focusable="true">+5</button>
        </div>

        <div class="rtss-custom-slider-wrap">
          <span>15</span>
          <input id="rngRtssCustomVal" class="hh-range" type="range" min="15" max="300" step="1" value="${val}" style="flex:1;" />
          <span>300</span>
        </div>

        <div class="rtss-custom-chips">
          ${quickList.map((n) => `
            <button class="pill-btn small ${val === n ? "active" : ""}" data-rtss-chip="${n}" data-focusable="true">${n}</button>
          `).join("")}
        </div>

        <div class="custom-app-modal-foot">
          <button id="btnRtssUnlimited" class="btn btn-sm" data-focusable="true">不限帧 (0)</button>
          <div style="display:flex;gap:8px;align-items:center;">
            <button id="btnRtssCancel" class="btn btn-sm" data-focusable="true">取消</button>
            <button id="btnRtssApply" class="btn btn-sm btn-primary" data-focusable="true">应用锁帧</button>
          </div>
        </div>
      </div>
    `;

    const inp = body.querySelector("#inpRtssCustomVal");
    const rng = body.querySelector("#rngRtssCustomVal");
    const syncUi = (next, updateInput = true) => {
      val = Math.min(300, Math.max(15, Math.round(next)));
      if (updateInput && inp) inp.value = String(val);
      if (rng) rng.value = String(val);
      body.querySelectorAll("[data-rtss-chip]").forEach((c) => {
        c.classList.toggle("active", Number(c.dataset.rtssChip) === val);
      });
    };

    body.querySelector("#btnRtssDec5")?.addEventListener("click", () => syncUi(val - 5));
    body.querySelector("#btnRtssDec1")?.addEventListener("click", () => syncUi(val - 1));
    body.querySelector("#btnRtssInc1")?.addEventListener("click", () => syncUi(val + 1));
    body.querySelector("#btnRtssInc5")?.addEventListener("click", () => syncUi(val + 5));
    rng?.addEventListener("input", () => syncUi(Number(rng.value)));
    inp?.addEventListener("input", () => {
      const parsed = Number(inp.value);
      if (Number.isFinite(parsed) && parsed >= 15 && parsed <= 300) {
        syncUi(parsed, false);
      }
    });
    inp?.addEventListener("keydown", (e) => {
      if (e.key === "Enter") {
        e.preventDefault();
        const parsed = Number(inp.value);
        applyLimit(Number.isFinite(parsed) && parsed > 0 ? parsed : val);
      }
    });
    body.querySelectorAll("[data-rtss-chip]").forEach((c) => {
      c.addEventListener("click", () => syncUi(Number(c.dataset.rtssChip)));
    });
    body.querySelector("#btnRtssUnlimited")?.addEventListener("click", () => applyLimit(0));
    body.querySelector("#btnRtssCancel")?.addEventListener("click", () => {
      modal.classList.add("hidden");
      applySpatialFocus();
    });
    body.querySelector("#btnRtssApply")?.addEventListener("click", () => {
      const parsed = Number(inp?.value);
      applyLimit(Number.isFinite(parsed) && parsed >= 15 ? parsed : val);
    });

    localizeSubtree(modal);
    modal.classList.remove("hidden");
  }

  function openCustomActionsModal() {
    const modal = document.getElementById("modalBackdrop");
    if (!modal) return;
    const saved = state.snapshot?.settings?.customQuickActions || [];
    let draft = saved.map((a) => ({
      id: a.id || "",
      name: a.name || "",
      path: a.path || "",
      arguments: a.arguments || ""
    }));
    if (draft.length === 0) {
      draft.push({ id: "", name: "", path: "", arguments: "" });
    }

    const renderBody = () => {
      document.getElementById("modalTitle").textContent = "自定义快捷程序";
      document.getElementById("modalSubtitle").textContent = "最多添加 4 个常用程序（.exe / .lnk / 脚本 / 协议 URI），主控与侧栏同步生效";
      const body = document.getElementById("modalBody");
      body.innerHTML = `
        <div class="custom-app-modal-list">
          ${draft.map((item, idx) => `
            <div class="custom-app-modal-row" data-ca-idx="${idx}">
              <div class="custom-app-modal-top">
                <span class="custom-app-slot-tag">#${idx + 1}</span>
                <input class="hh-input custom-app-name-inp" data-ca-field="name" data-ca-idx="${idx}" maxlength="18" placeholder="按钮名称（如 记事本 / 浏览器）" value="${esc(item.name)}" />
                <button class="btn btn-sm" data-ca-test="${idx}" data-focusable="true" title="立即试运行该程序">试运行</button>
                <button class="btn btn-sm custom-app-del-btn" data-ca-del="${idx}" data-focusable="true">删除</button>
              </div>
              <div class="custom-app-modal-path">
                <input class="hh-input custom-app-path-inp" data-ca-field="path" data-ca-idx="${idx}" placeholder="程序路径（.exe / .lnk / .bat）或协议（如 ms-settings:）" value="${esc(item.path)}" />
                <button class="btn btn-sm btn-primary" data-ca-browse="${idx}" data-focusable="true">浏览...</button>
              </div>
              <div class="custom-app-modal-args">
                <input class="hh-input custom-app-args-inp" data-ca-field="arguments" data-ca-idx="${idx}" placeholder="启动参数（可选，如 --fullscreen）" value="${esc(item.arguments)}" />
              </div>
            </div>
          `).join("")}
        </div>
        <div class="custom-app-modal-foot">
          <button id="btnCustomAppAdd" class="btn btn-sm" data-focusable="true" ${draft.length >= 4 ? "disabled" : ""}>+ 添加程序 (${draft.length}/4)</button>
          <div style="display:flex;gap:8px;align-items:center;">
            <button id="btnCustomAppCancel" class="btn btn-sm" data-focusable="true">取消</button>
            <button id="btnCustomAppSave" class="btn btn-sm btn-primary" data-focusable="true">保存生效</button>
          </div>
        </div>
      `;

      body.querySelectorAll("[data-ca-field]").forEach((inp) => {
        inp.addEventListener("input", () => {
          const i = Number(inp.dataset.caIdx);
          const f = inp.dataset.caField;
          if (draft[i]) draft[i][f] = inp.value;
        });
      });

      body.querySelectorAll("[data-ca-browse]").forEach((btn) => {
        btn.addEventListener("click", async () => {
          const i = Number(btn.dataset.caBrowse);
          try {
            const res = await rpc("pickCustomActionFile", {});
            if (res?.ok && res.path && draft[i]) {
              draft[i].path = res.path;
              if (!draft[i].name.trim() && res.suggestedName) {
                draft[i].name = res.suggestedName;
              }
              renderBody();
            }
          } catch (err) {
            showToast(err.message || "打开文件选择器失败", "error");
          }
        });
      });

      body.querySelectorAll("[data-ca-test]").forEach((btn) => {
        btn.addEventListener("click", async () => {
          const i = Number(btn.dataset.caTest);
          const item = draft[i];
          if (!item?.path?.trim()) {
            showToast("请先选择或填写程序路径", "warn");
            return;
          }
          try {
            const res = await rpc("launchCustomAction", {
              path: item.path.trim(),
              arguments: (item.arguments || "").trim(),
              fromQam: false
            });
            showToast(res?.message || "已启动程序", "success");
          } catch (err) {
            showToast(err.message || "启动失败", "error");
          }
        });
      });

      body.querySelectorAll("[data-ca-del]").forEach((btn) => {
        btn.addEventListener("click", () => {
          const i = Number(btn.dataset.caDel);
          draft.splice(i, 1);
          renderBody();
        });
      });

      body.querySelector("#btnCustomAppAdd")?.addEventListener("click", () => {
        if (draft.length >= 4) return;
        draft.push({ id: "", name: "", path: "", arguments: "" });
        renderBody();
      });

      body.querySelector("#btnCustomAppCancel")?.addEventListener("click", () => {
        modal.classList.add("hidden");
        applySpatialFocus();
      });

      body.querySelector("#btnCustomAppSave")?.addEventListener("click", async () => {
        const cleaned = draft
          .map((item) => ({
            id: (item.id || "").trim(),
            name: (item.name || "").trim(),
            path: (item.path || "").trim(),
            arguments: (item.arguments || "").trim()
          }))
          .filter((item) => item.path.length > 0);
        try {
          const res = await rpc("saveCustomQuickActions", { actions: cleaned });
          showToast(res?.message || `已保存 ${cleaned.length} 个自定义快捷程序`, "success");
          modal.classList.add("hidden");
          applySpatialFocus();
        } catch (err) {
          showToast(err.message || "保存失败", "error");
        }
      });

      localizeSubtree(modal);
    };

    renderBody();
    modal.classList.remove("hidden");
  }

  async function openHardwareCompatProbeModal() {
    const modal = document.getElementById("modalBackdrop");
    if (!modal) return;
    document.getElementById("modalTitle").textContent = "多机型硬件只读适配探针";
    document.getElementById("modalSubtitle").textContent = "Zero-Write 只读安全采集：绝不向 EC 或手柄 Flash 写入任何字节";
    const body = document.getElementById("modalBody");
    body.innerHTML = `<div style="padding:18px;text-align:center;color:var(--text-secondary);">正在执行只读硬件探针（DMI / EC / HID / SMU / IMU）...</div>`;
    modal.classList.remove("hidden");

    try {
      const res = await rpc("runHardwareCompatProbe", {});
      const p = res?.probe || {};
      const ec = p.ecProbe || {};
      const hids = Array.isArray(p.hidDevices) ? p.hidDevices : [];
      const report = res?.report || "";

      const ecBadge = ec.readSucceeded
        ? `Chip ${ec.superIoChipIdHex || "--"} · ${ec.observedRpm ?? 0} RPM`
        : (ec.matchedModelId ? `已匹配 ${ec.matchedModelId}` : "未收录主板");
      const hidBadge = hids.length > 0
        ? hids.map((h) => `${h.pidHex}`).filter((v, i, a) => a.indexOf(v) === i).join(", ")
        : "未检测到 2F24";

      body.innerHTML = `
        <div style="display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:8px;margin-bottom:10px;">
          <div class="mon-smu-pill" style="text-align:left;padding:8px 10px;">
            <span>主板 DMI / 版本</span>
            <strong>${esc(p.dmiBaseBoardProduct || p.dmiProductName || "--")} ${p.dmiBaseBoardVersion ? `(${esc(p.dmiBaseBoardVersion)})` : ""}</strong>
          </div>
          <div class="mon-smu-pill" style="text-align:left;padding:8px 10px;">
            <span>EC 只读探测 (${esc(ec.controlLevel || "Unsupported")})</span>
            <strong>${esc(ecBadge)}</strong>
          </div>
          <div class="mon-smu-pill" style="text-align:left;padding:8px 10px;">
            <span>GPD 手柄 HID (VID_2F24)</span>
            <strong>${esc(hidBadge)}</strong>
          </div>
          <div class="mon-smu-pill" style="text-align:left;padding:8px 10px;">
            <span>SMU / 陀螺仪 IMU</span>
            <strong>SMU ${p.smuReady ? "就绪" : "未就绪"} · IMU ${p.gyroSensorAvailable ? "可用" : "无"}</strong>
          </div>
        </div>
        ${ec.note ? `<div class="bios-fan-note" style="margin-bottom:10px;">${esc(ec.note)}</div>` : ""}
        <pre class="code-block" style="max-height:240px;overflow:auto;white-space:pre-wrap;font-size:11.5px;user-select:text;">${esc(report)}</pre>
        <div style="display:flex;justify-content:flex-end;gap:8px;margin-top:10px;">
          <button id="btnProbeReRun" class="btn btn-sm" data-focusable="true">重新探测</button>
          <button id="btnProbeCopyReport" class="btn btn-sm btn-primary" data-focusable="true">一键复制探针报告 (提交 GitHub Issue)</button>
        </div>
      `;

      body.querySelector("#btnProbeReRun")?.addEventListener("click", () => openHardwareCompatProbeModal());
      body.querySelector("#btnProbeCopyReport")?.addEventListener("click", async () => {
        try {
          await copyTextToClipboard(report);
          showToast("已复制只读硬件探针报告，欢迎贴到 GitHub Issues 帮助适配本机型！", "success");
        } catch (err) {
          showToast(`复制失败：${err.message || err}`, "error");
        }
      });
      localizeSubtree(modal);
    } catch (err) {
      body.innerHTML = `<div style="padding:14px;color:#f87171;">探针运行失败：${esc(err?.message || String(err))}</div>`;
    }
  }

  function openAppUpdateModal() {
    const modal = document.getElementById("modalBackdrop");
    if (!modal) return;
    renderAppUpdateModalBody();
    modal.classList.remove("hidden");
    if (!state.snapshot?.latestUpdate) {
      runAppUpdateCheck(true);
    }
  }

  document.getElementById("btnTopAppVersion")?.addEventListener("click", () => navigateToSettings("about"));
  document.getElementById("btnOpenQam")?.addEventListener("click", () => rpc("toggleQam"));
  document.getElementById("btnMinimize")?.addEventListener("click", () => rpc("minimizeToTray"));
  document.getElementById("btnFullscreen")?.addEventListener("click", () => rpc("toggleFullscreen"));
  document.getElementById("btnCloseApp")?.addEventListener("click", () => rpc("minimizeToTray"));

  // Borderless WindowChrome drag support on empty top-bar area (double-click toggles fullscreen)
  if (!IS_QAM) {
    const topBarEl = document.querySelector(".top-bar");
    topBarEl?.addEventListener("mousedown", (e) => {
      if (e.button !== 0) return;
      if (e.target?.closest?.("button, input, a, select, .tab-btn, .top-pill-btn, .gp-status-chip, .win-btn, .brand-ver-chip")) return;
      rpc("startWindowDrag");
    });
    topBarEl?.addEventListener("dblclick", (e) => {
      if (e.target?.closest?.("button, input, a, select, .tab-btn, .top-pill-btn, .gp-status-chip, .win-btn, .brand-ver-chip")) return;
      rpc("toggleFullscreen");
    });
  }
  document.getElementById("btnCloseModal")?.addEventListener("click", () => {
    if (state.backModal.open) {
      cleanupBackModal();
    } else {
      const modal = document.getElementById("modalBackdrop");
      modal.classList.add("hidden");
      restoreLosslessTileFocus(modal);
    }
    applySpatialFocus();
  });

  window.addEventListener("pointerdown", (e) => {
    state.lastInputModality = "pointer";
    const t = e.target;
    if (t && t.tagName === "INPUT" && t.type === "range") {
      state.isDraggingRange = true;
      if (t.id === "tdpRangeInput") state.activeSliderDrag = "tdp";
      else if (t.id === "brightRange") state.activeSliderDrag = "bright";
      else if (t.id === "volRange") state.activeSliderDrag = "vol";
      else state.activeSliderDrag = t.id || "range";
    }
    const focusEl = t?.closest?.('[data-focusable="true"]');
    if (focusEl) {
      const items = getFocusableItems();
      const idx = items.indexOf(focusEl);
      if (idx >= 0) state.focusIndex = idx;
    }
  }, true);

  window.addEventListener("wheel", () => {
    state.lastInputModality = "pointer";
  }, { passive: true, capture: true });

  document.addEventListener("click", (e) => {
    if (!state.mirrorDropdownOpen) return;
    if (e.target?.closest?.(".custom-select-wrap")) return;
    state.mirrorDropdownOpen = false;
    render();
  });

  const endRangeDrag = () => {
    if (!state.isDraggingRange) return;
    state.isDraggingRange = false;
    state.activeSliderDrag = null;
    state.dragCooldownUntil = Date.now() + 280;
    setTimeout(() => {
      if (!state.isDraggingRange && Date.now() >= state.dragCooldownUntil && state.pendingSnapshot) {
        const pending = state.pendingSnapshot;
        state.pendingSnapshot = null;
        applySnapshot(pending);
      }
    }, 300);
  };
  window.addEventListener("pointerup", endRangeDrag, true);
  window.addEventListener("pointercancel", endRangeDrag, true);

  window.addEventListener("keydown", (e) => {
    if (state.backModal.open && state.backModal.tab === "record" && state.backModal.recordingActive) {
      if (e.code === "ControlLeft" && e.getModifierState?.("AltGraph")) {
        e.preventDefault();
        return;
      }
      const hid = CODE_TO_HID_MAP[e.code];
      if (hid) {
        e.preventDefault();
        e.stopPropagation();
        e.stopImmediatePropagation();
        activeRecordKeySet.add(hid);
        if (burstRecordKeySet.size < 4) burstRecordKeySet.add(hid);
        state.backModal.recordedCodes = normalizeComboCodesList(Array.from(burstRecordKeySet));
        if (typeof window.__hoRefreshBackModal === "function") window.__hoRefreshBackModal();
        return;
      }
    }
  }, true);

  window.addEventListener("keyup", (e) => {
    if (state.backModal.open && state.backModal.tab === "record" && state.backModal.recordingActive) {
      const hid = CODE_TO_HID_MAP[e.code];
      if (hid) {
        e.preventDefault();
        e.stopPropagation();
        e.stopImmediatePropagation();
        activeRecordKeySet.delete(hid);
        if (activeRecordKeySet.size === 0 && burstRecordKeySet.size > 0) {
          state.backModal.recordedCodes = normalizeComboCodesList(Array.from(burstRecordKeySet));
          state.backModal.recordingActive = false;
          rpc("cancelRecordBackButton").catch(() => {});
          if (typeof window.__hoRefreshBackModal === "function") window.__hoRefreshBackModal();
        }
      }
    }
  }, true);

  window.addEventListener("keydown", (e) => {
    if (e.target && (e.target.tagName === "INPUT" || e.target.tagName === "TEXTAREA")) return;
    if (e.key === "ArrowDown") { e.preventDefault(); moveSpatial("DOWN"); }
    else if (e.key === "ArrowUp") { e.preventDefault(); moveSpatial("UP"); }
    else if (e.key === "ArrowLeft") { e.preventDefault(); moveSpatial("LEFT"); }
    else if (e.key === "ArrowRight") { e.preventDefault(); moveSpatial("RIGHT"); }
    else if (e.key === "Escape") handleGamepadAction("B");
  });

  document.addEventListener("visibilitychange", () => syncGyroLivePolling());

  (async function boot() {
    if (IS_GAMEBAR) {
      rpc("lsGetStatus", {}, 8000).then(applyLosslessStatus).catch(() => {});
      rpc("armouryCrate", { action: "probe" })
        .then((r) => { state.accAvailable = !!r?.available; if (state.qamTab === "home") render(); })
        .catch(() => {});
      msRefreshForeground();
    }
    try {
      const snap = await rpc("getSnapshot");
      applySnapshot(snap);
    } catch {
      render();
    }
  })();
})();

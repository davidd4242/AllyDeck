/* AllyDeck Bilingual i18n Runtime Engine (zh-CN / en-US / auto) */
(function () {
  "use strict";

  const CJK_RE = /[\u4e00-\u9fff]/;
  const ATTRS = ["title", "placeholder", "aria-label"];
  const SKIP_TAGS = new Set(["SCRIPT", "STYLE", "NOSCRIPT"]);

  let currentPref = "auto";
  let currentSystemLang = (typeof navigator !== "undefined" && navigator.language) ? navigator.language : "zh-CN";
  let currentLang = "zh-CN";
  let origDocumentTitle = null;

  function normalizePref(raw) {
    if (!raw || typeof raw !== "string") return "auto";
    const tok = raw.trim().toLowerCase();
    if (tok === "en" || tok === "en-us" || tok === "en_us" || tok === "english" || tok.startsWith("en-") || tok.startsWith("en_")) {
      return "en-US";
    }
    if (tok === "zh" || tok === "zh-cn" || tok === "zh_cn" || tok === "zh-hans" || tok === "zh-tw" || tok === "zh-hk" || tok === "chinese" || tok.startsWith("zh-") || tok.startsWith("zh_")) {
      return "zh-CN";
    }
    return "auto";
  }

  function getEffectiveLang(pref, sysLang) {
    const norm = normalizePref(pref !== undefined ? pref : currentPref);
    if (norm === "en-US" || norm === "zh-CN") return norm;
    const osLang = String(sysLang !== undefined && sysLang !== null && sysLang !== "" ? sysLang : currentSystemLang).trim().toLowerCase();
    return osLang.startsWith("zh") ? "zh-CN" : "en-US";
  }

  function getLocaleBundle(lang) {
    const map = window.HALODECK_I18N_LOCALES || {};
    return map[lang] || null;
  }

  function tr(text, forceLang) {
    if (text === null || text === undefined) return "";
    const str = String(text);
    const lang = forceLang || currentLang;
    if (lang === "zh-CN" || !str) return str;
    if (!CJK_RE.test(str)) return str;

    const bundle = getLocaleBundle(lang);
    if (!bundle) return str;

    const matchLead = /^\s*/.exec(str);
    const matchTrail = /\s*$/.exec(str);
    const lead = matchLead ? matchLead[0] : "";
    const trail = matchTrail ? matchTrail[0] : "";
    const core = str.slice(lead.length, str.length - trail.length);
    if (!core) return str;

    const exact = bundle.exact;
    if (exact && Object.prototype.hasOwnProperty.call(exact, core)) {
      return lead + exact[core] + trail;
    }

    let out = core;
    const patterns = bundle.patterns;
    if (Array.isArray(patterns)) {
      for (let i = 0; i < patterns.length; i++) {
        const pair = patterns[i];
        const re = pair[0];
        const rep = pair[1];
        if (re.test(out)) {
          re.lastIndex = 0;
          out = out.replace(re, rep);
          if (!CJK_RE.test(out)) break;
        }
      }
    }

    // If a pattern reduced it to an exact key, resolve that too
    if (CJK_RE.test(out) && exact && Object.prototype.hasOwnProperty.call(exact, out)) {
      out = exact[out];
    }

    return lead + out + trail;
  }

  function shouldSkipElement(el) {
    if (!el || el.nodeType !== 1) return false;
    if (SKIP_TAGS.has(el.tagName)) return true;
    if (el.dataset && el.dataset.noI18n === "true") return true;
    return false;
  }

  function isInsideSkippedAncestor(node, stopRoot) {
    let cur = node.nodeType === 1 ? node : node.parentElement;
    while (cur && cur !== stopRoot) {
      if (shouldSkipElement(cur)) return true;
      // Preserve raw INI/log/code content unless explicitly opted in or matching exact UI placeholder
      if ((cur.tagName === "CODE" || cur.tagName === "PRE") && cur.dataset?.i18nAllow !== "true") {
        const txt = (cur.textContent || "").trim();
        const bundle = getLocaleBundle(currentLang);
        if (!bundle?.exact || !Object.prototype.hasOwnProperty.call(bundle.exact, txt)) {
          return true;
        }
      }
      cur = cur.parentElement;
    }
    return false;
  }

  function translateTextNode(node, cacheOriginal) {
    const val = node.nodeValue;
    if (!val || !val.trim()) return;

    if (cacheOriginal) {
      if (node.__hdI18nOrig === undefined || val !== node.__hdI18nLast) {
        node.__hdI18nOrig = val;
      }
      const orig = node.__hdI18nOrig;
      const next = currentLang === "en-US" ? tr(orig, "en-US") : orig;
      if (val !== next) {
        node.nodeValue = next;
      }
      node.__hdI18nLast = node.nodeValue;
    } else if (currentLang === "en-US" && CJK_RE.test(val)) {
      const next = tr(val, "en-US");
      if (next !== val) {
        node.nodeValue = next;
      }
    }
  }

  function translateElementAttrs(el, cacheOriginal) {
    if (!el || el.nodeType !== 1 || shouldSkipElement(el)) return;
    for (let i = 0; i < ATTRS.length; i++) {
      const attr = ATTRS[i];
      if (!el.hasAttribute(attr)) continue;
      const val = el.getAttribute(attr);
      if (!val) continue;

      if (cacheOriginal) {
        if (!el.__hdAttrOrig) el.__hdAttrOrig = {};
        if (!el.__hdAttrLast) el.__hdAttrLast = {};
        if (el.__hdAttrOrig[attr] === undefined || val !== el.__hdAttrLast[attr]) {
          el.__hdAttrOrig[attr] = val;
        }
        const orig = el.__hdAttrOrig[attr];
        const next = currentLang === "en-US" ? tr(orig, "en-US") : orig;
        if (val !== next) {
          el.setAttribute(attr, next);
        }
        el.__hdAttrLast[attr] = el.getAttribute(attr);
      } else if (currentLang === "en-US" && CJK_RE.test(val)) {
        const next = tr(val, "en-US");
        if (next !== val) {
          el.setAttribute(attr, next);
        }
      }
    }
  }

  function localizeElement(rootEl, options) {
    if (!rootEl) return;
    const cacheOriginal = !!(options && options.cacheOriginal);
    if (!cacheOriginal && currentLang === "zh-CN") return;

    if (rootEl.nodeType === 1) {
      if (shouldSkipElement(rootEl)) return;
      translateElementAttrs(rootEl, cacheOriginal);
    }

    const walker = document.createTreeWalker(
      rootEl,
      NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT,
      null
    );

    let node;
    while ((node = walker.nextNode())) {
      if (node.nodeType === 1) {
        if (shouldSkipElement(node)) continue;
        if (isInsideSkippedAncestor(node, rootEl)) continue;
        translateElementAttrs(node, cacheOriginal);
        if (node.dataset && node.dataset.i18nEn) {
          if (cacheOriginal) {
            if (node.__hdOverrideOrig === undefined) node.__hdOverrideOrig = node.textContent;
            node.textContent = currentLang === "en-US" ? node.dataset.i18nEn : node.__hdOverrideOrig;
          } else if (currentLang === "en-US") {
            node.textContent = node.dataset.i18nEn;
          }
        }
      } else if (node.nodeType === 3) {
        if (node.parentElement && node.parentElement.dataset && node.parentElement.dataset.i18nEn) continue;
        if (isInsideSkippedAncestor(node, rootEl)) continue;
        translateTextNode(node, cacheOriginal);
      }
    }
  }

  function localizeChrome() {
    if (origDocumentTitle === null) {
      origDocumentTitle = document.title || "AllyDeck · 掌机全能控制中心";
    }
    document.title = currentLang === "en-US" ? tr(origDocumentTitle, "en-US") : origDocumentTitle;

    const topBar = document.getElementById("topBar");
    if (topBar) localizeElement(topBar, { cacheOriginal: true });

    const qamRail = document.getElementById("qamRail");
    if (qamRail) localizeElement(qamRail, { cacheOriginal: true });

    const modalHead = document.querySelector("#modalBackdrop .modal-head");
    if (modalHead) localizeElement(modalHead, { cacheOriginal: true });
  }

  function setLanguage(pref, sysLang) {
    if (sysLang !== undefined && sysLang !== null && sysLang !== "") {
      currentSystemLang = String(sysLang);
    }
    currentPref = normalizePref(pref);
    currentLang = getEffectiveLang(currentPref, currentSystemLang);

    if (document.documentElement) {
      document.documentElement.lang = currentLang;
    }
    if (document.body) {
      document.body.dataset.lang = currentLang;
    }

    localizeChrome();
    return currentLang;
  }

  window.HD_I18N = {
    normalizePref,
    getEffectiveLang,
    getLang: () => currentLang,
    getPref: () => currentPref,
    getSystemLang: () => currentSystemLang,
    setLanguage,
    tr,
    localizeElement,
    localizeChrome
  };
})();

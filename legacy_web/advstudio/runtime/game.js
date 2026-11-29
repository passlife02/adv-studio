/* ADV Studio runtime — pure vanilla JS, no dependencies. */
(() => {
  "use strict";

  const G = window.GAME_DATA;
  const stage = document.getElementById("stage");
  const $ = (id) => document.getElementById(id);

  if (!G) {
    document.body.innerHTML = '<div style="color:#fff;font:20px sans-serif;padding:40px">game-data.js 缺失</div>';
    return;
  }

  const W = G.meta.width || 1920;
  const H = G.meta.height || 1080;
  const NODES = G.nodes || [];
  const LABELS = G.labels || {};
  const TITLE = G.meta.title || "未命名游戏";
  const SAVE_KEY = "advstudio:" + TITLE;

  const els = {
    bgA: $("bg-a"), bgB: $("bg-b"), sprites: $("sprites"),
    dialog: $("dialog-box"), name: $("name-box"), text: $("text-box"), hint: $("next-hint"),
    choices: $("choices"), title: $("title-screen"), titleText: $("game-title"),
    end: $("end-screen"), overlay: $("overlay"), panel: $("overlay-panel"),
    hud: $("hud"), toast: $("toast"), flash: $("flash"), loading: $("loading"),
  };

  let settings = loadSettings();
  let flags = {};
  let history = [];
  let ip = 0;
  let currentNode = -1;
  let running = false;
  let typing = false;
  let typingText = "";
  let typeTimer = null;
  let pendingAdvance = null;
  let auto = false;
  let skip = false;
  let autoTimer = null;
  let bgFront = 0;
  let currentBg = null;
  let bgm = null;
  const sprites = new Map();

  // ---------------------------------------------------------------- layout
  function fit() {
    const scale = Math.min(window.innerWidth / W, window.innerHeight / H);
    stage.style.transform = `translate(-50%, -50%) scale(${scale})`;
  }
  window.addEventListener("resize", fit);
  fit();

  // ---------------------------------------------------------------- utilities
  const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
  const assetURL = (src) => "assets/" + src.replace(/^\/+/, "");

  function toast(text, ms = 1600) {
    els.toast.textContent = text;
    els.toast.classList.add("show");
    clearTimeout(toast._t);
    toast._t = setTimeout(() => els.toast.classList.remove("show"), ms);
  }

  function loadSettings() {
    const def = { speed: 26, bgm: 0.6, se: 0.8, autoDelay: 1200, opacity: 0.94 };
    try {
      return Object.assign(def, JSON.parse(localStorage.getItem("advstudio:settings") || "{}"));
    } catch (e) { return def; }
  }
  function saveSettings() {
    try { localStorage.setItem("advstudio:settings", JSON.stringify(settings)); } catch (e) {}
  }

  function evaluate(cond) {
    const left = flags[cond.var];
    const right = cond.value;
    switch (cond.op) {
      case "==": return left === right;
      case "!=": return left !== right;
      case ">": return Number(left) > Number(right);
      case "<": return Number(left) < Number(right);
      case ">=": return Number(left) >= Number(right);
      case "<=": return Number(left) <= Number(right);
      case "truthy": return Boolean(left);
      default: return false;
    }
  }

  // ---------------------------------------------------------------- audio
  function fadeAudio(el, target, seconds, done) {
    const start = el.volume;
    const t0 = performance.now();
    const duration = Math.max(0.01, seconds) * 1000;
    const tick = () => {
      const t = Math.min(1, (performance.now() - t0) / duration);
      el.volume = Math.max(0, Math.min(1, start + (target - start) * t));
      if (t < 1) requestAnimationFrame(tick);
      else if (done) done();
    };
    requestAnimationFrame(tick);
  }

  function playBgm(src, vol, loop, fade) {
    stopBgm(0.15);
    const el = new Audio(assetURL(src));
    el.loop = loop !== false;
    el.volume = 0;
    el.play().catch(() => {});
    bgm = { el, src, volBase: vol };
    fadeAudio(el, Math.min(1, vol * settings.bgm), fade || 0.8);
  }

  function stopBgm(fade) {
    if (!bgm) return;
    const old = bgm;
    bgm = null;
    if (old.el) {
      fadeAudio(old.el, 0, fade || 0.4, () => { try { old.el.pause(); } catch (e) {} });
    }
  }

  function playSe(src, vol) {
    const el = new Audio(assetURL(src));
    el.volume = Math.max(0, Math.min(1, vol * settings.se));
    el.play().catch(() => {});
  }

  // ---------------------------------------------------------------- scene
  function setBackground(src, fade) {
    if (!src || src === currentBg) return;
    currentBg = src;
    const next = bgFront ? els.bgA : els.bgB;
    const prev = bgFront ? els.bgB : els.bgA;
    next.style.backgroundImage = `url("${assetURL(src)}")`;
    next.style.transitionDuration = (fade || 0.5) + "s";
    next.style.opacity = "0";
    void next.offsetWidth;
    next.style.opacity = "1";
    prev.style.transitionDuration = (fade || 0.5) + "s";
    prev.style.opacity = "0";
    bgFront = 1 - bgFront;
  }

  function spriteNode(el) {
    return el;
  }

  function parsePosition(pos, w, h, scale) {
    const text = String(pos || "center").trim();
    const m = /^\(?\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)?$/.exec(text);
    if (m) return { x: Number(m[1]), y: Number(m[2]) };
    const y = Math.max(0, H - h * scale + H * 0.02);
    if (text === "left") return { x: W * 0.03, y };
    if (text === "right") return { x: W - w * scale - W * 0.03, y };
    return { x: (W - w * scale) / 2, y };
  }

  function showSprite(node) {
    return new Promise((resolve) => {
      const existing = sprites.get(node.id);
      const img = new Image();
      img.onload = () => {
        const scale = node.scale > 0 ? node.scale : Math.min(1, (H * 0.96) / img.naturalHeight);
        const pos = parsePosition(node.pos, img.naturalWidth, img.naturalHeight, scale);
        const el = existing ? existing.el : img;
        el.className = "sprite";
        el.src = assetURL(node.src);
        el.style.width = img.naturalWidth * scale + "px";
        el.style.height = "auto";
        el.style.left = pos.x + "px";
        el.style.top = pos.y + "px";
        el.style.transitionDuration = (node.fade || 0.3) + "s";
        if (!existing) els.sprites.appendChild(el);
        void el.offsetWidth;
        el.classList.add("visible");
        sprites.set(node.id, {
          el, src: node.src, scale, pos: node.pos,
          left: pos.x, top: pos.y, width: img.naturalWidth * scale,
        });
        resolve();
      };
      img.onerror = () => { toast("立绘加载失败：" + node.src); resolve(); };
      img.src = assetURL(node.src);
    });
  }

  function hideSprite(node) {
    const sprite = sprites.get(node.id);
    if (!sprite) return;
    sprites.delete(node.id);
    sprite.el.style.transitionDuration = (node.fade || 0.3) + "s";
    sprite.el.classList.remove("visible");
    setTimeout(() => sprite.el.remove(), (node.fade || 0.3) * 1000 + 50);
  }

  function moveSprite(node) {
    const sprite = sprites.get(node.id);
    if (!sprite) return;
    const pos = parsePosition(node.pos, sprite.el.naturalWidth, sprite.el.naturalHeight, sprite.scale);
    sprite.el.style.transition = `left ${node.dur || 0.3}s ease, top ${node.dur || 0.3}s ease`;
    sprite.el.style.left = pos.x + "px";
    sprite.el.style.top = pos.y + "px";
    sprite.left = pos.x; sprite.top = pos.y;
    setTimeout(() => { sprite.el.style.transition = "opacity 0.35s ease"; }, (node.dur || 0.3) * 1000 + 50);
  }

  function clearScene() {
    for (const [, sprite] of sprites) sprite.el.remove();
    sprites.clear();
    els.bgA.style.opacity = "0";
    els.bgB.style.opacity = "0";
    els.bgA.style.backgroundImage = "";
    els.bgB.style.backgroundImage = "";
    currentBg = null;
    stopBgm(0.1);
  }

  // ---------------------------------------------------------------- text
  function showDialog(who) {
    els.dialog.classList.remove("hidden");
    els.name.textContent = who || "";
    els.name.style.display = who ? "block" : "none";
  }

  function hideDialog() {
    els.dialog.classList.add("hidden");
    els.hint.classList.remove("show");
  }

  function startTyping(text, onDone) {
    typingText = text;
    typing = true;
    els.text.textContent = "";
    els.hint.classList.remove("show");
    clearInterval(typeTimer);
    if (skip || settings.speed <= 0) {
      els.text.textContent = text;
      typing = false;
      onDone();
      return;
    }
    let i = 0;
    typeTimer = setInterval(() => {
      i += 1;
      els.text.textContent = text.slice(0, i);
      if (i >= text.length) {
        clearInterval(typeTimer);
        typing = false;
        onDone();
      }
    }, settings.speed);
  }

  function finishTyping() {
    if (!typing) return;
    clearInterval(typeTimer);
    typing = false;
    els.text.textContent = typingText;
    els.hint.classList.add("show");
    scheduleAuto();
  }

  function scheduleAuto() {
    clearTimeout(autoTimer);
    if (!auto || typing) return;
    autoTimer = setTimeout(() => advance(), settings.autoDelay + typingText.length * 8);
  }

  function advance() {
    if (typing) { finishTyping(); return; }
    if (pendingAdvance) {
      const resolve = pendingAdvance;
      pendingAdvance = null;
      clearTimeout(autoTimer);
      els.hint.classList.remove("show");
      resolve();
    }
  }

  function say(who, text) {
    currentNode = ip - 1;
    history.push({ who, text });
    if (history.length > 300) history.shift();
    autoSave();
    showDialog(who);
    return new Promise((resolve) => {
      pendingAdvance = resolve;
      startTyping(text, () => {
        els.hint.classList.add("show");
        scheduleAuto();
        if (skip) setTimeout(() => { if (pendingAdvance === resolve) advance(); }, 40);
      });
    });
  }

  function waitClick() {
    els.hint.classList.add("show");
    return new Promise((resolve) => { pendingAdvance = resolve; });
  }

  function choice(options) {
    setSkip(false);
    els.choices.classList.remove("hidden");
    els.choices.innerHTML = "";
    return new Promise((resolve) => {
      options.forEach((opt) => {
        const btn = document.createElement("button");
        btn.className = "choice-btn";
        btn.textContent = opt.text;
        btn.onclick = (event) => {
          event.stopPropagation();
          els.choices.classList.add("hidden");
          ip = opt.target;
          history.push({ who: "", text: "→ " + opt.text });
          resolve();
        };
        els.choices.appendChild(btn);
      });
    });
  }

  // ---------------------------------------------------------------- flow
  async function execute(node) {
    switch (node.t) {
      case "say": await say(node.who, node.text); break;
      case "bg": setBackground(node.src, node.fade); break;
      case "show": await showSprite(node); break;
      case "hide": hideSprite(node); break;
      case "move": moveSprite(node); break;
      case "bgm": playBgm(node.src, node.vol, node.loop, node.fade); break;
      case "se": playSe(node.src, node.vol); break;
      case "stopbgm": stopBgm(node.fade); break;
      case "wait":
        if (!skip) await sleep(node.sec * 1000);
        else await sleep(20);
        break;
      case "pause": await waitClick(); break;
      case "choice": await choice(node.options || []); break;
      case "jump": ip = node.target; break;
      case "if": if (!evaluate(node.cond)) ip = node.target; break;
      case "set": {
        const cur = flags[node.var];
        if (node.op === "+=") flags[node.var] = Number(cur || 0) + Number(node.value);
        else if (node.op === "-=") flags[node.var] = Number(cur || 0) - Number(node.value);
        else flags[node.var] = node.value;
        break;
      }
      case "video": await playVideo(node); break;
      case "end": endGame(); return;
      default: break;
    }
  }

  function playVideo(node) {
    return new Promise((resolve) => {
      const video = document.createElement("video");
      video.src = assetURL(node.src);
      video.style.cssText = "position:absolute;inset:0;width:100%;height:100%;object-fit:contain;background:#000;z-index:40";
      video.volume = Math.min(1, node.vol ?? 1);
      video.autoplay = true;
      stage.appendChild(video);
      const done = () => { video.remove(); resolve(); };
      video.onended = done;
      video.onerror = () => { toast("视频播放失败"); done(); };
      stage.addEventListener("click", function onClick(e) {
        if (e.target === video) { stage.removeEventListener("click", onClick); done(); }
      });
    });
  }

  async function run() {
    if (running) return;
    running = true;
    hideEnd();
    while (running) {
      if (ip < 0 || ip >= NODES.length) { endGame(); return; }
      currentNode = ip;
      const node = NODES[ip];
      ip += 1;
      try {
        await execute(node);
      } catch (err) {
        console.error(err);
        toast("运行错误：" + (err && err.message ? err.message : err));
        running = false;
        return;
      }
    }
  }

  function endGame() {
    running = false;
    hideDialog();
    els.choices.classList.add("hidden");
    clearTimeout(autoTimer);
    els.end.classList.remove("hidden");
    setSkip(false);
  }

  function hideEnd() { els.end.classList.add("hidden"); }

  // ---------------------------------------------------------------- save/load
  function snapshot() {
    return {
      ip: currentNode,
      flags: JSON.parse(JSON.stringify(flags)),
      history: history.slice(-200),
      bg: currentBg,
      bgm: bgm ? { src: bgm.src, volBase: bgm.volBase, loop: bgm.el.loop } : null,
      sprites: [...sprites.entries()].map(([id, s]) => ({
        id, src: s.src, left: s.left, top: s.top, width: s.width, scale: s.scale,
      })),
      time: Date.now(),
      title: TITLE,
    };
  }

  function saveTo(slot) {
    try {
      localStorage.setItem(SAVE_KEY + ":slot:" + slot, JSON.stringify(snapshot()));
      toast("已保存到存档 " + slot);
    } catch (e) { toast("保存失败：" + e.message); }
  }

  function autoSave() {
    try { localStorage.setItem(SAVE_KEY + ":slot:0", JSON.stringify(snapshot())); } catch (e) {}
  }

  function readSlot(slot) {
    try { return JSON.parse(localStorage.getItem(SAVE_KEY + ":slot:" + slot) || "null"); }
    catch (e) { return null; }
  }

  function restore(snap) {
    clearScene();
    flags = JSON.parse(JSON.stringify(snap.flags || {}));
    history = snap.history || [];
    if (snap.bg) { setBackground(snap.bg, 0); }
    for (const s of snap.sprites || []) {
      const img = new Image();
      img.src = assetURL(s.src);
      img.className = "sprite visible";
      img.style.width = s.width + "px";
      img.style.left = s.left + "px";
      img.style.top = s.top + "px";
      els.sprites.appendChild(img);
      sprites.set(s.id, { el: img, src: s.src, left: s.left, top: s.top, width: s.width, scale: s.scale });
    }
    if (snap.bgm) { playBgm(snap.bgm.src, snap.bgm.volBase ?? 0.6, snap.bgm.loop, 0.2); }
    ip = Math.max(0, snap.ip ?? 0);
    currentNode = ip;
    running = false;
    pendingAdvance = null;
    clearTimeout(autoTimer);
    els.title.classList.add("hidden");
    els.end.classList.add("hidden");
    els.hud.classList.remove("hidden");
    hideDialog();
    els.choices.classList.add("hidden");
    run();
  }

  function loadFrom(slot) {
    const snap = readSlot(slot);
    if (!snap) { toast("该存档为空"); return; }
    closeOverlay();
    restore(snap);
  }

  function latestSave() {
    let best = null;
    for (let i = 0; i <= 3; i += 1) {
      const snap = readSlot(i);
      if (snap && (!best || snap.time > best.time)) best = snap;
    }
    return best;
  }

  // ---------------------------------------------------------------- overlays
  function openOverlay(html) {
    els.panel.innerHTML = html;
    els.overlay.classList.remove("hidden");
    return els.panel;
  }
  function closeOverlay() { els.overlay.classList.add("hidden"); }

  function savePanel() {
    const panel = openOverlay(`<h2>存档</h2><div id="slots" class="slot-list"></div>
      <div class="actions"><button data-close>关闭</button></div>`);
    const slots = panel.querySelector("#slots");
    for (let i = 1; i <= 3; i += 1) {
      const snap = readSlot(i);
      const div = document.createElement("div");
      div.className = "slot";
      div.innerHTML = `<div class="slot-title">存档 ${i}</div>
        <div class="slot-meta">${snap ? new Date(snap.time).toLocaleString() : "空"}</div>`;
      div.onclick = () => { saveTo(i); savePanel(); };
      slots.appendChild(div);
    }
    panel.querySelector("[data-close]").onclick = closeOverlay;
  }

  function loadPanel() {
    const panel = openOverlay(`<h2>读档</h2><div id="slots" class="slot-list"></div>
      <div class="actions"><button data-close>关闭</button></div>`);
    const slots = panel.querySelector("#slots");
    for (let i = 0; i <= 3; i += 1) {
      const snap = readSlot(i);
      if (i === 0 && !snap) continue;
      const div = document.createElement("div");
      div.className = "slot";
      div.innerHTML = `<div class="slot-title">${i === 0 ? "自动存档" : "存档 " + i}</div>
        <div class="slot-meta">${snap ? new Date(snap.time).toLocaleString() : "空"}</div>`;
      div.onclick = () => { if (snap) loadFrom(i); };
      slots.appendChild(div);
    }
    panel.querySelector("[data-close]").onclick = closeOverlay;
  }

  function backlogPanel() {
    const rows = history.slice(-120).map((h) =>
      `<div class="log-entry">${h.who ? `<span class="who">${escapeHtml(h.who)}</span>` : ""}${escapeHtml(h.text)}</div>`
    ).join("");
    const panel = openOverlay(`<h2>对话记录</h2><div>${rows || "还没有对话"}</div>
      <div class="actions"><button data-close>关闭</button></div>`);
    panel.querySelector("[data-close]").onclick = closeOverlay;
  }

  function escapeHtml(text) {
    return String(text).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
  }

  function settingsPanel() {
    const panel = openOverlay(`<h2>设置</h2>
      <div class="row"><label>文字速度</label><input id="s-speed" type="range" min="0" max="80" value="${settings.speed}"><span class="value" id="v-speed">${settings.speed}</span></div>
      <div class="row"><label>音乐音量</label><input id="s-bgm" type="range" min="0" max="100" value="${Math.round(settings.bgm * 100)}"><span class="value" id="v-bgm">${Math.round(settings.bgm * 100)}</span></div>
      <div class="row"><label>音效音量</label><input id="s-se" type="range" min="0" max="100" value="${Math.round(settings.se * 100)}"><span class="value" id="v-se">${Math.round(settings.se * 100)}</span></div>
      <div class="row"><label>自动等待(ms)</label><input id="s-auto" type="range" min="300" max="4000" step="100" value="${settings.autoDelay}"><span class="value" id="v-auto">${settings.autoDelay}</span></div>
      <div class="actions"><button data-close>关闭</button></div>`);

    const apply = () => {
      settings.speed = Number(panel.querySelector("#s-speed").value);
      settings.bgm = Number(panel.querySelector("#s-bgm").value) / 100;
      settings.se = Number(panel.querySelector("#s-se").value) / 100;
      settings.autoDelay = Number(panel.querySelector("#s-auto").value);
      panel.querySelector("#v-speed").textContent = settings.speed;
      panel.querySelector("#v-bgm").textContent = Math.round(settings.bgm * 100);
      panel.querySelector("#v-se").textContent = Math.round(settings.se * 100);
      panel.querySelector("#v-auto").textContent = settings.autoDelay;
      if (bgm) bgm.el.volume = Math.min(1, bgm.volBase * settings.bgm);
      saveSettings();
    };
    ["speed", "bgm", "se", "auto"].forEach((id) => {
      panel.querySelector("#s-" + id).oninput = apply;
    });
    panel.querySelector("[data-close]").onclick = () => { apply(); closeOverlay(); };
  }

  // ---------------------------------------------------------------- title
  function showTitle() {
    resetGame();
    els.title.classList.remove("hidden");
    els.titleText.textContent = TITLE;
    els.hud.classList.add("hidden");
    const cont = els.title.querySelector('[data-title="continue"]');
    cont.style.display = latestSave() ? "block" : "none";
  }

  function resetGame() {
    running = false;
    clearTimeout(autoTimer);
    clearInterval(typeTimer);
    typing = false;
    pendingAdvance = null;
    flags = {};
    history = [];
    ip = 0;
    currentNode = -1;
    clearScene();
    hideDialog();
    els.choices.classList.add("hidden");
    els.end.classList.add("hidden");
  }

  function startGame() {
    resetGame();
    els.title.classList.add("hidden");
    els.hud.classList.remove("hidden");
    ip = LABELS.start ?? 0;
    run();
  }

  function continueGame() {
    const snap = latestSave();
    if (!snap) { toast("没有存档"); return; }
    restore(snap);
  }

  // ---------------------------------------------------------------- interactions
  function setAuto(on) {
    auto = on;
    els.hud.querySelector('[data-act="auto"]').classList.toggle("active", auto);
    if (auto) {
      if (!typing && pendingAdvance) scheduleAuto();
    } else clearTimeout(autoTimer);
  }

  function setSkip(on) {
    skip = on;
    els.hud.querySelector('[data-act="skip"]').classList.toggle("active", skip);
    if (skip) {
      auto = false;
      els.hud.querySelector('[data-act="auto"]').classList.remove("active");
    }
  }

  function toggleFullscreen() {
    if (!document.fullscreenElement) document.documentElement.requestFullscreen().catch(() => {});
    else document.exitFullscreen().catch(() => {});
  }

  // ---------------------------------------------------------------- events
  els.title.addEventListener("click", (event) => {
    const btn = event.target.closest("[data-title]");
    if (!btn) return;
    event.stopPropagation();
    const action = btn.dataset.title;
    if (action === "start") startGame();
    else if (action === "continue") continueGame();
    else if (action === "settings") settingsPanel();
  });

  els.end.addEventListener("click", (event) => {
    const btn = event.target.closest("[data-end]");
    if (!btn) return;
    if (btn.dataset.end === "title") showTitle();
    else loadPanel();
  });

  els.hud.addEventListener("click", (event) => {
    const btn = event.target.closest("button");
    if (!btn) return;
    event.stopPropagation();
    switch (btn.dataset.act) {
      case "backlog": backlogPanel(); break;
      case "save": savePanel(); break;
      case "load": loadPanel(); break;
      case "auto": setAuto(!auto); break;
      case "skip": setSkip(!skip); break;
      case "settings": settingsPanel(); break;
      case "fullscreen": toggleFullscreen(); break;
    }
  });

  els.overlay.addEventListener("click", (event) => {
    if (event.target === els.overlay) closeOverlay();
  });

  stage.addEventListener("click", (event) => {
    if (event.target.closest("button") || event.target.closest("#overlay")) return;
    if (!els.title.classList.contains("hidden")) return;
    if (!els.end.classList.contains("hidden")) return;
    if (event.target.closest("#hud")) return;
    advance();
  });

  window.addEventListener("keydown", (event) => {
    if (event.code === "Space" || event.code === "Enter") {
      if (els.overlay.classList.contains("hidden") && els.title.classList.contains("hidden")) {
        event.preventDefault();
        advance();
      }
    } else if (event.key === "Escape") {
      if (!els.overlay.classList.contains("hidden")) closeOverlay();
      else if (els.title.classList.contains("hidden")) settingsPanel();
    } else if (event.key === "Control") {
      setSkip(true);
    }
  });

  window.addEventListener("keyup", (event) => {
    if (event.key === "Control") setSkip(false);
  });

  // ---------------------------------------------------------------- boot
  document.title = TITLE;
  els.titleText.textContent = TITLE;
  els.loading.classList.add("hidden");
  const bootParams = new URLSearchParams(location.search);
  if (bootParams.get("start") === "1") startGame();
  else showTitle();
})();

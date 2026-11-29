/* ADV Studio frontend */
(() => {
  "use strict";

  const $ = (sel) => (sel.startsWith("#") ? document.querySelector(sel) : document.querySelector(sel));
  const S = {
    projects: [],
    project: null,
    settings: null,
    assets: [],
    issues: [],
    built: false,
    dirty: false,
    filter: "all",
    loading: false,
  };

  const els = {
    projectSelect: $("#projectSelect"),
    editor: $("#editor"),
    gutter: $("#gutter"),
    title: $("#projectTitle"),
    meta: $("#projectMeta"),
    infoTitle: $("#infoTitle"),
    infoWidth: $("#infoWidth"),
    infoHeight: $("#infoHeight"),
    assetGrid: $("#assetGrid"),
    assetEmpty: $("#assetEmpty"),
    diagList: $("#diagList"),
    saveState: $("#saveState"),
    status: $("#statusText"),
    btnPreview: $("#btnPreview"),
    modal: $("#modal"),
    modalCard: $("#modalCard"),
    toast: $("#toast"),
  };

  // ---------------------------------------------------------------- api
  async function api(path, body) {
    const options = body === undefined
      ? {}
      : { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) };
    const response = await fetch(path, options);
    let data = {};
    try { data = await response.json(); } catch (e) { data = {}; }
    if (!response.ok) throw new Error(data.error || `请求失败 (${response.status})`);
    if (data && data.error) throw new Error(data.error);
    return data;
  }

  function toast(message, ms = 2200) {
    els.toast.textContent = message;
    els.toast.classList.add("show");
    clearTimeout(toast._timer);
    toast._timer = setTimeout(() => els.toast.classList.remove("show"), ms);
  }

  function status(text) { els.status.textContent = text; }

  function setSaved(saved) {
    els.saveState.textContent = saved ? "已保存" : "未保存";
    els.saveState.classList.toggle("dirty", !saved);
    S.dirty = !saved;
  }

  // ---------------------------------------------------------------- boot
  async function boot() {
    try {
      const data = await api("/api/state");
      S.projects = data.projects || [];
      S.settings = data.settings || {};
      applySettings();
      renderProjects();
      if (S.projects.length) await openProject(S.projects[0].slug);
      else openNewProject();
    } catch (err) {
      toast("启动失败：" + err.message);
      status("服务未连接");
    }
  }

  function renderProjects() {
    els.projectSelect.innerHTML = S.projects
      .map((p) => `<option value="${escapeAttr(p.slug)}">${escapeHtml(p.title)}</option>`)
      .join("");
    if (S.project) els.projectSelect.value = S.project.slug;
  }

  async function openProject(slug) {
    S.loading = true;
    try {
      const project = await api("/api/project?slug=" + encodeURIComponent(slug));
      S.project = project;
      S.assets = project.assets || [];
      S.built = false;
      S.issues = [];
      els.editor.value = project.script || "";
      els.title.value = project.title || "";
      els.infoTitle.value = project.title || "";
      els.infoWidth.value = project.width || 1920;
      els.infoHeight.value = project.height || 1080;
      els.meta.textContent = `${project.width} × ${project.height}`;
      els.btnPreview.disabled = true;
      renderAssets();
      updateGutter();
      syncScroll();
      renderDiagnostics([]);
      setSaved(true);
      els.projectSelect.value = project.slug;
      status(`已打开：${project.title}`);
    } catch (err) {
      toast("打开项目失败：" + err.message);
    } finally {
      S.loading = false;
    }
  }

  // ---------------------------------------------------------------- save
  let saveTimer = null;

  function markDirty() {
    if (S.loading || !S.project) return;
    setSaved(false);
    clearTimeout(saveTimer);
    saveTimer = setTimeout(() => saveProject(true), 1600);
  }

  async function saveProject(silent = false) {
    if (!S.project) return false;
    try {
      await api("/api/project/save", {
        slug: S.project.slug,
        script: els.editor.value,
        title: els.title.value || S.project.title,
        width: Number(els.infoWidth.value || 1920),
        height: Number(els.infoHeight.value || 1080),
      });
      S.project.script = els.editor.value;
      S.project.title = els.title.value || S.project.title;
      S.project.width = Number(els.infoWidth.value || 1920);
      S.project.height = Number(els.infoHeight.value || 1080);
      els.meta.textContent = `${S.project.width} × ${S.project.height}`;
      setSaved(true);
      if (!silent) toast("已保存");
      return true;
    } catch (err) {
      toast("保存失败：" + err.message);
      return false;
    }
  }

  // ---------------------------------------------------------------- assets
  function assetURL(rel) {
    return `/api/asset?slug=${encodeURIComponent(S.project.slug)}&rel=${encodeURIComponent(rel)}`;
  }

  function renderAssets() {
    if (!S.project) return;
    const items = S.assets.filter((a) => S.filter === "all" || a.kind === S.filter);
    els.assetGrid.innerHTML = items.map((asset) => {
      const isImage = ["bg", "chara", "cg"].includes(asset.kind);
      const preview = isImage
        ? `<img src="${assetURL(asset.rel)}" loading="lazy" alt="">`
        : `<div class="asset-icon">${asset.kind === "bgm" ? "♪" : asset.kind === "se" ? "◈" : "▶"}</div>`;
      return `<div class="asset-card" data-rel="${escapeAttr(asset.rel)}" data-kind="${asset.kind}" data-name="${escapeAttr(asset.name)}">
        <div class="asset-thumb">${preview}</div>
        <div class="asset-info"><span class="asset-name">${escapeHtml(asset.name)}</span>
        <span class="asset-kind">${kindLabel(asset.kind)}</span></div>
      </div>`;
    }).join("");
    els.assetEmpty.style.display = items.length ? "none" : "block";
    const stats = $("#projectStats");
    if (stats) {
      const counts = {};
      S.assets.forEach((a) => { counts[a.kind] = (counts[a.kind] || 0) + 1; });
      stats.innerHTML = `<span>${S.assets.length} 个素材</span><span>${S.built ? S.issues.length + " 条诊断" : "未构建"}</span>`;
    }
  }

  function kindLabel(kind) {
    return { bg: "背景", chara: "立绘", cg: "CG", bgm: "音乐", se: "音效", voice: "语音", video: "视频", font: "字体" }[kind] || kind;
  }

  function insertAtCursor(text) {
    const start = els.editor.selectionStart;
    const end = els.editor.selectionEnd;
    const before = els.editor.value.slice(0, start);
    const after = els.editor.value.slice(end);
    const prefix = before && !before.endsWith("\n") ? "\n" : "";
    els.editor.value = before + prefix + text + after;
    const pos = start + prefix.length + text.length;
    els.editor.selectionStart = els.editor.selectionEnd = pos;
    els.editor.focus();
    updateGutter();
    markDirty();
  }

  els.assetGrid.addEventListener("click", (event) => {
    const card = event.target.closest(".asset-card");
    if (!card) return;
    const kind = card.dataset.kind;
    const name = card.dataset.name;
    const command = kind === "bg" ? "@bg " : kind === "chara" ? "@show " : kind === "se" ? "@se " : "@bgm ";
    insertAtCursor(`${command}${name}`);
  });

  // ---------------------------------------------------------------- import
  let importKind = "auto";

  function chooseKind(callback) {
    openModal(`<h2>导入到哪一类？</h2>
      <div class="kind-grid">
        <button data-kind="bg">背景</button>
        <button data-kind="chara">立绘</button>
        <button data-kind="bgm">音乐</button>
        <button data-kind="se">音效</button>
        <button data-kind="auto" class="wide">自动判断</button>
      </div>
      <div class="modal-foot"><button class="btn ghost" data-close>取消</button></div>`);
    els.modalCard.querySelectorAll("[data-kind]").forEach((btn) => {
      btn.onclick = () => { importKind = btn.dataset.kind; closeModal(); callback(); };
    });
    els.modalCard.querySelector("[data-close]").onclick = closeModal;
  }

  async function uploadFiles(files) {
    if (!S.project || !files.length) return;
    const form = new FormData();
    form.append("slug", S.project.slug);
    form.append("kind", importKind);
    for (const file of files) {
      form.append("paths", file.webkitRelativePath || file.name);
      form.append("files", file, file.name);
    }
    status("正在导入素材…");
    try {
      const response = await fetch("/api/import", { method: "POST", body: form });
      const data = await response.json();
      if (!response.ok) throw new Error(data.error || "导入失败");
      S.assets = data.assets || S.assets;
      renderAssets();
      toast(`已导入 ${data.imported.length} 个素材`);
      status("素材导入完成");
    } catch (err) {
      toast("导入失败：" + err.message);
      status("导入失败");
    }
  }

  $("#btnImportFiles").onclick = () => chooseKind(() => $("#fileInput").click());
  $("#btnImportFolder").onclick = () => chooseKind(() => $("#folderInput").click());
  $("#fileInput").onchange = (event) => { uploadFiles([...event.target.files]); event.target.value = ""; };
  $("#folderInput").onchange = (event) => { uploadFiles([...event.target.files]); event.target.value = ""; };

  const assetsPanel = document.querySelector(".assets-panel");
  assetsPanel.addEventListener("dragover", (event) => { event.preventDefault(); assetsPanel.classList.add("drag"); });
  assetsPanel.addEventListener("dragleave", () => assetsPanel.classList.remove("drag"));
  assetsPanel.addEventListener("drop", (event) => {
    event.preventDefault();
    assetsPanel.classList.remove("drag");
    if (event.dataTransfer.files.length) {
      importKind = "auto";
      uploadFiles([...event.dataTransfer.files]);
    }
  });

  // ---------------------------------------------------------------- editor
  function updateGutter() {
    const count = els.editor.value.split("\n").length;
    const current = els.gutter.dataset.count;
    if (current && Number(current) === count) return;
    els.gutter.dataset.count = String(count);
    let html = "";
    for (let i = 1; i <= count; i += 1) html += i + "\n";
    els.gutter.textContent = html;
  }

  function syncScroll() { els.gutter.scrollTop = els.editor.scrollTop; }

  els.editor.addEventListener("input", () => { updateGutter(); markDirty(); });
  els.editor.addEventListener("scroll", syncScroll);
  els.editor.addEventListener("keydown", (event) => {
    if (event.key === "Tab") {
      event.preventDefault();
      const start = els.editor.selectionStart;
      els.editor.setRangeText("  ", start, els.editor.selectionEnd, "end");
      updateGutter();
      markDirty();
    }
  });

  els.title.addEventListener("input", () => { els.infoTitle.value = els.title.value; markDirty(); });
  els.infoTitle.addEventListener("input", () => { els.title.value = els.infoTitle.value; markDirty(); });
  els.infoWidth.addEventListener("input", markDirty);
  els.infoHeight.addEventListener("input", markDirty);

  // ---------------------------------------------------------------- build
  function renderDiagnostics(issues) {
    S.issues = issues || [];
    if (!issues || !issues.length) {
      els.diagList.innerHTML = `<div class="diag-ok">没有发现问题</div>`;
      return;
    }
    els.diagList.innerHTML = issues.map((issue) => {
      const cls = issue.level === "error" ? "diag-error" : "diag-warn";
      const line = issue.line ? `第 ${issue.line} 行` : "";
      return `<div class="diag-item ${cls}"><span class="diag-line">${line}</span>${escapeHtml(issue.message)}</div>`;
    }).join("");
  }

  async function buildGame() {
    if (!S.project) return;
    const saved = await saveProject(true);
    if (!saved) return;
    status("正在构建…");
    try {
      const report = await api("/api/build", { slug: S.project.slug, script: els.editor.value });
      S.built = !!report.ok;
      renderDiagnostics(report.issues || []);
      els.btnPreview.disabled = !report.ok;
      if (report.ok) {
        toast(`构建成功：${report.nodes} 个节点`);
        status(`构建成功 · ${report.nodes} 个节点 · ${(report.size / 1024 / 1024).toFixed(1)} MB`);
      } else {
        toast("构建失败，请查看诊断");
        status("构建失败");
      }
    } catch (err) {
      toast("构建失败：" + err.message);
      status("构建失败");
    }
  }

  // ---------------------------------------------------------------- AI
  async function aiGenerate() {
    if (!S.project) return;
    const btn = $("#btnAI");
    btn.disabled = true;
    btn.textContent = "正在生成…";
    $("#aiResult").textContent = "";
    try {
      const data = await api("/api/ai/generate", {
        slug: S.project.slug,
        outline: $("#aiOutline").value,
        characters: $("#aiCharacters").value,
        tone: $("#aiTone").value,
        chapters: Number($("#aiChapters").value || 1),
      });
      if (!data.ok && data.error) throw new Error(data.error);
      if (data.script) {
        if (els.editor.value.trim() && !confirm("编辑器里已有内容，用 AI 生成的剧本覆盖吗？")) {
          btn.disabled = false;
          btn.textContent = "生成剧本并填入编辑器";
          return;
        }
        els.editor.value = data.script;
        updateGutter();
        markDirty();
        await buildGame();
        const issues = (data.issues || []).filter((i) => i.level === "error");
        $("#aiResult").textContent = issues.length
          ? `已填入，但有 ${issues.length} 处需要修正（见下方诊断）。`
          : "已填入编辑器并构建成功。";
      }
    } catch (err) {
      $("#aiResult").textContent = "生成失败：" + err.message;
      toast("AI 生成失败");
    } finally {
      btn.disabled = false;
      btn.textContent = "生成剧本并填入编辑器";
    }
  }

  // ---------------------------------------------------------------- MCP
  function mcpServers() {
    return (S.settings && S.settings.mcp && S.settings.mcp.servers) || [];
  }

  function renderMcpServers() {
    const select = $("#mcpServer");
    select.innerHTML = mcpServers()
      .map((s) => `<option value="${escapeAttr(s.name)}">${escapeHtml(s.name)}</option>`)
      .join("");
    if (!mcpServers().length) select.innerHTML = `<option value="">（未配置）</option>`;
  }

  async function mcpListTools() {
    const server = $("#mcpServer").value;
    if (!server) { toast("先在设置里配置 MCP 服务"); return; }
    $("#mcpResult").textContent = "连接中…";
    try {
      const data = await api("/api/mcp/tools", { server });
      const tools = data.tools || [];
      $("#mcpTool").innerHTML = tools
        .map((t) => `<option value="${escapeAttr(t.name)}">${escapeHtml(t.name)} · ${escapeHtml(t.description || "")}</option>`)
        .join("");
      $("#mcpResult").textContent = tools.length ? `已连接，发现 ${tools.length} 个工具` : "已连接，但没有工具";
      toast(`MCP 已连接：${tools.length} 个工具`);
    } catch (err) {
      $("#mcpResult").textContent = "连接失败：" + err.message;
      toast("MCP 连接失败");
    }
  }

  async function mcpCall() {
    const server = $("#mcpServer").value;
    const tool = $("#mcpTool").value;
    if (!server || !tool) { toast("先连接 MCP 并选择工具"); return; }
    let args = {};
    try { args = JSON.parse($("#mcpArgs").value || "{}"); }
    catch (e) { toast("参数不是合法 JSON"); return; }
    $("#mcpResult").textContent = "调用中…";
    try {
      const data = await api("/api/mcp/call", { server, tool, args });
      $("#mcpResult").textContent = data.text || JSON.stringify(data.result, null, 2);
      toast("MCP 调用完成");
    } catch (err) {
      $("#mcpResult").textContent = "调用失败：" + err.message;
    }
  }

  // ---------------------------------------------------------------- modal
  function openModal(html, wide = false) {
    els.modalCard.className = "modal-card" + (wide ? " wide" : "");
    els.modalCard.innerHTML = html;
    els.modal.classList.remove("hidden");
    els.modal.querySelectorAll("[data-close]").forEach((b) => { b.onclick = closeModal; });
  }

  function closeModal() {
    els.modal.classList.add("hidden");
    const frame = els.modalCard.querySelector("iframe");
    if (frame) frame.src = "about:blank";
    els.modalCard.innerHTML = "";
  }

  els.modal.addEventListener("click", (event) => {
    if (event.target === els.modal) closeModal();
  });

  function previewGame() {
    if (!S.project) return;
    const src = `/preview/${encodeURIComponent(S.project.slug)}/?t=${Date.now()}`;
    openModal(`<div class="preview-head">
        <strong>${escapeHtml(S.project.title)} · 预览</strong>
        <div>
          <button class="btn small ghost" id="pvReload">刷新</button>
          <button class="btn small ghost" id="pvFull">全屏</button>
          <button class="btn small" data-close>关闭</button>
        </div>
      </div>
      <iframe id="pvFrame" src="${src}" allow="autoplay; fullscreen"></iframe>`, true);
    els.modalCard.querySelector("#pvReload").onclick = () => {
      els.modalCard.querySelector("#pvFrame").src = src + "&r=" + Date.now();
    };
    els.modalCard.querySelector("#pvFull").onclick = () => {
      const frame = els.modalCard.querySelector("#pvFrame");
      if (frame.requestFullscreen) frame.requestFullscreen().catch(() => {});
    };
  }

  async function exportGame() {
    if (!S.project) return;
    if (!(await saveProject(true))) return;
    status("正在导出…");
    try {
      const data = await api("/api/export", { slug: S.project.slug });
      if (!data.ok) throw new Error(data.error || "导出失败");
      openModal(`<h2>导出完成</h2>
        <p class="muted">文件夹：</p>
        <pre class="path">${escapeHtml(data.path)}</pre>
        <p class="muted">${data.player ? "已包含 GamePlayer.exe，双击即可用独立窗口游玩。" : "未找到 GamePlayer.exe，可直接用浏览器打开 index.html。"}</p>
        <div class="modal-foot">
          <button class="btn ghost" id="btnReveal">打开文件夹</button>
          <button class="btn" data-close>完成</button>
        </div>`);
      els.modalCard.querySelector("#btnReveal").onclick = () => {
        api("/api/reveal", { path: data.path }).catch((e) => toast(e.message));
      };
      toast("导出完成");
      status("导出完成");
    } catch (err) {
      toast("导出失败：" + err.message);
      status("导出失败");
    }
  }

  // ---------------------------------------------------------------- settings
  function applySettings() {
    const ai = (S.settings && S.settings.ai) || {};
    $("#aiModel").textContent = ai.model ? `${ai.model}` : "未配置";
    renderMcpServers();
  }

  function settingsModal() {
    const ai = S.settings.ai || {};
    const servers = JSON.stringify((S.settings.mcp || {}).servers || [], null, 2);
    openModal(`<h2>设置</h2>
      <h3>模型接口（OpenAI 兼容）</h3>
      <div class="form-grid">
        <label class="field wide"><span>Base URL</span><input id="setBase" value="${escapeAttr(ai.base_url || "https://api.openai.com/v1")}"></label>
        <label class="field wide"><span>API Key</span><input id="setKey" type="password" value="${escapeAttr(ai.api_key || "")}" placeholder="本地模型可留空"></label>
        <label class="field"><span>模型</span><input id="setModel" value="${escapeAttr(ai.model || "gpt-4o-mini")}"></label>
        <label class="field"><span>Temperature</span><input id="setTemp" type="number" step="0.05" min="0" max="2" value="${ai.temperature ?? 0.85}"></label>
      </div>
      <p class="mini">常用：OpenAI <code>https://api.openai.com/v1</code> · DeepSeek <code>https://api.deepseek.com/v1</code> · Ollama <code>http://127.0.0.1:11434/v1</code></p>
      <h3>MCP 服务（stdio）</h3>
      <textarea id="setMcp" class="code" rows="8">${escapeHtml(servers)}</textarea>
      <p class="mini">格式：[{ "name": "demo", "command": "python", "args": ["-m","advstudio.mcp_demo"] }]</p>
      <div class="modal-foot">
        <button class="btn ghost" data-close>取消</button>
        <button class="btn accent" id="btnSaveSettings">保存设置</button>
      </div>`);
    els.modalCard.querySelector("#btnSaveSettings").onclick = async () => {
      let mcpServersValue;
      try { mcpServersValue = JSON.parse($("#setMcp").value || "[]"); }
      catch (e) { toast("MCP JSON 格式错误"); return; }
      try {
        const data = await api("/api/settings", {
          ai: {
            base_url: $("#setBase").value.trim(),
            api_key: $("#setKey").value.trim(),
            model: $("#setModel").value.trim(),
            temperature: Number($("#setTemp").value || 0.85),
          },
          mcp: { servers: mcpServersValue },
        });
        S.settings = data.settings;
        applySettings();
        closeModal();
        toast("设置已保存");
      } catch (err) { toast("保存失败：" + err.message); }
    };
  }

  // ---------------------------------------------------------------- new project
  function openNewProject() {
    openModal(`<h2>新建项目</h2>
      <label class="field"><span>项目名（文件夹）</span><input id="newName" placeholder="my_game"></label>
      <label class="field"><span>游戏标题</span><input id="newTitle" placeholder="我的第一部 Galgame"></label>
      <div class="modal-foot">
        <button class="btn ghost" data-close>取消</button>
        <button class="btn accent" id="btnCreate">创建</button>
      </div>`);
    els.modalCard.querySelector("#btnCreate").onclick = async () => {
      const name = $("#newName").value.trim();
      if (!name) { toast("请输入项目名"); return; }
      try {
        const data = await api("/api/project/new", { name, title: $("#newTitle").value.trim() || name });
        const state = await api("/api/state");
        S.projects = state.projects;
        renderProjects();
        closeModal();
        await openProject(data.slug);
        toast("项目已创建");
      } catch (err) { toast("创建失败：" + err.message); }
    };
  }

  // ---------------------------------------------------------------- events
  els.projectSelect.onchange = () => openProject(els.projectSelect.value);
  $("#btnNew").onclick = openNewProject;
  $("#btnSave").onclick = () => saveProject(false);
  $("#btnQuit").onclick = async () => {
    if (!confirm("退出 ADV Studio？")) return;
    try { await fetch("/api/quit", { method: "POST" }); } catch (e) {}
    window.close();
  };
  $("#btnSettings").onclick = settingsModal;
  $("#btnBuild").onclick = buildGame;
  $("#btnCheck").onclick = buildGame;
  els.btnPreview.onclick = previewGame;
  $("#btnExport").onclick = exportGame;
  $("#btnAI").onclick = aiGenerate;
  $("#btnMcpList").onclick = mcpListTools;
  $("#btnMcpCall").onclick = mcpCall;
  $("#assetChips").addEventListener("click", (event) => {
    const chip = event.target.closest(".chip");
    if (!chip) return;
    document.querySelectorAll(".chip").forEach((c) => c.classList.toggle("active", c === chip));
    S.filter = chip.dataset.kind;
    renderAssets();
  });

  window.addEventListener("keydown", (event) => {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "s") {
      event.preventDefault();
      saveProject(false);
    } else if ((event.ctrlKey || event.metaKey) && event.key === "Enter") {
      event.preventDefault();
      buildGame();
    } else if (event.key === "Escape" && !els.modal.classList.contains("hidden")) {
      closeModal();
    }
  });

  window.addEventListener("beforeunload", () => {
    if (S.dirty && S.project) {
      const data = JSON.stringify({ slug: S.project.slug, script: els.editor.value });
      navigator.sendBeacon("/api/project/save", new Blob([data], { type: "application/json" }));
    }
  });

  // ---------------------------------------------------------------- utils
  function escapeHtml(text) {
    return String(text ?? "").replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
  }
  function escapeAttr(text) { return escapeHtml(text).replace(/"/g, "&quot;"); }

  boot();
})();

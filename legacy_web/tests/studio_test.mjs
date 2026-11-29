import { JSDOM, VirtualConsole } from "jsdom";

const base = "http://127.0.0.1:8765";
const vc = new VirtualConsole();
vc.on("jsdomError", (e) => console.error("JSDOM:", e.message));

const dom = await JSDOM.fromURL(base + "/", {
  resources: "usable",
  runScripts: "dangerously",
  pretendToBeVisual: true,
  virtualConsole: vc,
  beforeParse(window) {
    window.fetch = (input, init) => {
      const url = typeof input === "string" && input.startsWith("/") ? new URL(input, base).href : input;
      return globalThis.fetch(url, init);
    };
    window.confirm = () => true;
    window.navigator.sendBeacon = () => true;
  },
});

const { window } = dom;
const wait = (ms) => new Promise((r) => setTimeout(r, ms));
const $ = (sel) => window.document.querySelector(sel);

await wait(2000);
console.log("projects:", [...$("#projectSelect").options].map((o) => o.textContent));
console.log("editor has title:", $("#editor").value.includes("@title"));
console.log("title input:", $("#projectTitle").value);
console.log("assets:", $("#assetGrid").querySelectorAll(".asset-card").length);
console.log("ai model:", $("#aiModel").textContent);
console.log("save state:", $("#saveState").textContent);

$("#btnBuild").dispatchEvent(new window.MouseEvent("click", { bubbles: true }));
await wait(1500);
console.log("diagnostics:", $("#diagList").textContent.trim().slice(0, 80));
console.log("preview disabled:", $("#btnPreview").disabled);
console.log("status:", $("#statusText").textContent);

$("#btnMcpList").dispatchEvent(new window.MouseEvent("click", { bubbles: true }));
await wait(1500);
console.log("mcp tools:", [...$("#mcpTool").options].map((o) => o.value));
console.log("mcp result:", $("#mcpResult").textContent.slice(0, 50));

process.exit(0);

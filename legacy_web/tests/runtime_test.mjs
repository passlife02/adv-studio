import { JSDOM, VirtualConsole } from "jsdom";

const url = "http://127.0.0.1:8765/preview/demo/?start=1";
const vc = new VirtualConsole();
vc.on("jsdomError", (e) => console.error("JSDOM:", e.message));

const dom = await JSDOM.fromURL(url, {
  resources: "usable",
  runScripts: "dangerously",
  pretendToBeVisual: true,
  virtualConsole: vc,
  beforeParse(window) {
    const origCreate = window.document.createElement.bind(window.document);
    window.document.createElement = function (tag, opts) {
      const el = origCreate(tag, opts);
      if (String(tag).toLowerCase() === "img") {
        Object.defineProperty(el, "naturalWidth", { value: 600, configurable: true });
        Object.defineProperty(el, "naturalHeight", { value: 900, configurable: true });
        Object.defineProperty(el, "src", {
          configurable: true,
          get() { return ""; },
          set() { setTimeout(() => el.onload && el.onload(), 5); },
        });
      }
      return el;
    };
    window.Image = function () { return window.document.createElement("img"); };
    window.Audio = class {
      constructor(src) { this.src = src; this.volume = 0; this.loop = false; }
      play() { return Promise.resolve(); }
      pause() {}
    };
  },
});

const { window } = dom;
const wait = (ms) => new Promise((r) => setTimeout(r, ms));
const $ = (id) => window.document.getElementById(id);
const stage = $("stage");

await wait(700);
console.log("title:", $("game-title").textContent);

async function click() {
  stage.dispatchEvent(new window.MouseEvent("click", { bubbles: true }));
  await wait(450);
}

for (let i = 0; i < 8; i += 1) {
  const choices = $("choices").querySelectorAll(".choice-btn");
  console.log(
    i,
    "name=" + JSON.stringify($("name-box").textContent),
    "text=" + JSON.stringify($("text-box").textContent.slice(0, 30)),
    "sprites=" + $("sprites").children.length,
    "choices=" + choices.length
  );
  if (choices.length) {
    choices[0].dispatchEvent(new window.MouseEvent("click", { bubbles: true }));
    await wait(900);
    console.log("picked:", JSON.stringify($("text-box").textContent.slice(0, 40)));
    break;
  }
  await click();
}

const endVisible = !$("end-screen").classList.contains("hidden");
console.log("end visible:", endVisible);
process.exit(0);

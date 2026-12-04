#!/usr/bin/env node
// 由 allydeck-glyph.svg 生成 AllyDeck 的全部 PNG 图标（可重复执行）。
// 依赖：Node 18+ 和一个 Chromium 内核浏览器（Chrome / Edge），用无头截图渲染 SVG，无需 npm 包。
//   node packaging/icon/generate-icons.mjs            （自动查找 Chrome/Edge；也可设 CHROME=浏览器路径）
// 输出：
//   src/AllyDeck.Package/GameBar/Icons/icon[.light].targetsize-{16,20,24,32,44,256}.png  Game Bar 工具栏 / 主页菜单 / 标题栏（官方文档：PublicFolder\Icons）
//   src/AllyDeck.Package/Images/*  与  src/AllyDeck.GameBarWidget/Assets/*  开始菜单 / 应用列表 / 商店 / 启动图（Square44 另带 targetsize 与 altform-unplated / lightunplated 变体）
import { execFileSync } from "node:child_process";
import { existsSync, mkdirSync, readFileSync, writeFileSync, rmSync, mkdtempSync, copyFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, dirname } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const root = join(here, "..", "..");
const svgSrc = readFileSync(join(here, "allydeck-glyph.svg"), "utf8");
const inner = svgSrc.replace(/^[\s\S]*?<svg[^>]*>/, "").replace(/<\/svg>\s*$/, "");

const PLATE = "#3d4452";
const WHITE = "#ffffff";
const DARK = "#1f2430";
const SCALES = [100, 125, 150, 200, 400];

function findChrome() {
  const c = [process.env.CHROME,
    "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
    "/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge",
    "C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe",
    "C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe",
    "/usr/bin/google-chrome", "/usr/bin/chromium", "/usr/bin/chromium-browser"].filter(Boolean);
  const p = c.find((x) => existsSync(x));
  if (!p) throw new Error("找不到 Chrome / Edge，请设置环境变量 CHROME");
  return p;
}
const chrome = findChrome();
const tmp = mkdtempSync(join(tmpdir(), "allydeck-icon-"));

// 字形外框：viewBox 裁成方形并略微上移，使字形视觉居中、几乎铺满（文档建议除 1px 边外铺满）
function glyph(color, box, x, y) {
  return `<svg xmlns="http://www.w3.org/2000/svg" x="${x}" y="${y}" width="${box}" height="${box}" viewBox="0.7 0.2 22.6 22.6" fill="none" stroke="${color}" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${inner}</svg>`;
}

// spec: { w, h, plate: null | {radius(0..0.5 of min side)} | "full", color, box(字形占短边比例) }
function render(file, spec) {
  const { w, h, plate, color, box } = spec;
  const side = Math.round(Math.min(w, h) * box);
  const gx = (w - side) / 2, gy = (h - side) / 2;
  let bg = "";
  if (plate === "full") bg = `<rect width="${w}" height="${h}" fill="${PLATE}"/>`;
  else if (plate) bg = `<rect width="${w}" height="${h}" rx="${plate.radius * Math.min(w, h)}" fill="${PLATE}"/>`;
  const html = `<!doctype html><meta charset="utf-8"><style>html,body{margin:0;background:transparent}svg{display:block}</style>` +
    `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}">${bg}${glyph(color, side, gx, gy)}</svg>`;
  const htmlFile = join(tmp, "i.html");
  writeFileSync(htmlFile, html);
  mkdirSync(dirname(file), { recursive: true });
  execFileSync(chrome, ["--headless=new", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=1",
    "--default-background-color=00000000", `--window-size=${w},${h}`, `--screenshot=${file}`, "file://" + htmlFile],
    { stdio: "ignore" });
  if (!existsSync(file)) throw new Error("渲染失败：" + file);
}

const jobs = [];
const add = (file, spec) => jobs.push([file, spec]);
const R = { radius: 0.2 };

// 1) Game Bar 工具栏 / 主页菜单 / 标题栏：透明底，深色主题白线、浅色主题深线
const gbIcons = join(root, "src/AllyDeck.Package/GameBar/Icons");
for (const s of [16, 20, 24, 32, 44, 256]) {
  add(join(gbIcons, `icon.targetsize-${s}.png`), { w: s, h: s, plate: null, color: WHITE, box: 1 });
  add(join(gbIcons, `icon.light.targetsize-${s}.png`), { w: s, h: s, plate: null, color: DARK, box: 1 });
}

// 2) 开始菜单 / 应用列表 / 商店 / 启动图
function tiles(dir) {
  const sc = (name, w, h, plate, box) => {
    // 100% 缩放就是无后缀的基础文件（同时存在 .scale-100 会让 MakePri 看到重复候选）
    for (const s of SCALES.filter((x) => x !== 100)) add(join(dir, `${name}.scale-${s}.png`), { w: Math.round(w * s / 100), h: Math.round(h * s / 100), plate, color: WHITE, box });
    add(join(dir, `${name}.png`), { w, h, plate, color: WHITE, box });
  };
  sc("Square44x44Logo", 44, 44, R, 0.62);
  sc("Square150x150Logo", 150, 150, R, 0.56);
  sc("Wide310x150Logo", 310, 150, { radius: 0.12 }, 0.56);
  sc("StoreLogo", 50, 50, R, 0.62);
  sc("SplashScreen", 620, 300, "full", 0.4);
  for (const s of [16, 20, 24, 30, 32, 36, 40, 44, 48, 60, 64, 72, 80, 96, 256]) {
    add(join(dir, `Square44x44Logo.targetsize-${s}.png`), { w: s, h: s, plate: R, color: WHITE, box: 0.62 });
    add(join(dir, `Square44x44Logo.targetsize-${s}_altform-unplated.png`), { w: s, h: s, plate: null, color: WHITE, box: 1 });
    add(join(dir, `Square44x44Logo.targetsize-${s}_altform-lightunplated.png`), { w: s, h: s, plate: null, color: DARK, box: 1 });
  }
}
tiles(join(root, "src/AllyDeck.Package/Images"));

// 3) 独立编译 UWP 项目用的 Assets：只需 manifest 引用的 5 个基础文件
const assets = join(root, "src/AllyDeck.GameBarWidget/Assets");
const base = join(root, "src/AllyDeck.Package/Images");

try {
  jobs.forEach(([f, s], i) => { render(f, s); if (i % 20 === 0) console.log(`${i + 1}/${jobs.length}`); });
  mkdirSync(assets, { recursive: true });
  for (const n of ["Square44x44Logo", "Square150x150Logo", "Wide310x150Logo", "StoreLogo", "SplashScreen"]) {
    copyFileSync(join(base, `${n}.png`), join(assets, `${n}.png`));
  }
  console.log(`完成：${jobs.length} 个 PNG`);
} finally {
  rmSync(tmp, { recursive: true, force: true });
}

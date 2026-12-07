// Setup page. Talks to FsxLearningCenter.Setup.exe through WebView2 (window.chrome.webview); opened in a browser it uses
// sample data ("preview") so the look can be checked anywhere. Messages:
//   page -> host: {cmd:"sources"} | {cmd:"browse", kind:"iso"|"folder", target} | {cmd:"theme", name}
//                 | {cmd:"install", args:[...]} | {cmd:"answer", text} | {cmd:"close"}
//   host -> page: {type:"sources", data} | {type:"browsed", target, path} | {type:"line", text}
//                 | {type:"ask", what:"acceleration", drive} | {type:"done", code}
"use strict";

const $ = id => document.getElementById(id);
const pages = ["theme", "source", "msfs", "install"];
let page = 0, sources = null, installing = false, finished = false;

// ------------------------------------------------------------------ host
const host = window.chrome && window.chrome.webview ? {
  send: m => window.chrome.webview.postMessage(m),
  on: f => window.chrome.webview.addEventListener("message", e => f(e.data)),
} : preview();

host.on(m => {
  switch (m.type) {
    case "sources":
      // again when a disc goes in or out of a drive (the host watches the drives): only the drives change
      if (sources && m.refresh) { sources.drives = m.data.drives; fillDrives(true); update(); }
      else { sources = m.data; fillSources(); }
      break;
    case "browsed":
      if (m.path) {
        $(m.target).value = m.path;
        if (m.target.startsWith("iso")) pick("iso");
        if (m.target === "fs2002") { fs2002None = false; $("fs2002Have").hidden = true; }
      }
      update(); break;
    case "line": logLine(m.text); break;
    case "ask": ask(m); break;
    case "done": done(m.code); break;
  }
});

// ------------------------------------------------------------------ theme
function setTheme(name, save = true) {
  document.body.className = "theme-" + name;
  if (save) host.send({ cmd: "theme", name });
}
document.querySelectorAll("input[name=theme]").forEach(r => r.onchange = () => setTheme(r.value));

// ------------------------------------------------------------------ sources
function fillSources() {
  const s = sources;
  // the theme saved last time (settings.json, shared with the Mission Center)
  const theme = (s.theme || "FSX").toLowerCase();
  const radio = document.querySelector(`input[name=theme][value=${theme}]`);
  if (radio && !radio.checked) { radio.checked = true; setTheme(theme, false); }
  enable("steam", !!s.steam, s.steam || "not installed");
  enable("boxed", !!s.boxed, s.boxed || "not installed");
  const drives = s.drives || [];
  const withDisc = fillDrives(false);
  // clips already taken from an FS2002 image: kept unless "None"
  fs2002Kept = !!s.fs2002;
  $("fs2002Have").hidden = !fs2002Kept;
  // the only source there is, else the remembered one, else Steam, else boxed
  const available = ["steam", "boxed"].filter(k => s[k]);
  const chosen = s.last && (s.last !== "dvd" || drives.length) ? s.last : available[0] || (withDisc ? "dvd" : null);
  if (chosen) pick(chosen);
  // MSFS 2024
  $("msfsList").innerHTML = (s.msfs || []).map(m => `<li><b>${m.edition}</b><small>${m.community}</small></li>`).join("")
    || `<li><b>MSFS 2024 not found.</b><small>Start MSFS 2024 once, close it and run the setup again.</small></li>`;
  $("msfsNote").textContent = s.msfs2020Shared ? "MSFS 2020 shares this packages folder: the lessons go in Community2024, which MSFS 2020 never reads." : "";
  fillEditions();
  $("autostart").checked = s.autoStart !== false;
  $("pilotName").value = s.pilotName || "";
  driveInfo();
  update();
}

// the drive list; keeps the chosen drive unless a drive with an FSX disc is found and the chosen one has none
function fillDrives(refresh) {
  const drives = sources.drives || [];
  const before = $("drive").value;
  enable("dvd", drives.length > 0, drives.length ? "" : "no DVD drive");
  $("drive").innerHTML = drives.map(d => `<option value="${d.root}">${d.root}${d.disc ? "  - " + d.disc : ""}</option>`).join("");
  const withDisc = drives.find(d => d.disc === "FSX DVD 1") || drives.find(d => d.disc);
  const kept = refresh && drives.find(d => d.root === before);
  $("drive").value = kept && (kept.disc || !withDisc) ? kept.root : withDisc ? withDisc.root : (drives[0]?.root ?? "");
  // a disc put in after the start: the DVD becomes the source if none was chosen
  if (refresh && withDisc && !source()) pick("dvd");
  driveInfo();
  return withDisc;
}

function enable(kind, on, path) {
  const label = $("opt-" + kind);
  label.classList.toggle("off", !on);
  label.querySelector("input").disabled = !on;
  const small = label.querySelector(".path");
  if (small) small.textContent = path;
}

function pick(kind) {
  const r = document.querySelector(`input[name=source][value=${kind}]`);
  if (r && !r.disabled) r.checked = true;
  showSubs();
}
function source() { const r = document.querySelector("input[name=source]:checked"); return r ? r.value : null; }
function showSubs() { document.querySelectorAll(".sub").forEach(s => s.hidden = s.dataset.sub !== source()); }
document.querySelectorAll("input[name=source]").forEach(r => r.onchange = () => { showSubs(); update(); });

function driveInfo() {
  const d = (sources?.drives || []).find(x => x.root === $("drive").value);
  $("driveInfo").textContent = d && !d.disc ? "no FSX disc in this drive" : "";
  $("recheck").hidden = !(d && !d.disc);
}
$("recheck").onclick = () => { $("driveInfo").textContent = "reading the drive..."; host.send({ cmd: "drives" }); };
$("drive").onchange = () => { driveInfo(); update(); };
let fs2002Kept = false, fs2002None = false;
document.querySelectorAll("[data-browse]").forEach(b => b.onclick = () =>
  host.send({ cmd: "browse", kind: "iso", target: b.dataset.browse }));
$("fs2002None").onclick = () => { $("fs2002").value = ""; fs2002None = true; $("fs2002Have").hidden = true; update(); };

// ------------------------------------------------------------------ MSFS 2024 edition (§7)
// the host sends, for each edition, what gets installed; the drop-down starts on the last edition chosen, else on the
// one the aircraft found suggest (the higher editions give the same lessons as the Deluxe)
function fillEditions() {
  const eds = sources.editions || [];
  $("edition").innerHTML = eds.map(e => `<option value="${e.key}">${e.name}</option>`).join("");
  if (sources.edition) $("edition").value = sources.edition;
  $("editionInfo").textContent = sources.editionGuessed ? "from the airplanes found in your MSFS 2024" : "";
  // 7/12: every edition gives the same lessons (the airplanes found decide): no drop-down, the airplanes instead
  const choose = sources.editionMatters !== false;
  const found = sources.found || [];
  $("editionLegend").textContent = choose ? "Your edition" : "Your airplanes";
  $("editionRow").hidden = !choose;
  $("editionNote").hidden = !choose;
  $("foundAircraft").hidden = choose;
  $("foundAircraft").textContent = found.length ? "Found in your MSFS 2024: " + found.join(", ") + "." : "";
  showPlan();
}
function showPlan() {
  const e = (sources?.editions || []).find(x => x.key === $("edition").value);
  const marks = { ok: "\u2714", g1000: "!", skip: "\u2716" };
  $("plan").innerHTML = e ? e.rows.map(r => `<li class="${r.status}"><i>${marks[r.status]}</i><b>${r.level}</b> <span>(${r.lessons})</span><small>${r.text}</small></li>`).join("") : "";
}
$("edition").onchange = () => { $("editionInfo").textContent = ""; showPlan(); };

// ------------------------------------------------------------------ pages
function show(i) {
  page = i;
  pages.forEach((p, k) => {
    $("page-" + p).hidden = k !== i;
    const li = document.querySelector(`#steps li[data-page=${p}]`);
    li.classList.toggle("on", k === i);
    li.classList.toggle("done", k < i);
    if (k === i) $("wintab").textContent = "Setup - " + li.textContent;
  });
  update();
}

function problem() {
  if (pages[page] !== "source") return null;
  const s = source();
  if (!s) return "Choose where your FSX files are.";
  if (s === "dvd") {
    const d = (sources?.drives || []).find(x => x.root === $("drive").value);
    if (!d || d.disc !== "FSX DVD 1") return "Insert FSX DVD 1 in the drive.";
  }
  if (s === "iso" && !$("iso1").value) return "Choose the image of FSX DVD 1.";
  return null;
}

function update() {
  const p = problem();
  $("back").disabled = page === 0 || installing;
  $("back").hidden = finished;
  $("next").hidden = page === pages.length - 1;
  $("next").disabled = !!p || (pages[page] === "msfs" && !(sources?.msfs || []).length);
  $("install").hidden = page !== pages.length - 1 || finished;
  $("install").disabled = installing;
  $("close").hidden = !finished;
  $("status").textContent = p || status();
}
function status() {
  if (finished) return "Done";
  if (installing) return "Installing...";
  return ["Choose a theme", "Choose the source of the FSX files", "Check where the lessons go", "Ready"][page];
}
$("back").onclick = () => show(Math.max(0, page - 1));
$("next").onclick = () => show(Math.min(pages.length - 1, page + 1));

// ------------------------------------------------------------------ install
function args() {
  const s = source(), a = ["--source", s];
  if (s === "dvd") { a.push("--drive", $("drive").value); if ($("acceleration").checked) a.push("--acceleration"); }
  if (s === "iso") { a.push("--iso", $("iso1").value); if ($("iso2").value) a.push("--iso", $("iso2").value); }
  // FS2002: the image chosen now, else "none" if asked, else the clips kept from last time
  if ($("edition").value) a.push("--edition", $("edition").value);
  a.push("--autostart", $("autostart").checked ? "yes" : "no");
  a.push("--pilot", $("pilotName").value.trim());
  if ($("fs2002").value) a.push("--fs2002", $("fs2002").value);
  else if (fs2002None || !fs2002Kept) a.push("--fs2002", "none");
  return a;
}
let lines = 0;
$("install").onclick = () => {
  installing = true; lines = 0;
  $("log").textContent = "";
  $("installTitle").textContent = "Installing";
  $("installLead").textContent = "This takes a few minutes. Keep MSFS 2024 closed.";
  update();
  host.send({ cmd: "install", args: args() });
};
function logLine(text) {
  const log = $("log"), row = document.createElement("div");
  row.textContent = text;
  if (/^(Cannot|Error|.*not found)/i.test(text)) row.className = "err";
  log.appendChild(row);
  log.scrollTop = log.scrollHeight;
  lines++;
  // about 140 lines for a whole installation
  $("bar").style.width = Math.min(96, lines / 1.4) + "%";
  $("status").textContent = text;
}
function done(code) {
  installing = false; finished = true;
  if (code === 0) {
    // the end page; the log stays one click away
    $("page-install").hidden = true;
    $("page-done").hidden = false;
    document.querySelector("#steps li[data-page=install]").classList.add("done");
    document.querySelector("#steps li[data-page=install]").classList.remove("on");
  }
  $("bar").style.width = code === 0 ? "100%" : $("bar").style.width;
  $("installTitle").textContent = code === 0 ? "Installed" : "Not installed";
  $("installLead").textContent = code === 0 ? "Start MSFS 2024: Rod's lessons are in Activities > Custom content."
    : "The setup stopped: the reason is in the last lines below.";
  update();
}
$("close").onclick = () => host.send({ cmd: "close" });
$("details").onclick = () => { $("page-done").hidden = true; $("page-install").hidden = false; };

function ask(m) {
  $("askText").textContent = `Take FSX DVD 1 out of ${m.drive} and insert the Acceleration disc, then press OK.`;
  $("ask").hidden = false;
}
$("askOk").onclick = () => { $("ask").hidden = true; host.send({ cmd: "answer", text: "" }); };
$("askSkip").onclick = () => { $("ask").hidden = true; host.send({ cmd: "answer", text: "s" }); };

// ------------------------------------------------------------------ start
show(0);
host.send({ cmd: "sources" });

// ------------------------------------------------------------------ preview in a browser: sample data
function preview() {
  let listener = () => {};
  const reply = m => setTimeout(() => listener(m), 50);
  const params = new URLSearchParams(location.search);
  return {
    on: f => listener = f,
    send: m => {
      if (m.cmd === "sources") reply({ type: "sources", data: {
        steam: "C:\\Program Files (x86)\\Steam\\steamapps\\common\\FSX", boxed: null, last: params.get("source"),
        drives: [{ root: "D:\\", disc: null }, { root: "K:\\", disc: params.has("nodisc") ? null : "FSX DVD 1" }],
        fs2002: "C:\\Users\\pilot\\AppData\\Local\\FsxLearningCenter\\fs2002",
        msfs: [{ edition: "Microsoft Store", community: "C:\\Users\\pilot\\AppData\\Local\\Packages\\Microsoft.Limitless_8wekyb3d8bbwe\\LocalCache\\Packages\\Community2024" }],
        msfs2020Shared: false,
        edition: params.get("edition") || "deluxe", editionGuessed: true,
        editionMatters: !params.has("found"),
        found: params.has("found") ? ["Cessna 172 Skyhawk (Classic)", "Beechcraft Baron G58", "Boeing 737 MAX 8", "Cessna 172 Skyhawk (G1000)"] : [],
        editions: ["standard", "deluxe", "premium", "aviator"].map(k => ({ key: k, name: { standard: "Standard", deluxe: "Deluxe", premium: "Premium Deluxe", aviator: "Aviator" }[k],
          rows: k === "standard" ? [
            { level: "Student Pilot", lessons: 8, status: "g1000", text: "Cessna 172 Skyhawk (G1000): your MSFS 2024 has no Cessna 172 Classic. Rod describes the classic instruments: the lessons tell you where they are on the G1000" },
            { level: "Commercial Pilot", lessons: 4, status: "skip", text: "Not installed: your MSFS 2024 has no Beechcraft Baron G58 (Deluxe edition and up, or bought on the Marketplace)" },
            { level: "Airline Transport Pilot", lessons: 4, status: "ok", text: "Boeing 737 MAX 8" }]
          : [{ level: "Student Pilot", lessons: 8, status: "ok", text: "Cessna 172 Skyhawk (Classic)" }, { level: "Commercial Pilot", lessons: 4, status: "ok", text: "Beechcraft Baron G58" },
             { level: "Airline Transport Pilot", lessons: 4, status: "ok", text: "Boeing 737 MAX 8" }] })) } });
      if (m.cmd === "drives") reply({ type: "sources", refresh: true, data: { drives: [{ root: "D:\\", disc: null }, { root: "K:\\", disc: "FSX DVD 1" }] } });
      if (m.cmd === "browse") reply({ type: "browsed", target: m.target, path: m.target === "fs2002" ? "C:\\Users\\pilot\\Desktop\\FS2002 CD1.iso" : "C:\\Users\\pilot\\Desktop\\FSX Disk 1.iso" });
      if (m.cmd === "install") {
        ["FSX sources:", "  steam: C:\\...\\FSX", "Voice clips: 1172", "Activity: Lesson 1: Straight and Level Flight", "Package written: ...\\Community2024\\FsxLearningCenter_by_matti157"]
          .forEach((t, i) => setTimeout(() => listener({ type: "line", text: t }), 300 * (i + 1)));
        setTimeout(() => listener({ type: "done", code: 0 }), 1900);
      }
    },
  };
}

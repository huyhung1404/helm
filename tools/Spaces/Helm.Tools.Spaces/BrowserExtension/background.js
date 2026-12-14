// Works in Edge, Chrome and Cốc Cốc (all Chromium): load the same folder in each.
// Helm Spaces: tells Helm (on this PC only, 127.0.0.1) which tabs each browser window holds, so a project's browser
// window can open again with its tabs. Nothing is sent anywhere else; private windows are left out.

const PORTS = [47391, 47392, 47393, 47394, 47395];
let port = null;

async function findPort() {
  for (const p of PORTS) {
    try {
      const r = await fetch(`http://127.0.0.1:${p}/helm/spaces/ping`);
      if (r.ok && (await r.json()) === "helm-spaces") return (port = p);
    } catch (e) {
      // Not this one (or Helm is closed).
    }
  }
  return (port = null);
}

const skipped = (url) => !url || /^(edge|chrome|about|devtools|chrome-extension|extension):/i.test(url);

async function report() {
  const windows = await chrome.windows.getAll({ populate: true, windowTypes: ["normal"] });
  const body = {
    userAgent: navigator.userAgent,
    windows: windows
      .filter((w) => !w.incognito)
      .map((w) => ({
        activeTitle: (w.tabs.find((t) => t.active) || {}).title || "",
        urls: w.tabs.map((t) => t.url || t.pendingUrl).filter((u) => !skipped(u)),
      })),
  };
  for (let attempt = 0; attempt < 2; attempt++) {
    if (port === null && (await findPort()) === null) return;
    try {
      const r = await fetch(`http://127.0.0.1:${port}/helm/spaces/browser`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(body),
      });
      if (r.ok) return;
    } catch (e) {
      // Helm restarted on another port: look again.
    }
    port = null;
  }
}

let timer = null;
function soon() {
  clearTimeout(timer);
  timer = setTimeout(report, 700);
}

chrome.tabs.onCreated.addListener(soon);
chrome.tabs.onRemoved.addListener(soon);
chrome.tabs.onActivated.addListener(soon);
chrome.tabs.onMoved.addListener(soon);
chrome.tabs.onAttached.addListener(soon);
chrome.tabs.onDetached.addListener(soon);
chrome.tabs.onUpdated.addListener((_, change) => {
  if (change.url || change.title || change.status === "complete") soon();
});
chrome.windows.onCreated.addListener(soon);
chrome.windows.onRemoved.addListener(soon);
chrome.windows.onFocusChanged.addListener(soon);
chrome.runtime.onStartup.addListener(soon);
chrome.runtime.onInstalled.addListener(soon);
chrome.alarms.create("helm-spaces", { periodInMinutes: 1 });
chrome.alarms.onAlarm.addListener(report);

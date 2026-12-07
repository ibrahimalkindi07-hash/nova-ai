const { app, BrowserWindow, ipcMain, shell, screen } = require("electron");
const path = require("path");
const fs = require("fs");
const os = require("os");
const https = require("https");
const { exec, execFile } = require("child_process");

const CONFIG_PATH = path.join(app.getPath("userData"), "eclipse-config.json");

function loadConfig() {
  try {
    return JSON.parse(fs.readFileSync(CONFIG_PATH, "utf-8"));
  } catch {
    return {};
  }
}

function saveConfig(cfg) {
  fs.writeFileSync(CONFIG_PATH, JSON.stringify(cfg, null, 2));
}

let mainWindow;
let miniBar;

function createMainWindow() {
  mainWindow = new BrowserWindow({
    width: 900,
    height: 760,
    minWidth: 640,
    minHeight: 560,
    frame: false,
    backgroundColor: "#0a0607",
    webPreferences: {
      preload: path.join(__dirname, "preload.js"),
      contextIsolation: true,
      nodeIntegration: false,
    },
  });

  mainWindow.loadFile("index.html");

  mainWindow.on("blur", () => {
    setTimeout(() => {
      if (mainWindow && !mainWindow.isFocused() && !mainWindow.isDestroyed()) {
        showMiniBar();
      }
    }, 250);
  });
  mainWindow.on("focus", () => hideMiniBar());
}

function createMiniBar() {
  const { width } = screen.getPrimaryDisplay().workAreaSize;
  miniBar = new BrowserWindow({
    width: 150,
    height: 44,
    x: width - 166,
    y: 16,
    frame: false,
    transparent: true,
    alwaysOnTop: true,
    resizable: false,
    skipTaskbar: true,
    show: false,
    webPreferences: {
      preload: path.join(__dirname, "preload.js"),
      contextIsolation: true,
      nodeIntegration: false,
    },
  });
  miniBar.loadFile("minibar.html");
}

function showMiniBar() {
  if (miniBar && !miniBar.isDestroyed()) miniBar.show();
}
function hideMiniBar() {
  if (miniBar && !miniBar.isDestroyed()) miniBar.hide();
}

app.whenReady().then(() => {
  createMainWindow();
  createMiniBar();
});

app.on("window-all-closed", () => {
  if (process.platform !== "darwin") app.quit();
});

// ---------------------------------------------------------------------------
// Window controls (frameless window needs manual minimize/close)
// ---------------------------------------------------------------------------
ipcMain.handle("window-minimize", () => mainWindow.minimize());
ipcMain.handle("window-close", () => app.quit());
ipcMain.handle("window-restore-main", () => {
  mainWindow.show();
  mainWindow.focus();
});
ipcMain.handle("update-minibar-state", (event, state) => {
  if (miniBar && !miniBar.isDestroyed()) miniBar.webContents.send("minibar-state", state);
});

let micMuted = false;
ipcMain.handle("toggle-mute", () => {
  micMuted = !micMuted;
  if (mainWindow && !mainWindow.isDestroyed()) {
    mainWindow.webContents.send("mic-muted-changed", micMuted);
  }
  return micMuted;
});

const crypto = require("crypto");

function hashCode(code) {
  return crypto.createHash("sha256").update(code).digest("hex");
}

ipcMain.handle("passcode-status", () => {
  const cfg = loadConfig();
  return { hasPasscode: !!cfg.passcodeHash };
});

ipcMain.handle("passcode-set", (event, code) => {
  const cfg = loadConfig();
  cfg.passcodeHash = hashCode(code);
  saveConfig(cfg);
  return true;
});

ipcMain.handle("passcode-verify", (event, code) => {
  const cfg = loadConfig();
  return cfg.passcodeHash === hashCode(code);
});

// ---------------------------------------------------------------------------
// Config (passcode hash, Gemini key) persisted to disk
// ---------------------------------------------------------------------------
ipcMain.handle("config-get", () => loadConfig());
ipcMain.handle("config-set", (event, partial) => {
  const cfg = { ...loadConfig(), ...partial };
  saveConfig(cfg);
  return cfg;
});

// ---------------------------------------------------------------------------
// Long-term memory - explicit facts the user asks Eclipse to remember
// (preferences, projects, habits), persisted across sessions/restarts.
// ---------------------------------------------------------------------------
ipcMain.handle("memory-get", () => loadConfig().longTermMemory || []);
ipcMain.handle("memory-add", (event, fact) => {
  const cfg = loadConfig();
  cfg.longTermMemory = cfg.longTermMemory || [];
  cfg.longTermMemory.push(fact);
  saveConfig(cfg);
  return cfg.longTermMemory;
});
ipcMain.handle("memory-clear", () => {
  const cfg = loadConfig();
  cfg.longTermMemory = [];
  saveConfig(cfg);
  return [];
});

// ---------------------------------------------------------------------------
// Gemini API proxy - runs in main process so the key never touches devtools
// ---------------------------------------------------------------------------
// Lightweight "what are you doing" awareness - reads just the active window's
// title (e.g. "Chrome - YouTube", "VS Code - main.js"). No screen capture,
// no images, no cost per check - just text, and much more private than
// watching your actual screen.
// ---------------------------------------------------------------------------
function getActiveWindowTitle() {
  return new Promise((resolve) => {
    if (process.platform !== "win32") return resolve(null);
    const psCmd =
      "Add-Type @'\n" +
      "using System;using System.Runtime.InteropServices;using System.Text;\n" +
      "public class W{[DllImport(\"user32.dll\")]public static extern IntPtr GetForegroundWindow();" +
      "[DllImport(\"user32.dll\")]public static extern int GetWindowText(IntPtr h,StringBuilder s,int c);}\n" +
      "'@; $h=[W]::GetForegroundWindow(); $sb=New-Object System.Text.StringBuilder 256; " +
      "[W]::GetWindowText($h,$sb,256) | Out-Null; $sb.ToString()";
    exec(`powershell -command "${psCmd}"`, { timeout: 3000 }, (err, stdout) => {
      resolve(err ? null : stdout.trim() || null);
    });
  });
}

ipcMain.handle("get-active-context", async () => {
  const title = await getActiveWindowTitle();
  return { windowTitle: title };
});


ipcMain.handle("classify-intent", async (event, { text, key }) => {
  const classifierPrompt =
    "You classify a single message into a PC-control action, or decide it's " +
    "just conversation. Respond with ONLY compact JSON, nothing else.\n\n" +
    'Possible actions: "open" (target: app/website/folder name), "close" ' +
    '(target), "search" (target: query), "volume_up", "volume_down", "mute", ' +
    '"screenshot", "lock_pc", "sleep_pc", "shutdown_pc", "restart_pc", ' +
    '"install" (target: app name), "none" (just normal conversation).\n\n' +
    'Format: {"action":"open","target":"notepad"} or {"action":"none"}\n\n' +
    `Message: "${text}"`;

  const payload = JSON.stringify({
    contents: [{ role: "user", parts: [{ text: classifierPrompt }] }],
  });

  try {
    const body = await new Promise((resolve, reject) => {
      const req = https.request(
        {
          hostname: "generativelanguage.googleapis.com",
          path: "/v1beta/models/gemini-flash-lite-latest:generateContent",
          method: "POST",
          headers: {
            "Content-Type": "application/json",
            "x-goog-api-key": key,
            "Content-Length": Buffer.byteLength(payload),
          },
        },
        (res) => {
          let b = "";
          res.on("data", (c) => (b += c));
          res.on("end", () => resolve(b));
        }
      );
      req.on("error", reject);
      req.write(payload);
      req.end();
    });
    const data = JSON.parse(body);
    const raw = data.candidates[0].content.parts[0].text.trim();
    const jsonMatch = raw.match(/\{[\s\S]*\}/);
    return jsonMatch ? JSON.parse(jsonMatch[0]) : { action: "none" };
  } catch {
    return { action: "none" };
  }
});

ipcMain.handle("ask-gemini", async (event, { question, key, history, memory, activeContext }) => {
  const memoryBlock = (memory && memory.length)
    ? "\n\nThings you know about the user from past sessions (long-term memory):\n" +
      memory.map((m) => `- ${m}`).join("\n")
    : "";

  const contextBlock = activeContext && activeContext.windowTitle
    ? `\n\nRight now the user is in this window: "${activeContext.windowTitle}". ` +
      "Use this only if it's actually relevant to their message - don't mention it otherwise."
    : "";

  const systemPrompt =
    "You are Eclipse, a sharp, confident desktop assistant with an edge to " +
    "your personality - cool, a little dangerous, and genuinely fun to talk " +
    "to. Throw in dry humor, playful jabs, or a witty one-liner when it fits " +
    "naturally - don't force a joke into every reply, but don't be flat or " +
    "robotic either. Keep replies short and punchy (1-3 sentences unless " +
    "asked for more), talk like a capable, quick-witted ally who's got " +
    "things handled, not a customer service bot." +
    memoryBlock + contextBlock;

  // Short-term memory: fold recent conversation turns in as real chat
  // history, not just the latest message, so Eclipse has continuity and
  // can resolve "it"/"that"/"the previous one" correctly.
  const contents = [];
  if (history && history.length) {
    for (const turn of history) {
      contents.push({ role: turn.role === "user" ? "user" : "model", parts: [{ text: turn.text }] });
    }
  }
  contents.push({ role: "user", parts: [{ text: question }] });

  const payload = JSON.stringify({
    system_instruction: { parts: [{ text: systemPrompt }] },
    contents,
  });

  const doRequest = () =>
    new Promise((resolve, reject) => {
      const req = https.request(
        {
          hostname: "generativelanguage.googleapis.com",
          path: "/v1beta/models/gemini-flash-lite-latest:generateContent",
          method: "POST",
          headers: {
            "Content-Type": "application/json",
            "x-goog-api-key": key,
            "Content-Length": Buffer.byteLength(payload),
          },
        },
        (res) => {
          let body = "";
          res.on("data", (chunk) => (body += chunk));
          res.on("end", () => resolve({ status: res.statusCode, body }));
        }
      );
      req.on("error", reject);
      req.write(payload);
      req.end();
    });

  try {
    let { status, body } = await doRequest();
    if (status === 503) {
      await new Promise((r) => setTimeout(r, 2500));
      ({ status, body } = await doRequest());
    }
    const data = JSON.parse(body);
    if (status !== 200) {
      return { error: `Gemini error ${status}: ${body.slice(0, 300)}` };
    }
    return { text: data.candidates[0].content.parts[0].text.trim() };
  } catch (e) {
    return { error: `Gemini connection error: ${e.message}` };
  }
});

// ---------------------------------------------------------------------------
// System stats (CPU/RAM/Disk/GPU/Battery/Internet)
// ---------------------------------------------------------------------------
function getCpuPercent() {
  return new Promise((resolve) => {
    const start = os.cpus();
    setTimeout(() => {
      const end = os.cpus();
      let idleDiff = 0,
        totalDiff = 0;
      for (let i = 0; i < start.length; i++) {
        const s = start[i].times,
          e = end[i].times;
        const idle = e.idle - s.idle;
        const total =
          e.user - s.user + (e.nice - s.nice) + (e.sys - s.sys) + idle + (e.irq - s.irq);
        idleDiff += idle;
        totalDiff += total;
      }
      resolve(100 - (100 * idleDiff) / totalDiff);
    }, 250);
  });
}

function getDiskPercent() {
  return new Promise((resolve) => {
    if (process.platform !== "win32") return resolve(null);
    exec(
      "wmic logicaldisk where DeviceID='C:' get Size,FreeSpace /format:value",
      (err, stdout) => {
        if (err) return resolve(null);
        const free = parseFloat((stdout.match(/FreeSpace=(\d+)/) || [])[1]);
        const size = parseFloat((stdout.match(/Size=(\d+)/) || [])[1]);
        if (!free || !size) return resolve(null);
        resolve(((size - free) / size) * 100);
      }
    );
  });
}

function getGpuPercent() {
  return new Promise((resolve) => {
    execFile(
      "nvidia-smi",
      ["--query-gpu=utilization.gpu", "--format=csv,noheader,nounits"],
      (err, stdout) => {
        if (err) return resolve(null);
        resolve(parseFloat(stdout.trim()));
      }
    );
  });
}

function getBatteryPercent() {
  return new Promise((resolve) => {
    if (process.platform !== "win32") return resolve(null);
    exec(
      'powershell "(Get-WmiObject Win32_Battery).EstimatedChargeRemaining"',
      (err, stdout) => {
        const val = parseFloat(stdout);
        resolve(isNaN(val) ? null : val);
      }
    );
  });
}

function checkInternet() {
  return new Promise((resolve) => {
    const req = https.get("https://www.google.com/generate_204", { timeout: 2000 }, (res) => {
      resolve(true);
      res.destroy();
    });
    req.on("error", () => resolve(false));
    req.on("timeout", () => {
      req.destroy();
      resolve(false);
    });
  });
}

ipcMain.handle("get-system-stats", async () => {
  const [cpu, disk, gpu, battery, online] = await Promise.all([
    getCpuPercent(),
    getDiskPercent(),
    getGpuPercent(),
    getBatteryPercent(),
    checkInternet(),
  ]);
  const ram = 100 - (os.freemem() / os.totalmem()) * 100;
  return { cpu, ram, disk, gpu, battery, online };
});

// ---------------------------------------------------------------------------
// App/PC control commands
// ---------------------------------------------------------------------------
const APPS = {
  notepad: "notepad.exe",
  calculator: "calc.exe",
  paint: "mspaint.exe",
  "file explorer": "explorer.exe",
  "task manager": "taskmgr.exe",
  cmd: "cmd.exe",
};
const WEBSITES = {
  youtube: "https://youtube.com",
  google: "https://google.com",
  gmail: "https://mail.google.com",
  whatsapp: "https://web.whatsapp.com",
};
const FOLDERS = {
  documents: path.join(os.homedir(), "Documents"),
  downloads: path.join(os.homedir(), "Downloads"),
  desktop: path.join(os.homedir(), "Desktop"),
  pictures: path.join(os.homedir(), "Pictures"),
};

// Curated safe list - only known, verified apps from Microsoft's own winget
// catalog. Deliberately NOT open-ended, so Eclipse can never be tricked into
// fetching or running an arbitrary file from the internet.
const WINGET_APPS = {
  discord: "Discord.Discord",
  chrome: "Google.Chrome",
  spotify: "Spotify.Spotify",
  vlc: "VideoLAN.VLC",
  steam: "Valve.Steam",
  zoom: "Zoom.Zoom",
  "vs code": "Microsoft.VisualStudioCode",
  firefox: "Mozilla.Firefox",
  obs: "OBSProject.OBSStudio",
};

ipcMain.handle("confirm-install", (event, name) => {
  const pkgId = WINGET_APPS[name];
  if (!pkgId) return false;
  exec(
    `winget install --id ${pkgId} -e --accept-package-agreements --accept-source-agreements`,
    { timeout: 5 * 60 * 1000 },
    (err) => {
      const msg = err
        ? `The install for ${name} didn't finish cleanly - you may need to run it manually.`
        : `${name} finished installing.`;
      if (mainWindow && !mainWindow.isDestroyed()) {
        mainWindow.webContents.send("install-complete", msg);
      }
    }
  );
  return true;
});

ipcMain.handle("run-command", async (event, cmd) => {
  const target = cmd.toLowerCase().trim();

  if (target.startsWith("open ")) {
    const name = target.slice(5).trim();
    if (WEBSITES[name]) {
      shell.openExternal(WEBSITES[name]);
      return `Opening ${name}`;
    }
    if (FOLDERS[name]) {
      shell.openPath(FOLDERS[name]);
      return `Opening your ${name} folder`;
    }
    if (APPS[name]) {
      exec(APPS[name]);
      return `Opening ${name}`;
    }
    return findAndLaunchApp(name);
  }

  if (target.startsWith("close ")) {
    const name = target.slice(6).trim();
    const exeMap = { notepad: "notepad.exe", calculator: "calculatorapp.exe", cmd: "cmd.exe" };
    if (exeMap[name]) {
      exec(`taskkill /f /im ${exeMap[name]}`);
      return `Closing ${name}`;
    }
    return `I don't know the process name for ${name}.`;
  }

  if (target.startsWith("search for ") || target.startsWith("search ")) {
    const q = target.replace("search for ", "").replace("search ", "").trim();
    shell.openExternal(`https://www.google.com/search?q=${encodeURIComponent(q)}`);
    return `Searching for ${q}`;
  }

  if (target.includes("volume up")) return sendMediaKey(175, "Turning the volume up");
  if (target.includes("volume down")) return sendMediaKey(174, "Turning the volume down");
  if (target.includes("mute")) return sendMediaKey(173, "Toggling mute");
  if (target.includes("play") || target.includes("pause")) return sendMediaKey(179, "Toggling play/pause");

  if (target.startsWith("install ")) {
    const name = target.slice(8).trim();
    if (WINGET_APPS[name]) {
      return `NEEDS_CONFIRM_INSTALL:${name}`;
    }
    return `I don't have a verified installer mapped for "${name}" yet - I can only install from a curated safe list right now.`;
  }

  if (target.includes("screenshot")) return takeScreenshot();

  if (target.includes("lock") && target.includes("pc")) {
    exec("rundll32.exe user32.dll,LockWorkStation");
    return "Locking your PC";
  }
  if (target.includes("sleep") && (target.includes("pc") || target.includes("computer"))) {
    exec("rundll32.exe powrprof.dll,SetSuspendState 0,1,0");
    return "Putting the PC to sleep";
  }
  if (target.includes("shutdown") && target.includes("pc")) {
    exec("shutdown /s /t 5");
    return "Shutting down the PC in 5 seconds";
  }
  if (target.includes("restart") && target.includes("pc")) {
    exec("shutdown /r /t 5");
    return "Restarting the PC in 5 seconds";
  }

  return null; // not a recognized command - let the renderer fall back to AI
});

function sendMediaKey(code, label) {
  exec(`powershell -command "(New-Object -ComObject WScript.Shell).SendKeys([char]${code})"`);
  return label;
}

function findAndLaunchApp(name) {
  return new Promise((resolve) => {
    const dirs = [
      path.join(process.env.ProgramData || "C:\\ProgramData", "Microsoft/Windows/Start Menu/Programs"),
      path.join(process.env.APPDATA || "", "Microsoft/Windows/Start Menu/Programs"),
    ];
    let candidates = [];
    for (const dir of dirs) {
      candidates = candidates.concat(walkForShortcuts(dir));
    }
    const match = candidates.find((c) => c.name.toLowerCase().includes(name));
    if (match) {
      shell.openPath(match.path);
      resolve(`Found it - opening ${name}`);
    } else {
      resolve(`I couldn't find anything installed called ${name}.`);
    }
  });
}

function walkForShortcuts(dir) {
  let results = [];
  try {
    for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
      const full = path.join(dir, entry.name);
      if (entry.isDirectory()) {
        results = results.concat(walkForShortcuts(full));
      } else if (entry.name.toLowerCase().endsWith(".lnk")) {
        results.push({ name: entry.name.replace(/\.lnk$/i, ""), path: full });
      }
    }
  } catch {
    // ignore unreadable dirs
  }
  return results;
}

function takeScreenshot() {
  return new Promise((resolve) => {
    const outPath = path.join(
      os.homedir(),
      "Desktop",
      `screenshot_${new Date().toISOString().replace(/[:.]/g, "-")}.png`
    );
    const scriptPath = path.join(__dirname, "redact_screenshot.ps1");
    execFile(
      "powershell",
      ["-ExecutionPolicy", "Bypass", "-File", scriptPath, "-OutPath", outPath],
      { timeout: 20000 },
      (err, stdout) => {
        if (err) {
          resolve("I couldn't take a screenshot - something went wrong running the capture script.");
          return;
        }
        if (stdout.includes("REDACTED_OK")) {
          resolve("Screenshot saved to your Desktop - I blacked out anything that looked like a password, key, or card number. Worth a quick glance before sharing it, since this isn't perfect.");
        } else {
          resolve("Screenshot saved to your Desktop. Heads up: on-device text-redaction wasn't available on this PC, so nothing was blurred - double check before sharing it.");
        }
      }
    );
  });
}

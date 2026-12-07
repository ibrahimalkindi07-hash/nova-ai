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
// Gemini API proxy - runs in main process so the key never touches devtools
// ---------------------------------------------------------------------------
ipcMain.handle("ask-gemini", async (event, { question, key }) => {
  const systemPrompt =
    "You are Eclipse, a sharp, confident desktop assistant with an edge to " +
    "your personality - cool, a little dangerous, and genuinely fun to talk " +
    "to. Throw in dry humor, playful jabs, or a witty one-liner when it fits " +
    "naturally - don't force a joke into every reply, but don't be flat or " +
    "robotic either. Keep replies short and punchy (1-3 sentences unless " +
    "asked for more), talk like a capable, quick-witted ally who's got " +
    "things handled, not a customer service bot.";

  const payload = JSON.stringify({
    system_instruction: { parts: [{ text: systemPrompt }] },
    contents: [{ role: "user", parts: [{ text: question }] }],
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
  const outPath = path.join(
    os.homedir(),
    "Desktop",
    `screenshot_${new Date().toISOString().replace(/[:.]/g, "-")}.png`
  );
  const psCmd = `Add-Type -AssemblyName System.Windows.Forms,System.Drawing; $b=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds; $bmp=New-Object System.Drawing.Bitmap $b.Width,$b.Height; $g=[System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($b.Location,[System.Drawing.Point]::Empty,$b.Size); $bmp.Save('${outPath.replace(/\\/g, "\\\\")}')`;
  exec(`powershell -command "${psCmd}"`);
  return `Screenshot saved to your Desktop`;
}

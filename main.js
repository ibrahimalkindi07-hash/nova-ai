const { app, BrowserWindow, ipcMain, desktopCapturer, screen, shell } = require("electron");
const path = require("path");
const fs = require("fs");
const os = require("os");
const { exec } = require("child_process");

const CONFIG_PATH = path.join(app.getPath("userData"), "eclipse_config.json");

function loadConfig() {
  try {
    return JSON.parse(fs.readFileSync(CONFIG_PATH, "utf-8"));
  } catch {
    return {};
  }
}

function saveConfig(cfg) {
  fs.writeFileSync(CONFIG_PATH, JSON.stringify(cfg, null, 2), "utf-8");
}

let mainWindow;

function createWindow() {
  mainWindow = new BrowserWindow({
    width: 1280,
    height: 800,
    minWidth: 980,
    minHeight: 640,
    backgroundColor: "#0a0710",
    frame: false,
    titleBarStyle: "hidden",
    webPreferences: {
      preload: path.join(__dirname, "preload.js"),
      contextIsolation: true,
      nodeIntegration: false,
    },
  });

  mainWindow.loadFile("index.html");
}

app.whenReady().then(() => {
  createWindow();
  app.on("activate", () => {
    if (BrowserWindow.getAllWindows().length === 0) createWindow();
  });
});

app.on("window-all-closed", () => {
  if (process.platform !== "darwin") app.quit();
});

// -- window chrome (frameless, so the decorative dots need real handlers) --
ipcMain.handle("window-control", (_e, action) => {
  if (!mainWindow) return;
  if (action === "close") mainWindow.close();
  else if (action === "minimize") mainWindow.minimize();
  else if (action === "maximize") {
    mainWindow.isMaximized() ? mainWindow.unmaximize() : mainWindow.maximize();
  }
});

// -- persisted config (Gemini key, passcode hash, directives, documents) ---
ipcMain.handle("config-get", () => loadConfig());
ipcMain.handle("config-set", (_e, partial) => {
  const cfg = { ...loadConfig(), ...partial };
  saveConfig(cfg);
  return cfg;
});

// -- live system stats -------------------------------------------------
function cpuPercent() {
  return new Promise((resolve) => {
    const start = os.cpus().map((c) => ({ ...c.times }));
    setTimeout(() => {
      const end = os.cpus().map((c) => ({ ...c.times }));
      let idleDiff = 0, totalDiff = 0;
      for (let i = 0; i < start.length; i++) {
        const s = start[i], e = end[i];
        const sIdle = s.idle, eIdle = e.idle;
        const sTotal = s.user + s.nice + s.sys + s.idle + s.irq;
        const eTotal = e.user + e.nice + e.sys + e.idle + e.irq;
        idleDiff += eIdle - sIdle;
        totalDiff += eTotal - sTotal;
      }
      const pct = totalDiff > 0 ? 100 * (1 - idleDiff / totalDiff) : 0;
      resolve(Math.max(0, Math.min(100, pct)));
    }, 150);
  });
}

function diskPercent() {
  return new Promise((resolve) => {
    const target = process.platform === "win32" ? "C:\\" : "/";
    const cmd =
      process.platform === "win32"
        ? `wmic logicaldisk where "DeviceID='C:'" get Size,FreeSpace /value`
        : `df -k "${target}"`;
    exec(cmd, (err, stdout) => {
      if (err) return resolve(null);
      try {
        if (process.platform === "win32") {
          const free = Number((/FreeSpace=(\d+)/.exec(stdout) || [])[1]);
          const size = Number((/Size=(\d+)/.exec(stdout) || [])[1]);
          if (!size) return resolve(null);
          resolve(100 * (1 - free / size));
        } else {
          const lines = stdout.trim().split("\n");
          const parts = lines[lines.length - 1].split(/\s+/);
          resolve(Number(parts[4].replace("%", "")));
        }
      } catch {
        resolve(null);
      }
    });
  });
}

function batteryPercent() {
  return new Promise((resolve) => {
    if (process.platform === "win32") {
      exec("WMIC PATH Win32_Battery Get EstimatedChargeRemaining", (err, stdout) => {
        if (err) return resolve(null);
        const m = /(\d+)/.exec(stdout.replace(/EstimatedChargeRemaining/, ""));
        resolve(m ? Number(m[1]) : null);
      });
    } else if (process.platform === "darwin") {
      exec("pmset -g batt", (err, stdout) => {
        if (err) return resolve(null);
        const m = /(\d+)%/.exec(stdout);
        resolve(m ? Number(m[1]) : null);
      });
    } else {
      fs.readFile("/sys/class/power_supply/BAT0/capacity", "utf-8", (err, data) => {
        if (err) return resolve(null);
        resolve(Number(data.trim()));
      });
    }
  });
}

ipcMain.handle("get-stats", async () => {
  const [cpu, disk, battery] = await Promise.all([cpuPercent(), diskPercent(), batteryPercent()]);
  const ram = 100 * (1 - os.freemem() / os.totalmem());
  return {
    cpu,
    ram,
    disk,
    battery,
    gpu: null, // no cross-platform way to read this without native deps
    online: true, // renderer double-checks via navigator.onLine
  };
});

// -- command deck actions ------------------------------------------------
ipcMain.handle("run-command", async (_e, action, payload) => {
  const platform = process.platform;
  try {
    switch (action) {
      case "open-path": {
        const target = payload || os.homedir();
        const err = await shell.openPath(target);
        return err
          ? { ok: false, message: `Couldn't open ${target}: ${err}` }
          : { ok: true, message: `Opening ${target}` };
      }

      case "notepad":
        if (platform === "win32") exec("notepad.exe");
        else if (platform === "darwin") exec("open -a TextEdit");
        else exec("gedit || xdg-open .");
        return { ok: true, message: "Opening text editor." };

      case "explorer":
        if (platform === "win32") exec("explorer.exe");
        else if (platform === "darwin") exec("open ~");
        else exec("xdg-open ~");
        return { ok: true, message: "Opening file explorer." };

      case "lock":
        if (platform === "win32") exec("rundll32.exe user32.dll,LockWorkStation");
        else if (platform === "darwin")
          exec(
            "/System/Library/CoreServices/'Menu Extras'/User.menu/Contents/Resources/CGSession -suspend"
          );
        else exec("loginctl lock-session || xdg-screensaver lock");
        return { ok: true, message: "Locking the system." };

      case "sleep":
        if (platform === "win32") exec("rundll32.exe powrprof.dll,SetSuspendState 0,1,0");
        else if (platform === "darwin") exec('osascript -e "tell application \\"Finder\\" to sleep"');
        else exec("systemctl suspend");
        return { ok: true, message: "Putting the system to sleep." };

      case "vol-up":
        if (platform === "win32")
          exec(
            'powershell -c "(New-Object -ComObject WScript.Shell).SendKeys([char]175)"'
          );
        else if (platform === "darwin")
          exec("osascript -e \"set volume output volume (output volume of (get volume settings) + 10)\"");
        else exec("amixer -q sset Master 10%+");
        return { ok: true, message: "Volume up." };

      case "vol-down":
        if (platform === "win32")
          exec(
            'powershell -c "(New-Object -ComObject WScript.Shell).SendKeys([char]174)"'
          );
        else if (platform === "darwin")
          exec("osascript -e \"set volume output volume (output volume of (get volume settings) - 10)\"");
        else exec("amixer -q sset Master 10%-");
        return { ok: true, message: "Volume down." };

      case "screenshot": {
        const primary = screen.getPrimaryDisplay();
        const sources = await desktopCapturer.getSources({
          types: ["screen"],
          thumbnailSize: primary.workAreaSize,
        });
        if (!sources.length) return { ok: false, message: "No screen source available." };
        const png = sources[0].thumbnail.toPNG();
        const outDir = path.join(os.homedir(), "Desktop");
        const dest = path.join(outDir, `eclipse-screenshot-${Date.now()}.png`);
        fs.writeFileSync(dest, png);
        shell.showItemInFolder(dest);
        return { ok: true, message: `Screenshot saved to ${dest}` };
      }

      case "time":
        return { ok: true, message: `It's ${new Date().toLocaleTimeString()}.` };

      default:
        return { ok: false, message: `Unknown command: ${action}` };
    }
  } catch (err) {
    return { ok: false, message: `Couldn't do that: ${err.message}` };
  }
});

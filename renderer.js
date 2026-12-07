// =========================================================================
// ECLIPSE renderer - all UI behavior lives here. No Node APIs used directly;
// everything privileged goes through window.eclipseAPI (see preload.js).
// =========================================================================

const state = {
  cfg: {},
  mode: "idle", // idle | listening | speaking
  messageCount: 0,
  recognizing: false,
};

// -------------------------------------------------------------------------
// Titlebar dots (frameless window controls)
// -------------------------------------------------------------------------
document.getElementById("dot-close").onclick = () => window.eclipseAPI.windowControl("close");
document.getElementById("dot-min").onclick = () => window.eclipseAPI.windowControl("minimize");
document.getElementById("dot-max").onclick = () => window.eclipseAPI.windowControl("maximize");

// -------------------------------------------------------------------------
// Clock
// -------------------------------------------------------------------------
function tickClock() {
  const now = new Date();
  document.getElementById("clock").textContent = now.toLocaleTimeString([], { hour12: false });
}
tickClock();
setInterval(tickClock, 1000);

// -------------------------------------------------------------------------
// Status pills
// -------------------------------------------------------------------------
function refreshPills() {
  const voiceOk = !!(window.SpeechRecognition || window.webkitSpeechRecognition);
  const map = {
    core: true,
    link: !!state.cfg.gemini_api_key,
    online: navigator.onLine,
    voice: voiceOk,
    alive: true,
  };
  document.querySelectorAll(".pill").forEach((el) => {
    el.classList.toggle("active", !!map[el.dataset.key]);
  });
}
window.addEventListener("online", refreshPills);
window.addEventListener("offline", refreshPills);

// -------------------------------------------------------------------------
// Particle-sphere network (the hero visual)
// -------------------------------------------------------------------------
class ParticleSphere {
  constructor(canvas, count = 260) {
    this.canvas = canvas;
    this.ctx = canvas.getContext("2d");
    this.points = [];
    for (let i = 0; i < count; i++) {
      let x, y, z, d;
      do {
        x = Math.random() * 2 - 1;
        y = Math.random() * 2 - 1;
        z = Math.random() * 2 - 1;
        d = x * x + y * y + z * z;
      } while (d > 1 || d < 0.04);
      this.points.push({ x, y, z });
    }
    this.angleY = 0;
    this.angleX = 0.3;
    this.resize();
    window.addEventListener("resize", () => this.resize());
  }

  resize() {
    const rect = this.canvas.getBoundingClientRect();
    const dpr = window.devicePixelRatio || 1;
    this.canvas.width = Math.max(1, rect.width * dpr);
    this.canvas.height = Math.max(1, rect.height * dpr);
    this.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    this.w = rect.width;
    this.h = rect.height;
  }

  colorFor(mode) {
    if (mode === "listening") return [255, 207, 77]; // amber
    if (mode === "speaking") return [255, 154, 77]; // orange
    return [178, 107, 255]; // violet
  }

  frame(dt, mode) {
    const speed = mode === "speaking" ? 0.5 : mode === "listening" ? 0.32 : 0.14;
    this.angleY += dt * speed;
    this.angleX += dt * 0.035;

    const ctx = this.ctx;
    ctx.clearRect(0, 0, this.w, this.h);
    if (!this.w || !this.h) return;

    const cx = this.w / 2, cy = this.h / 2;
    const R = Math.min(this.w, this.h) * 0.37;
    const cosY = Math.cos(this.angleY), sinY = Math.sin(this.angleY);
    const cosX = Math.cos(this.angleX), sinX = Math.sin(this.angleX);
    const now = performance.now();
    const pulse =
      mode === "speaking" ? 1 + 0.07 * Math.sin(now / 110) :
      mode === "listening" ? 1 + 0.035 * Math.sin(now / 220) : 1;

    const proj = [];
    for (const p of this.points) {
      const x1 = p.x * cosY + p.z * sinY;
      const z1 = -p.x * sinY + p.z * cosY;
      const y1 = p.y * cosX - z1 * sinX;
      const z2 = p.y * sinX + z1 * cosX;
      const scale = (1.7 / (1.7 + z2)) * pulse;
      proj.push({
        sx: cx + x1 * R * scale,
        sy: cy + y1 * R * scale,
        depth: (z2 + 1) / 2,
      });
    }

    const [r, g, b] = this.colorFor(mode);
    const maxDist2 = (R * 0.30) ** 2;

    // connecting lines first, so dots sit on top
    ctx.lineWidth = 1;
    for (let i = 0; i < proj.length; i++) {
      const a = proj[i];
      for (let j = i + 1; j < proj.length; j++) {
        const bpt = proj[j];
        const dx = a.sx - bpt.sx, dy = a.sy - bpt.sy;
        const dist2 = dx * dx + dy * dy;
        if (dist2 < maxDist2) {
          const t = 1 - dist2 / maxDist2;
          const alpha = t * 0.16 * ((a.depth + bpt.depth) / 2);
          ctx.strokeStyle = `rgba(${r},${g},${b},${alpha.toFixed(3)})`;
          ctx.beginPath();
          ctx.moveTo(a.sx, a.sy);
          ctx.lineTo(bpt.sx, bpt.sy);
          ctx.stroke();
        }
      }
    }

    // dots
    for (const p of proj) {
      const size = 0.6 + p.depth * 1.7;
      const alpha = 0.25 + p.depth * 0.65;
      ctx.beginPath();
      ctx.arc(p.sx, p.sy, size, 0, Math.PI * 2);
      ctx.fillStyle = `rgba(${r},${g},${b},${alpha.toFixed(3)})`;
      ctx.fill();
    }
  }
}

const sphereCanvas = document.getElementById("sphere");
sphereCanvas.style.filter = "drop-shadow(0 0 28px rgba(178,107,255,0.28))";
const sphere = new ParticleSphere(sphereCanvas);

let lastFrame = performance.now();
function loop() {
  const now = performance.now();
  const dt = Math.min(0.05, (now - lastFrame) / 1000);
  lastFrame = now;
  sphere.frame(dt, state.mode);
  requestAnimationFrame(loop);
}
requestAnimationFrame(loop);

function setMode(mode) {
  state.mode = mode;
  sphereCanvas.style.filter = `drop-shadow(0 0 28px ${
    mode === "listening" ? "rgba(255,207,77,0.30)" :
    mode === "speaking" ? "rgba(255,154,77,0.30)" :
    "rgba(178,107,255,0.28)"
  })`;
  const statusEl = document.getElementById("kpi-status");
  statusEl.classList.remove("state-listening", "state-speaking");
  if (mode === "listening") {
    statusEl.textContent = "LISTENING...";
    statusEl.classList.add("state-listening");
  } else if (mode === "speaking") {
    statusEl.textContent = "SPEAKING...";
    statusEl.classList.add("state-speaking");
  } else {
    statusEl.textContent = "READY.";
  }
}

// -------------------------------------------------------------------------
// System stat sparklines
// -------------------------------------------------------------------------
const STAT_DEFS = [
  { key: "cpu", label: "CPU" },
  { key: "ram", label: "RAM" },
  { key: "disk", label: "DISK" },
  { key: "gpu", label: "GPU" },
  { key: "battery", label: "BATTERY" },
  { key: "internet", label: "INTERNET" },
];
const HISTORY_LEN = 40;
const stats = {}; // key -> { current, target, history, valueEl, canvas, ctx }

function buildStatRows() {
  const list = document.getElementById("stat-list");
  for (const def of STAT_DEFS) {
    const row = document.createElement("div");
    row.className = "stat-row";
    row.innerHTML = `
      <div class="stat-row-head">
        <span class="stat-label">${def.label}</span>
        <span class="stat-value" id="stat-val-${def.key}">--</span>
      </div>
      <canvas class="stat-canvas" id="stat-canvas-${def.key}"></canvas>
    `;
    list.appendChild(row);
    const canvas = row.querySelector("canvas");
    stats[def.key] = {
      current: 0,
      target: 0,
      history: new Array(HISTORY_LEN).fill(0),
      valueEl: row.querySelector(".stat-value"),
      canvas,
      ctx: canvas.getContext("2d"),
    };
  }
}
buildStatRows();

function lerpColor(hex1, hex2, t) {
  const c1 = parseInt(hex1.slice(1), 16), c2 = parseInt(hex2.slice(1), 16);
  const r1 = (c1 >> 16) & 255, g1 = (c1 >> 8) & 255, b1 = c1 & 255;
  const r2 = (c2 >> 16) & 255, g2 = (c2 >> 8) & 255, b2 = c2 & 255;
  const r = Math.round(r1 + (r2 - r1) * t);
  const g = Math.round(g1 + (g2 - g1) * t);
  const b = Math.round(b1 + (b2 - b1) * t);
  return `rgb(${r},${g},${b})`;
}

function drawSparkline(s, hot) {
  const canvas = s.canvas;
  const rect = canvas.getBoundingClientRect();
  const dpr = window.devicePixelRatio || 1;
  if (canvas.width !== rect.width * dpr || canvas.height !== rect.height * dpr) {
    canvas.width = Math.max(1, rect.width * dpr);
    canvas.height = Math.max(1, rect.height * dpr);
  }
  const ctx = s.ctx;
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  const w = rect.width, h = rect.height;
  ctx.clearRect(0, 0, w, h);

  const color = hot ? "#ffcf4d" : "#b26bff";
  const n = s.history.length;
  const pad = 2;
  const step = (w - pad * 2) / (n - 1);
  ctx.beginPath();
  const pts = [];
  s.history.forEach((v, i) => {
    const x = pad + i * step;
    const y = h - pad - (Math.max(0, Math.min(100, v)) / 100) * (h - pad * 2);
    pts.push([x, y]);
  });
  ctx.moveTo(pad, h);
  pts.forEach(([x, y]) => ctx.lineTo(x, y));
  ctx.lineTo(w - pad, h);
  ctx.closePath();
  ctx.fillStyle = lerpColor(color, "#120b1c", 0.86);
  ctx.fill();

  ctx.beginPath();
  pts.forEach(([x, y], i) => (i === 0 ? ctx.moveTo(x, y) : ctx.lineTo(x, y)));
  ctx.strokeStyle = color;
  ctx.lineWidth = 1.2;
  ctx.stroke();

  const [lx, ly] = pts[pts.length - 1];
  ctx.beginPath();
  ctx.arc(lx, ly, 2, 0, Math.PI * 2);
  ctx.fillStyle = color;
  ctx.fill();
}

function animateStats() {
  for (const key in stats) {
    const s = stats[key];
    s.current += (s.target - s.current) * 0.15;
    s.history.push(s.current);
    if (s.history.length > HISTORY_LEN) s.history.shift();

    const hot = s.current > 88 && key !== "internet";
    drawSparkline(s, hot);

    if (key === "internet") {
      s.valueEl.textContent = navigator.onLine ? "Online" : "Offline";
    } else if (key === "battery" && s.target === null) {
      s.valueEl.textContent = "N/A";
    } else if (key === "gpu" && s.target === null) {
      s.valueEl.textContent = "N/A";
    } else {
      s.valueEl.textContent = `${Math.round(s.current)}%`;
    }
  }
  requestAnimationFrame(() => setTimeout(animateStats, 60));
}
animateStats();

async function pollStats() {
  try {
    const data = await window.eclipseAPI.getStats();
    stats.cpu.target = data.cpu ?? 0;
    stats.ram.target = data.ram ?? 0;
    stats.disk.target = data.disk ?? 0;
    stats.gpu.target = data.gpu; // null -> shown as N/A
    stats.battery.target = data.battery; // null -> shown as N/A
    stats.internet.target = navigator.onLine ? 100 : 0;
  } catch (e) {
    // stats service unavailable this tick - keep showing last known values
  }
  setTimeout(pollStats, 2500);
}
pollStats();

// -------------------------------------------------------------------------
// Directives / Documents / Schedule (persisted via eclipseAPI config)
// -------------------------------------------------------------------------
function uid() {
  return Date.now().toString(36) + Math.random().toString(36).slice(2, 6);
}

async function saveCfgPatch(patch) {
  state.cfg = await window.eclipseAPI.configSet(patch);
}

function renderDirectives() {
  const ul = document.getElementById("directive-list");
  const items = state.cfg.directives || [];
  document.getElementById("directive-count").textContent = items.length;
  ul.innerHTML = "";
  if (!items.length) {
    ul.innerHTML = `<li class="empty-hint">nothing queued</li>`;
    return;
  }
  items.forEach((item) => {
    const li = document.createElement("li");
    if (item.done) li.classList.add("done");
    li.innerHTML = `
      <span class="marker">${item.done ? "✓" : "›"}</span>
      <span class="item-text">${escapeHtml(item.text)}</span>
      <button class="remove-btn">&times;</button>
    `;
    li.querySelector(".item-text").onclick = () => {
      item.done = !item.done;
      saveCfgPatch({ directives: items });
      renderDirectives();
    };
    li.querySelector(".remove-btn").onclick = () => {
      const next = items.filter((i) => i.id !== item.id);
      saveCfgPatch({ directives: next });
      renderDirectives();
    };
    ul.appendChild(li);
  });
}

function renderSchedule() {
  const ul = document.getElementById("schedule-list");
  const items = (state.cfg.schedule || []).slice().sort((a, b) => a.time.localeCompare(b.time));
  document.getElementById("schedule-count").textContent = items.length;
  ul.innerHTML = "";
  if (!items.length) {
    ul.innerHTML = `<li class="empty-hint">no scheduled items</li>`;
    return;
  }
  items.forEach((item) => {
    const li = document.createElement("li");
    li.innerHTML = `
      <span class="item-time">${escapeHtml(item.time)}</span>
      <span class="item-text">${escapeHtml(item.text)}</span>
      <button class="remove-btn">&times;</button>
    `;
    li.querySelector(".remove-btn").onclick = () => {
      const next = (state.cfg.schedule || []).filter((i) => i.id !== item.id);
      saveCfgPatch({ schedule: next });
      renderSchedule();
    };
    ul.appendChild(li);
  });
}

const DEFAULT_DOCS = [
  { name: "Desktop", meta: "folder", path: "desktop" },
  { name: "Documents", meta: "folder", path: "documents" },
  { name: "Downloads", meta: "folder", path: "downloads" },
  { name: "Pictures", meta: "folder", path: "pictures" },
];

function renderDocs() {
  const ul = document.getElementById("doc-list");
  ul.innerHTML = "";
  DEFAULT_DOCS.forEach((doc) => {
    const li = document.createElement("li");
    li.innerHTML = `<span class="doc-name">${doc.name}</span><span class="doc-meta">${doc.meta}</span>`;
    li.onclick = async () => {
      const res = await window.eclipseAPI.runCommand("open-path", specialFolder(doc.path));
      logActivity(res.message);
    };
    ul.appendChild(li);
  });
}

function specialFolder(kind) {
  // The main process resolves "~" via os.homedir() when path is a bare name,
  // so send a conventional subfolder name under the home directory.
  const map = {
    desktop: "Desktop",
    documents: "Documents",
    downloads: "Downloads",
    pictures: "Pictures",
  };
  return map[kind] || "";
}

function escapeHtml(s) {
  const div = document.createElement("div");
  div.textContent = s;
  return div.innerHTML;
}

document.getElementById("directive-form").addEventListener("submit", (e) => {
  e.preventDefault();
  const input = document.getElementById("directive-input");
  const text = input.value.trim();
  if (!text) return;
  const items = state.cfg.directives || [];
  items.push({ id: uid(), text, done: false });
  saveCfgPatch({ directives: items });
  input.value = "";
  renderDirectives();
  logActivity(`Directive added: ${text}`);
});

document.getElementById("schedule-form").addEventListener("submit", (e) => {
  e.preventDefault();
  const timeInput = document.getElementById("schedule-time");
  const textInput = document.getElementById("schedule-input");
  const text = textInput.value.trim();
  const time = timeInput.value.trim() || "--:--";
  if (!text) return;
  const items = state.cfg.schedule || [];
  items.push({ id: uid(), time, text });
  saveCfgPatch({ schedule: items });
  timeInput.value = "";
  textInput.value = "";
  renderSchedule();
  logActivity(`Scheduled "${text}" at ${time}`);
});

// -------------------------------------------------------------------------
// Activity feed
// -------------------------------------------------------------------------
function logActivity(message) {
  const ul = document.getElementById("activity-list");
  const li = document.createElement("li");
  const time = new Date().toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
  li.innerHTML = `<span class="activity-time">${time}</span>${escapeHtml(message)}`;
  ul.prepend(li);
  while (ul.children.length > 40) ul.removeChild(ul.lastChild);
}

// -------------------------------------------------------------------------
// Command deck
// -------------------------------------------------------------------------
document.querySelectorAll(".deck-btn").forEach((btn) => {
  btn.addEventListener("click", async () => {
    const cmd = btn.dataset.cmd;
    logActivity(`Running: ${btn.textContent}`);
    const res = await window.eclipseAPI.runCommand(cmd);
    logActivity(res.message);
    if (cmd === "time") appendChat("ECLIPSE", res.message);
  });
});

// -------------------------------------------------------------------------
// Chat + Gemini
// -------------------------------------------------------------------------
function appendChat(who, text) {
  const log = document.getElementById("chat-log");
  const line = document.createElement("div");
  const whoClass = who === "You" ? "who-you" : "who-eclipse";
  line.innerHTML = `<span class="${whoClass}">${who}:</span> ${escapeHtml(text)}`;
  log.appendChild(line);
  log.scrollTop = log.scrollHeight;
}

function bumpMessageCount() {
  state.messageCount += 1;
  document.getElementById("kpi-number").textContent = state.messageCount;
}

async function askGemini(question) {
  const key = state.cfg.gemini_api_key;
  if (!key) {
    return "I don't have a Gemini key yet - add one from the settings gear up top and I can answer anything.";
  }
  const systemPrompt =
    "You are Eclipse, a sharp, confident desktop assistant with an edge to your personality - " +
    "cool and a little dangerous, never robotic or corporate. Keep replies short and punchy " +
    "(1-3 sentences unless asked for more).";
  try {
    const resp = await fetch(
      `https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent?key=${key}`,
      {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          system_instruction: { parts: [{ text: systemPrompt }] },
          contents: [{ role: "user", parts: [{ text: question }] }],
        }),
      }
    );
    if (!resp.ok) {
      if (resp.status === 400 || resp.status === 403) {
        return "Your Gemini key looks invalid or out of quota - check it in Google AI Studio.";
      }
      return "I couldn't reach Gemini right now.";
    }
    const data = await resp.json();
    return data.candidates[0].content.parts[0].text.trim();
  } catch (e) {
    return "I couldn't reach Gemini - check your internet connection.";
  }
}

function speak(text) {
  if (!("speechSynthesis" in window)) return;
  const utter = new SpeechSynthesisUtterance(text);
  utter.onstart = () => setMode("speaking");
  utter.onend = () => setMode("idle");
  speechSynthesis.cancel();
  speechSynthesis.speak(utter);
}

async function handleUserMessage(text) {
  appendChat("You", text);
  bumpMessageCount();
  logActivity(`You: ${text}`);
  const reply = await askGemini(text);
  appendChat("ECLIPSE", reply);
  bumpMessageCount();
  logActivity(`Eclipse replied`);
  speak(reply);
}

document.getElementById("chat-form").addEventListener("submit", (e) => {
  e.preventDefault();
  const input = document.getElementById("chat-input");
  const text = input.value.trim();
  if (!text) return;
  input.value = "";
  handleUserMessage(text);
});

// -------------------------------------------------------------------------
// Voice input (Web Speech API - built into Chromium, no packages needed)
// -------------------------------------------------------------------------
const SpeechRecognitionImpl = window.SpeechRecognition || window.webkitSpeechRecognition;
const micBtn = document.getElementById("mic-btn");

if (SpeechRecognitionImpl) {
  const recognizer = new SpeechRecognitionImpl();
  recognizer.continuous = false;
  recognizer.interimResults = false;
  recognizer.lang = "en-US";

  recognizer.onstart = () => {
    state.recognizing = true;
    micBtn.classList.add("active");
    setMode("listening");
  };
  recognizer.onend = () => {
    state.recognizing = false;
    micBtn.classList.remove("active");
    if (state.mode === "listening") setMode("idle");
  };
  recognizer.onresult = (event) => {
    const text = event.results[0][0].transcript;
    handleUserMessage(text);
  };
  recognizer.onerror = () => {
    state.recognizing = false;
    micBtn.classList.remove("active");
    setMode("idle");
  };

  micBtn.addEventListener("click", () => {
    if (state.recognizing) {
      recognizer.stop();
    } else {
      recognizer.start();
    }
  });
} else {
  micBtn.disabled = true;
  micBtn.title = "Speech recognition not available in this build of Electron";
}

// -------------------------------------------------------------------------
// Settings modal
// -------------------------------------------------------------------------
const backdrop = document.getElementById("settings-backdrop");
document.getElementById("settings-btn").onclick = () => {
  document.getElementById("gemini-key-input").value = state.cfg.gemini_api_key || "";
  backdrop.classList.add("open");
};
document.getElementById("settings-close").onclick = () => backdrop.classList.remove("open");
backdrop.addEventListener("click", (e) => {
  if (e.target === backdrop) backdrop.classList.remove("open");
});
document.getElementById("save-key-btn").onclick = async () => {
  const key = document.getElementById("gemini-key-input").value.trim();
  await saveCfgPatch({ gemini_api_key: key });
  refreshPills();
  logActivity("Gemini key saved.");
  backdrop.classList.remove("open");
};

// -------------------------------------------------------------------------
// Boot
// -------------------------------------------------------------------------
(async function boot() {
  state.cfg = await window.eclipseAPI.configGet();
  refreshPills();
  renderDirectives();
  renderSchedule();
  renderDocs();
  logActivity("Eclipse initialized.");
  appendChat("ECLIPSE", "Hey, I'm up. Type something, hit the mic, or run a command from the deck.");
  setMode("idle");
})();

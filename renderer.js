// ---------------------------------------------------------------------------
// Ember particle background
// ---------------------------------------------------------------------------
const canvas = document.getElementById("embers");
const ctx = canvas.getContext("2d");
function resize() { canvas.width = innerWidth; canvas.height = innerHeight; }
resize();
addEventListener("resize", resize);

const embers = Array.from({ length: 40 }, () => ({
  x: Math.random() * innerWidth,
  y: innerHeight + Math.random() * innerHeight,
  r: 0.6 + Math.random() * 1.8,
  speed: 0.15 + Math.random() * 0.5,
  drift: (Math.random() - 0.5) * 0.3,
  glow: 0.15 + Math.random() * 0.35,
}));

function drawEmbers() {
  ctx.clearRect(0, 0, canvas.width, canvas.height);
  for (const e of embers) {
    e.y -= e.speed;
    e.x += e.drift;
    if (e.y < -10) { e.y = innerHeight + 10; e.x = Math.random() * innerWidth; }
    const grad = ctx.createRadialGradient(e.x, e.y, 0, e.x, e.y, e.r * 6);
    grad.addColorStop(0, `rgba(255,80,60,${e.glow})`);
    grad.addColorStop(1, "rgba(255,80,60,0)");
    ctx.fillStyle = grad;
    ctx.beginPath(); ctx.arc(e.x, e.y, e.r * 6, 0, 7); ctx.fill();
    ctx.fillStyle = `rgba(255,180,120,${e.glow + 0.3})`;
    ctx.beginPath(); ctx.arc(e.x, e.y, e.r, 0, 7); ctx.fill();
  }
  requestAnimationFrame(drawEmbers);
}
drawEmbers();

// ---------------------------------------------------------------------------
// Window controls
// ---------------------------------------------------------------------------
document.getElementById("minBtn").onclick = () => window.eclipse.minimizeWindow();
document.getElementById("closeBtn").onclick = () => window.eclipse.closeWindow();

// ---------------------------------------------------------------------------
// Passcode gate
// ---------------------------------------------------------------------------
const lockEl = document.getElementById("lock");
const lockInput = document.getElementById("lockInput");
const lockBtn = document.getElementById("lockBtn");
const lockMsg = document.getElementById("lockMsg");
const lockHint = document.getElementById("lockHint");

let creatingPasscode = false;
let firstPasscodeEntry = null;

async function initLock() {
  const { hasPasscode } = await window.eclipse.passcodeStatus();
  creatingPasscode = !hasPasscode;
  lockHint.textContent = hasPasscode
    ? "Enter your passcode to start Eclipse."
    : "No passcode set yet. Create one now - only you should know it.";
  lockInput.focus();
}
initLock();

async function submitLock() {
  const code = lockInput.value.trim();
  if (code.length < 3) {
    lockMsg.textContent = "Use at least 3 characters.";
    return;
  }
  if (creatingPasscode) {
    if (firstPasscodeEntry === null) {
      firstPasscodeEntry = code;
      lockHint.textContent = "Confirm your passcode:";
      lockInput.value = "";
      lockMsg.textContent = "";
      return;
    }
    if (code !== firstPasscodeEntry) {
      lockMsg.textContent = "Didn't match - try again.";
      firstPasscodeEntry = null;
      lockInput.value = "";
      lockHint.textContent = "No passcode set yet. Create one now:";
      return;
    }
    await window.eclipse.passcodeSet(code);
    unlockApp();
    return;
  }
  const ok = await window.eclipse.passcodeVerify(code);
  if (ok) {
    unlockApp();
  } else {
    lockMsg.textContent = "Incorrect passcode.";
    lockInput.value = "";
  }
}
lockBtn.onclick = submitLock;
lockInput.addEventListener("keydown", (e) => { if (e.key === "Enter") submitLock(); });

function unlockApp() {
  lockEl.style.display = "none";
  runBootSequence();
}

// ---------------------------------------------------------------------------
// Boot sequence
// ---------------------------------------------------------------------------
function runBootSequence() {
  const boot = document.getElementById("boot");
  boot.classList.add("active");
  setTimeout(() => {
    boot.classList.add("fadeOut");
    setTimeout(() => {
      boot.style.display = "none";
      document.getElementById("app").style.display = "flex";
      startApp();
    }, 650);
  }, 2000);
}

// ---------------------------------------------------------------------------
// Main app logic
// ---------------------------------------------------------------------------
let geminiKey = "";
let isListening = false;
let isSpeaking = false;
let handsFreeOn = false;
let wakeWordOn = false;
let recognizer = null;

// Short-term memory: recent turns this session, so Eclipse has real
// continuity and can resolve "it"/"that"/"the previous one" naturally.
let conversationHistory = [];
const MAX_HISTORY_TURNS = 12;

// Long-term memory: explicit facts, persisted to disk across restarts.
let longTermMemory = [];

async function startApp() {
  const cfg = await window.eclipse.getConfig();
  geminiKey = cfg.geminiKey || "";
  selectedVoiceName = cfg.voiceName || null;
  document.getElementById("geminiKey").value = geminiKey;

  longTermMemory = await window.eclipse.memoryGet();

  directives = cfg.directives || [];
  schedule = cfg.schedule || [];
  renderDirectives();
  renderSchedule();
  renderDocs();
  logActivity("Eclipse initialized.");

  addMsg("ECLIPSE", "Hey, I'm up and ready. Type something, hit Speak, or flip on Hands-free mode.");
  speak("Hey, I'm Eclipse. What's up?");

  tickClock();
  setInterval(tickClock, 1000);
  pollStats();
  setInterval(pollStats, 3000);

  setupSpeechRecognition();
}

function tickClock() {
  const now = new Date();
  const time = now.toLocaleTimeString([], { hour: "2-digit", minute: "2-digit", second: "2-digit", hour12: false });
  document.getElementById("clock").textContent = time;
}

const SPARK_LEN = 40;
const sparkHistory = {
  cpu: new Array(SPARK_LEN).fill(0),
  ram: new Array(SPARK_LEN).fill(0),
  disk: new Array(SPARK_LEN).fill(0),
  gpu: new Array(SPARK_LEN).fill(0),
  batt: new Array(SPARK_LEN).fill(0),
  net: new Array(SPARK_LEN).fill(0),
};

async function pollStats() {
  const s = await window.eclipse.getSystemStats();
  setSpark("cpu", s.cpu);
  setSpark("ram", s.ram);
  setSpark("disk", s.disk);
  setSpark("gpu", s.gpu);
  setSpark("batt", s.battery);
  setSpark("net", s.online ? 100 : 0, s.online ? "Online" : "Offline");

  const tag = document.getElementById("tagOnline");
  if (tag) tag.classList.toggle("on", !!s.online);
}

function setSpark(prefix, value, overrideLabel) {
  const val = document.getElementById(prefix + "Val");
  const canvas = document.getElementById(prefix + "Spark");
  const hist = sparkHistory[prefix];

  const usable = value === null || value === undefined || isNaN(value) ? 0 : Math.min(100, Math.max(0, value));
  hist.push(usable);
  if (hist.length > SPARK_LEN) hist.shift();

  if (overrideLabel) {
    val.textContent = overrideLabel;
  } else if (value === null || value === undefined || isNaN(value)) {
    val.textContent = "N/A";
  } else {
    val.textContent = Math.round(value) + "%";
  }

  drawSparkline(canvas, hist, usable > 88 && prefix !== "net");
}

function drawSparkline(canvas, hist, hot) {
  const rect = canvas.getBoundingClientRect();
  const dpr = window.devicePixelRatio || 1;
  const w = rect.width || 148, h = rect.height || 20;
  if (canvas.width !== Math.round(w * dpr) || canvas.height !== Math.round(h * dpr)) {
    canvas.width = Math.max(1, Math.round(w * dpr));
    canvas.height = Math.max(1, Math.round(h * dpr));
  }
  const ctx = canvas.getContext("2d");
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  ctx.clearRect(0, 0, w, h);

  const color = hot ? "#ff4d4d" : "#b26bff";
  const n = hist.length;
  const pad = 2;
  const step = (w - pad * 2) / (n - 1);
  const pts = hist.map((v, i) => [pad + i * step, h - pad - (v / 100) * (h - pad * 2)]);

  ctx.beginPath();
  ctx.moveTo(pad, h);
  pts.forEach(([x, y]) => ctx.lineTo(x, y));
  ctx.lineTo(w - pad, h);
  ctx.closePath();
  ctx.fillStyle = hot ? "rgba(255,77,77,0.12)" : "rgba(178,107,255,0.12)";
  ctx.fill();

  ctx.beginPath();
  pts.forEach(([x, y], i) => (i === 0 ? ctx.moveTo(x, y) : ctx.lineTo(x, y)));
  ctx.strokeStyle = color;
  ctx.lineWidth = 1.1;
  ctx.stroke();

  const [lx, ly] = pts[pts.length - 1];
  ctx.beginPath();
  ctx.arc(lx, ly, 1.8, 0, Math.PI * 2);
  ctx.fillStyle = color;
  ctx.fill();
}

// ---------------------------------------------------------------------------
// Chat log + orb state
// ---------------------------------------------------------------------------
let messageCount = 0;
function addMsg(who, text) {
  const log = document.getElementById("log");
  const div = document.createElement("div");
  div.className = "msg";
  div.innerHTML = `<span class="who ${who === "ECLIPSE" ? "eclipse" : "user"}">${who}</span>${escapeHtml(text)}`;
  log.appendChild(div);
  log.scrollTop = log.scrollHeight;
  messageCount++;
  const counterEl = document.getElementById("msgCount");
  if (counterEl) counterEl.textContent = messageCount;
}
function escapeHtml(s) {
  return s.replace(/[&<>]/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;" }[c]));
}

let currentOrbState = "ready";
function setOrbState(state) {
  currentOrbState = state;
  const caption = document.getElementById("statusCaption");
  const dot = document.getElementById("statusDot");
  if (state === "speaking") {
    caption.textContent = "S P E A K I N G . . .";
    caption.style.color = "#ff7a1a";
    dot.style.color = "#ff7a1a";
  } else if (state === "listening") {
    caption.textContent = "L I S T E N I N G . . .";
    caption.style.color = "var(--amber)";
    dot.style.color = "var(--amber)";
  } else {
    caption.textContent = "R E A D Y";
    caption.style.color = "var(--purple)";
    dot.style.color = "var(--purple)";
  }
  window.eclipse.updateMiniBarState(state);
}

// ---------------------------------------------------------------------------
// Particle-network sphere - replaces the old flat gradient orb
// ---------------------------------------------------------------------------
const pCanvas = document.getElementById("particleCanvas");
const pCtx = pCanvas.getContext("2d");
let pNodes = [];

function initParticleSphere() {
  const n = 240;
  pNodes = [];
  for (let i = 0; i < n; i++) {
    const theta = Math.random() * Math.PI * 2;
    const phi = Math.acos(2 * Math.random() - 1);
    // slight radius jitter so the cloud reads as volumetric, not a hollow shell
    const rJitter = 0.72 + Math.random() * 0.28;
    pNodes.push({ theta, phi, rJitter, twinklePhase: Math.random() * Math.PI * 2 });
  }
}
initParticleSphere();

function resizeParticleCanvas() {
  const rect = pCanvas.parentElement.getBoundingClientRect();
  pCanvas.width = rect.width;
  pCanvas.height = rect.height;
}
resizeParticleCanvas();
addEventListener("resize", resizeParticleCanvas);

let sphereRotation = 0;
function drawParticleSphere() {
  const w = pCanvas.width, h = pCanvas.height;
  pCtx.clearRect(0, 0, w, h);
  const cx = w / 2, cy = h / 2;
  const radius = Math.min(w, h) * 0.28;

  const colors = {
    ready: [178, 107, 255],
    listening: [255, 176, 0],
    speaking: [255, 122, 26],
  };
  const [r, g, b] = colors[currentOrbState] || colors.ready;

  sphereRotation += currentOrbState === "listening" ? 0.006 : 0.0025;

  const projected = pNodes.map((node) => {
    const theta = node.theta + sphereRotation;
    const jr = node.rJitter;
    const x = Math.sin(node.phi) * Math.cos(theta) * jr;
    const y = Math.cos(node.phi) * jr;
    const z = Math.sin(node.phi) * Math.sin(theta) * jr;
    const scale = 1 / (2 - z);
    return {
      x: cx + x * radius * scale,
      y: cy + y * radius * scale,
      z, scale,
      twinkle: 0.5 + 0.5 * Math.sin(Date.now() / 800 + node.twinklePhase),
    };
  });

  // connecting lines between nearby nodes (shorter reach + lower alpha than
  // before, since there are more than 2x the points now - keeps it hazy
  // rather than a solid mess)
  for (let i = 0; i < projected.length; i++) {
    for (let j = i + 1; j < projected.length; j++) {
      const a = projected[i], bN = projected[j];
      const dx = a.x - bN.x, dy = a.y - bN.y;
      const dist = Math.sqrt(dx * dx + dy * dy);
      if (dist < radius * 0.22) {
        const alpha = (1 - dist / (radius * 0.22)) * 0.14 * ((a.scale + bN.scale) / 2);
        pCtx.strokeStyle = `rgba(${r},${g},${b},${alpha})`;
        pCtx.lineWidth = 0.5;
        pCtx.beginPath();
        pCtx.moveTo(a.x, a.y);
        pCtx.lineTo(bN.x, bN.y);
        pCtx.stroke();
      }
    }
  }

  // nodes themselves
  for (const p of projected) {
    const size = 0.9 * p.scale;
    const alpha = 0.3 + 0.5 * p.twinkle * p.scale;
    pCtx.beginPath();
    pCtx.arc(p.x, p.y, size, 0, Math.PI * 2);
    pCtx.fillStyle = `rgba(${Math.min(255, r + 60)},${Math.min(255, g + 60)},${Math.min(255, b + 60)},${alpha})`;
    pCtx.fill();
  }

  requestAnimationFrame(drawParticleSphere);
}
drawParticleSphere();

// ---------------------------------------------------------------------------
// Command Deck - quick-action buttons wired to real commands
// ---------------------------------------------------------------------------
document.querySelectorAll(".deckBtn").forEach((btn) => {
  btn.addEventListener("click", () => {
    const cmd = btn.getAttribute("data-cmd");
    logActivity(`Running: ${btn.textContent}`);
    addMsg("You", cmd);
    processCommand(cmd);
  });
});

// ---------------------------------------------------------------------------
// Activity feed - a real log of what Eclipse actually did this session
// ---------------------------------------------------------------------------
function logActivity(message) {
  const ul = document.getElementById("activityList");
  if (!ul) return;
  const li = document.createElement("li");
  const time = new Date().toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
  li.innerHTML = `<span class="atime">${time}</span>${escapeHtml(message)}`;
  ul.prepend(li);
  while (ul.children.length > 30) ul.removeChild(ul.lastChild);
}

// ---------------------------------------------------------------------------
// Directives - a simple persisted to-do list, left panel
// ---------------------------------------------------------------------------
function uid() {
  return Date.now().toString(36) + Math.random().toString(36).slice(2, 6);
}

async function saveCfgPatch(patch) {
  const cfg = await window.eclipse.setConfig(patch);
  return cfg;
}

let directives = [];
function renderDirectives() {
  const ul = document.getElementById("directiveList");
  const countEl = document.getElementById("directiveCount");
  if (!ul) return;
  countEl.textContent = directives.length ? `[${directives.length}]` : "";
  ul.innerHTML = "";
  if (!directives.length) {
    ul.innerHTML = `<li class="emptyHint">nothing queued</li>`;
    return;
  }
  directives.forEach((item) => {
    const li = document.createElement("li");
    if (item.done) li.classList.add("done");
    li.innerHTML = `<span class="marker">${item.done ? "&check;" : "&rsaquo;"}</span><span class="txt">${escapeHtml(item.text)}</span><button class="rm">&times;</button>`;
    li.querySelector(".txt").onclick = () => {
      item.done = !item.done;
      saveCfgPatch({ directives });
      renderDirectives();
    };
    li.querySelector(".rm").onclick = () => {
      directives = directives.filter((d) => d.id !== item.id);
      saveCfgPatch({ directives });
      renderDirectives();
    };
    ul.appendChild(li);
  });
}

const directiveForm = document.getElementById("directiveForm");
if (directiveForm) {
  directiveForm.addEventListener("submit", (e) => {
    e.preventDefault();
    const input = document.getElementById("directiveInput");
    const text = input.value.trim();
    if (!text) return;
    directives.push({ id: uid(), text, done: false });
    saveCfgPatch({ directives });
    input.value = "";
    renderDirectives();
    logActivity(`Directive added: ${text}`);
  });
}

// ---------------------------------------------------------------------------
// Schedule - a persisted timestamped list, right panel
// ---------------------------------------------------------------------------
let schedule = [];
function renderSchedule() {
  const ul = document.getElementById("scheduleList");
  const countEl = document.getElementById("scheduleCount");
  if (!ul) return;
  const sorted = schedule.slice().sort((a, b) => a.time.localeCompare(b.time));
  countEl.textContent = schedule.length ? `[${schedule.length}]` : "";
  ul.innerHTML = "";
  if (!sorted.length) {
    ul.innerHTML = `<li class="emptyHint">no scheduled items</li>`;
    return;
  }
  sorted.forEach((item) => {
    const li = document.createElement("li");
    li.innerHTML = `<span class="time">${escapeHtml(item.time)}</span><span class="txt">${escapeHtml(item.text)}</span><button class="rm">&times;</button>`;
    li.querySelector(".rm").onclick = () => {
      schedule = schedule.filter((s) => s.id !== item.id);
      saveCfgPatch({ schedule });
      renderSchedule();
    };
    ul.appendChild(li);
  });
}

const scheduleForm = document.getElementById("scheduleForm");
if (scheduleForm) {
  scheduleForm.addEventListener("submit", (e) => {
    e.preventDefault();
    const timeInput = document.getElementById("scheduleTime");
    const textInput = document.getElementById("scheduleInput");
    const text = textInput.value.trim();
    const time = timeInput.value.trim() || "--:--";
    if (!text) return;
    schedule.push({ id: uid(), time, text });
    saveCfgPatch({ schedule });
    timeInput.value = "";
    textInput.value = "";
    renderSchedule();
    logActivity(`Scheduled "${text}" at ${time}`);
  });
}

// ---------------------------------------------------------------------------
// Documents - quick-open shortcuts, reuses the existing "open <folder>"
// command main.js already understands (see FOLDERS in main.js)
// ---------------------------------------------------------------------------
const QUICK_DOCS = [
  { name: "Desktop", cmd: "open desktop" },
  { name: "Documents", cmd: "open documents" },
  { name: "Downloads", cmd: "open downloads" },
  { name: "Pictures", cmd: "open pictures" },
];
function renderDocs() {
  const ul = document.getElementById("docList");
  if (!ul) return;
  ul.innerHTML = "";
  QUICK_DOCS.forEach((doc) => {
    const li = document.createElement("li");
    li.innerHTML = `<span class="docName">${doc.name}</span><span class="docMeta">folder</span>`;
    li.onclick = async () => {
      const msg = await window.eclipse.runCommand(doc.cmd);
      logActivity(msg || `Opening ${doc.name}`);
    };
    ul.appendChild(li);
  });
}

// ---------------------------------------------------------------------------
// Window-awareness toggle (controls whether active-window title is checked)
// ---------------------------------------------------------------------------
let awarenessEnabled = true;
const awarenessBtn = document.getElementById("awarenessToggle");
if (awarenessBtn) {
  awarenessBtn.addEventListener("click", () => {
    awarenessEnabled = !awarenessEnabled;
    awarenessBtn.textContent = awarenessEnabled ? "Awareness: ON" : "Awareness: OFF";
    awarenessBtn.classList.toggle("off", !awarenessEnabled);
  });
}

// ---------------------------------------------------------------------------
// Text-to-speech - picks the most natural-sounding installed voice available,
// and lets you override it manually from the dropdown
// ---------------------------------------------------------------------------
let availableVoices = [];
let selectedVoiceName = null;

// Names that tend to sound noticeably more human than the default robotic
// SAPI voices (Windows 11's "Natural" voices, when installed, are the best).
const PREFERRED_VOICE_HINTS = [
  "natural", "online", "aria", "jenny", "guy", "sonia", "ryan", "libby", "davis",
];

function refreshVoiceList() {
  availableVoices = speechSynthesis.getVoices().filter((v) => v.lang.startsWith("en"));
  if (availableVoices.length === 0) return;

  const select = document.getElementById("voiceSelect");
  const previousValue = select.value;
  select.innerHTML = "";
  availableVoices.forEach((v) => {
    const opt = document.createElement("option");
    opt.value = v.name;
    opt.textContent = v.name.replace(/^Microsoft\s|^Google\s/, "");
    select.appendChild(opt);
  });

  if (previousValue && availableVoices.some((v) => v.name === previousValue)) {
    select.value = previousValue;
    selectedVoiceName = previousValue;
  } else if (!selectedVoiceName) {
    const best = pickBestVoiceAutomatically();
    if (best) { select.value = best.name; selectedVoiceName = best.name; }
  }
}

function pickBestVoiceAutomatically() {
  for (const hint of PREFERRED_VOICE_HINTS) {
    const match = availableVoices.find((v) => v.name.toLowerCase().includes(hint));
    if (match) return match;
  }
  return availableVoices[0] || null;
}

speechSynthesis.onvoiceschanged = refreshVoiceList;
refreshVoiceList();

document.getElementById("voiceSelect").onchange = async (e) => {
  selectedVoiceName = e.target.value;
  await window.eclipse.setConfig({ voiceName: selectedVoiceName });
};

function speak(text) {
  isSpeaking = true;
  setOrbState("speaking");
  const utter = new SpeechSynthesisUtterance(text);

  const chosen = availableVoices.find((v) => v.name === selectedVoiceName);
  if (chosen) utter.voice = chosen;

  // Slightly livelier pacing/pitch than flat defaults - reads less robotic
  // without tipping into "chipmunk" territory.
  utter.rate = 1.02;
  utter.pitch = 1.04;

  utter.onend = () => {
    isSpeaking = false;
    setOrbState(isListening ? "listening" : "ready");
    if (handsFreeOn || wakeWordOn) startListening(wakeWordOn);
  };
  speechSynthesis.speak(utter);
}

// ---------------------------------------------------------------------------
// Speech recognition (built into Chromium)
// ---------------------------------------------------------------------------
function setupSpeechRecognition() {
  const SR = window.SpeechRecognition || window.webkitSpeechRecognition;
  if (!SR) {
    addMsg("ECLIPSE", "Voice isn't supported in this build - text chat still works fine.");
    return;
  }
  recognizer = new SR();
  recognizer.continuous = false;
  recognizer.interimResults = false;
  recognizer.lang = "en-US";

  recognizer.onresult = (event) => {
    const text = event.results[0][0].transcript;
    handleVoiceResult(text);
  };
  recognizer.onerror = () => {
    isListening = false;
    setOrbState("ready");
  };
  recognizer.onend = () => {
    isListening = false;
    document.getElementById("micBtn").classList.remove("listening");
  };
}

function handleVoiceResult(text, waitingForWake = false) {
  if (waitingForWake) {
    const idx = text.toLowerCase().indexOf("eclipse");
    if (idx === -1) {
      if (wakeWordOn) startListening(true);
      return;
    }
    const remainder = text.slice(idx + 7).trim().replace(/^[,.\- ]+/, "");
    if (!remainder) {
      speak("Yes? I'm listening.");
      return;
    }
    addMsg("You", remainder);
    processCommand(remainder);
    return;
  }
  addMsg("You", text);
  processCommand(text);
}

let micMuted = false;
window.eclipse.onMicMutedChanged((muted) => {
  micMuted = muted;
  if (muted) {
    if (recognizer) { try { recognizer.stop(); } catch {} }
    addMsg("ECLIPSE", "Mic muted from the floating bar.");
  } else {
    addMsg("ECLIPSE", "Mic unmuted.");
    if (handsFreeOn) startListening(false);
    if (wakeWordOn) startListening(true);
  }
});

function startListening(waitingForWake = false) {
  if (!recognizer || micMuted) return;
  isListening = true;
  setOrbState("listening");
  document.getElementById("micBtn").classList.add("listening");
  recognizer.onresult = (event) => {
    handleVoiceResult(event.results[0][0].transcript, waitingForWake);
  };
  try { recognizer.start(); } catch { /* already running - ignore */ }
}

document.getElementById("micBtn").onclick = () => startListening(false);

// ---------------------------------------------------------------------------
// Command handling: local fast-path commands (from main.js) -> Gemini fallback
// ---------------------------------------------------------------------------
let pendingInstall = null;

window.eclipse.onInstallComplete((msg) => {
  addMsg("ECLIPSE", msg);
  speak(msg);
  logActivity(msg);
});

async function processCommand(text) {
  const lowered = text.toLowerCase().trim();

  // -- install confirmation -------------------------------------------
  if (pendingInstall && (lowered === "confirm install" || lowered === "yes" || lowered === "confirm")) {
    const name = pendingInstall;
    pendingInstall = null;
    await window.eclipse.confirmInstall(name);
    const msg = `Installing ${name} now in the background - I'll let you know when it's done.`;
    addMsg("ECLIPSE", msg);
    speak(msg);
    return;
  }

  // -- long-term memory commands --------------------------------------
  if (lowered.startsWith("remember that ") || lowered.startsWith("remember ")) {
    const fact = text.replace(/^remember that /i, "").replace(/^remember /i, "").trim();
    longTermMemory = await window.eclipse.memoryAdd(fact);
    const msg = `Got it - I'll remember that.`;
    addMsg("ECLIPSE", msg);
    speak(msg);
    logActivity(`Remembered: ${fact}`);
    return;
  }
  if (lowered.includes("what do you remember") || lowered.includes("what do you know about me")) {
    const msg = longTermMemory.length
      ? "Here's what I've got: " + longTermMemory.join("; ")
      : "Nothing yet - tell me something to remember, like 'remember that I prefer dark mode.'";
    addMsg("ECLIPSE", msg);
    speak(msg);
    return;
  }
  if (lowered.includes("forget everything") || lowered.includes("clear your memory")) {
    longTermMemory = await window.eclipse.memoryClear();
    const msg = "Done - I've cleared everything I remembered.";
    addMsg("ECLIPSE", msg);
    speak(msg);
    return;
  }

  // -- fast-path fixed/keyword commands --------------------------------
  const localReply = await window.eclipse.runCommand(text);
  if (localReply !== null) {
    if (localReply.startsWith("NEEDS_CONFIRM_INSTALL:")) {
      const name = localReply.split(":")[1];
      pendingInstall = name;
      const msg = `Want me to install ${name} using Windows' verified app catalog? Say "confirm install" to proceed.`;
      addMsg("ECLIPSE", msg);
      speak(msg);
      return;
    }
    recordHistory(text, localReply);
    addMsg("ECLIPSE", localReply);
    speak(localReply);
    maybeContinueLoop();
    return;
  }

  if (!geminiKey) {
    const msg = "I didn't catch that as a command, and no AI key is set. " +
      "Add a free Gemini key below, or try 'open notepad', 'what's the time'.";
    addMsg("ECLIPSE", msg);
    speak(msg);
    maybeContinueLoop();
    return;
  }

  // -- natural-language command recognition (before treating it as chat) --
  const intent = await window.eclipse.classifyIntent(text, geminiKey);
  if (intent && intent.action !== "none") {
    const rebuiltCommand = intentToCommandString(intent);
    if (rebuiltCommand) {
      const naturalReply = await window.eclipse.runCommand(rebuiltCommand);
      if (naturalReply !== null && !naturalReply.startsWith("NEEDS_CONFIRM_INSTALL:")) {
        recordHistory(text, naturalReply);
        addMsg("ECLIPSE", naturalReply);
        speak(naturalReply);
        maybeContinueLoop();
        return;
      }
      if (naturalReply && naturalReply.startsWith("NEEDS_CONFIRM_INSTALL:")) {
        const name = naturalReply.split(":")[1];
        pendingInstall = name;
        const msg = `Want me to install ${name} using Windows' verified app catalog? Say "confirm install" to proceed.`;
        addMsg("ECLIPSE", msg);
        speak(msg);
        return;
      }
    }
  }

  // -- normal conversation, with short-term history + long-term memory + context --
  const activeContext = awarenessEnabled ? await window.eclipse.getActiveContext() : null;
  const result = await window.eclipse.askGemini(
    text, geminiKey, conversationHistory, longTermMemory, activeContext
  );
  const reply = result.error || result.text;
  recordHistory(text, reply);
  addMsg("ECLIPSE", reply);
  speak(reply);
  maybeContinueLoop();
}

function intentToCommandString(intent) {
  switch (intent.action) {
    case "open": return `open ${intent.target}`;
    case "close": return `close ${intent.target}`;
    case "search": return `search for ${intent.target}`;
    case "volume_up": return "volume up";
    case "volume_down": return "volume down";
    case "mute": return "mute";
    case "screenshot": return "take a screenshot";
    case "lock_pc": return "lock my pc";
    case "sleep_pc": return "sleep my pc";
    case "shutdown_pc": return "shutdown pc";
    case "restart_pc": return "restart pc";
    case "install": return `install ${intent.target}`;
    default: return null;
  }
}

function recordHistory(userText, eclipseReply) {
  conversationHistory.push({ role: "user", text: userText });
  conversationHistory.push({ role: "model", text: eclipseReply });
  if (conversationHistory.length > MAX_HISTORY_TURNS * 2) {
    conversationHistory = conversationHistory.slice(-MAX_HISTORY_TURNS * 2);
  }
}

function maybeContinueLoop() {
  // handled by speak()'s onend callback checking handsFreeOn/wakeWordOn
}

// ---------------------------------------------------------------------------
// Text input
// ---------------------------------------------------------------------------
document.getElementById("sendBtn").onclick = submitText;
document.getElementById("input").addEventListener("keydown", (e) => {
  if (e.key === "Enter") submitText();
});
function submitText() {
  const input = document.getElementById("input");
  const text = input.value.trim();
  if (!text) return;
  input.value = "";
  addMsg("You", text);
  processCommand(text);
}

// ---------------------------------------------------------------------------
// Hands-free / wake word toggles
// ---------------------------------------------------------------------------
document.getElementById("handsFree").onchange = (e) => {
  handsFreeOn = e.target.checked;
  if (handsFreeOn) {
    document.getElementById("wakeWord").checked = false;
    wakeWordOn = false;
    startListening(false);
  }
};
document.getElementById("wakeWord").onchange = (e) => {
  wakeWordOn = e.target.checked;
  if (wakeWordOn) {
    document.getElementById("handsFree").checked = false;
    handsFreeOn = false;
    startListening(true);
  }
};

// ---------------------------------------------------------------------------
// Gemini key save
// ---------------------------------------------------------------------------
document.getElementById("saveKeyBtn").onclick = async () => {
  geminiKey = document.getElementById("geminiKey").value.trim();
  await window.eclipse.setConfig({ geminiKey });
  addMsg("ECLIPSE", "Gemini key saved.");
  logActivity("Gemini key saved.");
};

document.getElementById("changePassBtn").onclick = async () => {
  const oldCode = prompt("Enter your current passcode:");
  if (oldCode === null) return;
  const ok = await window.eclipse.passcodeVerify(oldCode);
  if (!ok) { alert("That's not the current passcode."); return; }
  const newCode = prompt("Enter a new passcode:");
  if (!newCode || newCode.length < 3) { alert("Use at least 3 characters."); return; }
  await window.eclipse.passcodeSet(newCode);
  alert("Passcode updated.");
};

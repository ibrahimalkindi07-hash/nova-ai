const { contextBridge, ipcRenderer } = require("electron");

contextBridge.exposeInMainWorld("eclipse", {
  minimizeWindow: () => ipcRenderer.invoke("window-minimize"),
  closeWindow: () => ipcRenderer.invoke("window-close"),
  restoreMain: () => ipcRenderer.invoke("window-restore-main"),
  updateMiniBarState: (state) => ipcRenderer.invoke("update-minibar-state", state),
  onMiniBarState: (cb) => ipcRenderer.on("minibar-state", (event, state) => cb(state)),
  toggleMute: () => ipcRenderer.invoke("toggle-mute"),
  onMicMutedChanged: (cb) => ipcRenderer.on("mic-muted-changed", (event, muted) => cb(muted)),

  getConfig: () => ipcRenderer.invoke("config-get"),
  setConfig: (partial) => ipcRenderer.invoke("config-set", partial),

  passcodeStatus: () => ipcRenderer.invoke("passcode-status"),
  passcodeSet: (code) => ipcRenderer.invoke("passcode-set", code),
  passcodeVerify: (code) => ipcRenderer.invoke("passcode-verify", code),

  askGemini: (question, key, history, memory, activeContext) =>
    ipcRenderer.invoke("ask-gemini", { question, key, history, memory, activeContext }),
  classifyIntent: (text, key) => ipcRenderer.invoke("classify-intent", { text, key }),

  memoryGet: () => ipcRenderer.invoke("memory-get"),
  memoryAdd: (fact) => ipcRenderer.invoke("memory-add", fact),
  memoryClear: () => ipcRenderer.invoke("memory-clear"),

  getActiveContext: () => ipcRenderer.invoke("get-active-context"),

  getSystemStats: () => ipcRenderer.invoke("get-system-stats"),

  runCommand: (cmd) => ipcRenderer.invoke("run-command", cmd),
  confirmInstall: (name) => ipcRenderer.invoke("confirm-install", name),
  onInstallComplete: (cb) => ipcRenderer.on("install-complete", (event, msg) => cb(msg)),
});

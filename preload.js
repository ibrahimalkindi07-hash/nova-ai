const { contextBridge, ipcRenderer } = require("electron");

contextBridge.exposeInMainWorld("eclipse", {
  minimizeWindow: () => ipcRenderer.invoke("window-minimize"),
  closeWindow: () => ipcRenderer.invoke("window-close"),
  restoreMain: () => ipcRenderer.invoke("window-restore-main"),
  updateMiniBarState: (state) => ipcRenderer.invoke("update-minibar-state", state),
  onMiniBarState: (cb) => ipcRenderer.on("minibar-state", (event, state) => cb(state)),

  getConfig: () => ipcRenderer.invoke("config-get"),
  setConfig: (partial) => ipcRenderer.invoke("config-set", partial),

  passcodeStatus: () => ipcRenderer.invoke("passcode-status"),
  passcodeSet: (code) => ipcRenderer.invoke("passcode-set", code),
  passcodeVerify: (code) => ipcRenderer.invoke("passcode-verify", code),

  askGemini: (question, key) => ipcRenderer.invoke("ask-gemini", { question, key }),

  getSystemStats: () => ipcRenderer.invoke("get-system-stats"),

  runCommand: (cmd) => ipcRenderer.invoke("run-command", cmd),
});

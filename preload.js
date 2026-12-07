const { contextBridge, ipcRenderer } = require("electron");

contextBridge.exposeInMainWorld("eclipseAPI", {
  windowControl: (action) => ipcRenderer.invoke("window-control", action),
  getStats: () => ipcRenderer.invoke("get-stats"),
  runCommand: (action, payload) => ipcRenderer.invoke("run-command", action, payload),
  configGet: () => ipcRenderer.invoke("config-get"),
  configSet: (partial) => ipcRenderer.invoke("config-set", partial),
});

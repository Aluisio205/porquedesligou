'use strict';
const { contextBridge, ipcRenderer } = require('electron');
contextBridge.exposeInMainWorld('pqdHost', {
  postMessage: m => ipcRenderer.send('painel', m),
  addEventListener: (_, f) => ipcRenderer.on('painel', (_e, data) => f({ data })),
});

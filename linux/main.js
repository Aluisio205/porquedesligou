'use strict';
const { app, BrowserWindow, protocol, ipcMain, dialog, clipboard, nativeTheme, screen, Menu, session } = require('electron');
const { spawn } = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { coletar } = require('./coletor');
const H = require('./historico');
const M = require('./monitor');

const ORIGEM = 'painel://app', TITULO = 'Por que desligou?';
const args = process.argv.slice(1), opcao = n => { const i = args.indexOf(n); return i >= 0 ? args[i + 1] : null; };
const dias = Math.min(3650, Math.max(1, parseInt(opcao('--dias'), 10) || 90));
const diario = opcao('--diario'); // pasta com o diário de outro computador
const AUTO = path.join(process.env.XDG_CONFIG_HOME || path.join(os.homedir(), '.config'), 'autostart', 'por-que-desligou-monitor.desktop');
let janela = null, html = '', relogio = null, ultima = 0, ocupado = false;

app.setName('por-que-desligou');
// O programa não usa a internet: sem estas opções, o Chromium embutido tenta baixar um dicionário ortográfico
app.commandLine.appendSwitch('host-resolver-rules', 'MAP * ~NOTFOUND');
app.commandLine.appendSwitch('no-proxy-server');
protocol.registerSchemesAsPrivileged([{ scheme: 'painel', privileges: { standard: true, secure: true } }]);
const espera = ms => new Promise(r => setTimeout(r, ms));
const arquivo = n => fs.readFileSync(path.join(__dirname, n));

// ---------- Tema: guardado também aqui para a janela já abrir na cor certa
const PREF = () => path.join(app.getPath('userData'), 'tema');
function lerTema() { try { return { claro: 'light', escuro: 'dark' }[fs.readFileSync(PREF(), 'utf8')] || 'system'; } catch { return 'system'; } }
const fundo = () => nativeTheme.shouldUseDarkColors ? '#0f1514' : '#f3f5f4';

// ---------- Monitor
function ligarMonitor() {
  if (M.ligado()) return;
  // Dentro do AppImage, abre outra cópia dele: o conteúdo some quando a janela fecha
  const [cmd, a, env] = process.env.APPIMAGE ? [process.env.APPIMAGE, ['--monitor'], process.env]
    : [process.execPath, [path.join(__dirname, 'monitor.js')], Object.assign({}, process.env, { ELECTRON_RUN_AS_NODE: '1' })];
  spawn(cmd, a, { detached: true, stdio: 'ignore', env, cwd: os.homedir() }).unref();
}
async function mudarMonitor(ligar) {
  if (ligar) ligarMonitor(); else { const p = M.ligado(); if (p) process.kill(p, 'SIGTERM'); }
  for (let i = 0; i < 80 && !!M.ligado() !== ligar; i++) await espera(100);
  if (!!M.ligado() !== ligar) throw new Error('O monitor não respondeu.');
}
function mudarInicio(ligar) {
  if (!ligar) { fs.rmSync(AUTO, { force: true }); return; }
  const exe = process.env.APPIMAGE;
  if (!exe) throw new Error('O início automático só funciona pelo AppImage.');
  const aspas = '"' + exe.replace(/(["`$\\])/g, '\\$1').replace(/\\/g, '\\\\').replace(/%/g, '%%') + '"';
  fs.mkdirSync(path.dirname(AUTO), { recursive: true });
  fs.writeFileSync(AUTO, `[Desktop Entry]\nType=Application\nName=Por que desligou? (monitor)\nComment=Grava temperatura e uso\nExec=${aspas} --monitor\nTerminal=false\n`);
}
const enviar = m => { if (janela && !janela.isDestroyed()) janela.webContents.send('painel', m); };
const estado = () => enviar({ tipo: 'estado', ligado: !!M.ligado(), inicio: fs.existsSync(AUTO), pawnio: true, admin: true, falha: '' });
function medicoes() {
  const ligado = !!M.ligado(), lista = ligado ? H.aoVivo().filter(x => x[0] > ultima) : [];
  if (lista.length) ultima = lista[lista.length - 1][0];
  enviar({ tipo: 'medicoes', ligado, lista });
}

// ---------- Janelas
function nova(o) {
  const w = new BrowserWindow(Object.assign({ title: TITULO, icon: path.join(__dirname, 'logo.png'), autoHideMenuBar: true, show: false,
    webPreferences: { preload: path.join(__dirname, 'preload.js'), sandbox: true, contextIsolation: true, nodeIntegration: false, devTools: false, spellcheck: false } }, o));
  w.webContents.setWindowOpenHandler(() => ({ action: 'deny' }));
  w.webContents.on('will-navigate', (e, u) => { if (!u.startsWith(ORIGEM + '/')) e.preventDefault(); });
  return w;
}
async function analisar() {
  clearInterval(relogio);
  const antiga = janela;
  const s = nova({ width: 520, height: 320, frame: false, resizable: false, backgroundColor: '#0d2b2a' });
  janela = s;
  await s.loadURL(ORIGEM + '/carregando');
  s.show(); if (antiga && !antiga.isDestroyed()) antiga.destroy();
  try {
    const comeco = Date.now();
    const d = await coletar(dias, (pct, texto) => enviar({ pct, texto }), diario);
    d.monitor = H.interrompidas(d.inicio, M.ligado());
    html = arquivo('painel.html').toString().replace('/*DADOS*/null', () => JSON.stringify(d).replace(/</g, '\\u003c'));
    await espera(Math.max(0, 900 - (Date.now() - comeco)));
    enviar({ pct: 100, texto: 'Pronto' }); await espera(350);
    if (s.isDestroyed()) return;
    const a = screen.getDisplayNearestPoint(screen.getCursorScreenPoint()).workArea;
    const w = nova({ width: Math.round(a.width * .86), height: Math.round(a.height * .9), minWidth: 480, minHeight: 420, center: true, backgroundColor: fundo() });
    janela = w; // antes de carregar: o painel pede o estado do monitor assim que abre
    await w.loadURL(ORIGEM + '/painel');
    w.show(); s.destroy();
  } catch (e) { enviar({ erro: String(e && e.stack || e) }); }
}

ipcMain.on('painel', async (ev, m) => {
  if (!janela || ev.sender !== janela.webContents && !BrowserWindow.fromWebContents(ev.sender) || !m) return;
  if (!ev.senderFrame || !ev.senderFrame.url.startsWith(ORIGEM + '/')) return;
  try {
    switch (m.acao) {
      case 'pronto': ultima = 0; await espera(50); estado(); medicoes(); clearInterval(relogio); relogio = setInterval(medicoes, 2000); break;
      case 'estado': estado(); break;
      case 'monitor': case 'inicio':
        if (ocupado) break;
        ocupado = true;
        try { if (m.acao === 'monitor') await mudarMonitor(!!m.ligar); else mudarInicio(!!m.ligar); } finally { ocupado = false; estado(); }
        break;
      case 'tema': {
        const t = ['claro', 'escuro'].includes(m.tema) ? m.tema : 'auto';
        fs.writeFileSync(PREF(), t); nativeTheme.themeSource = lerTema(); if (janela) janela.setBackgroundColor(fundo()); break; }
      case 'copiar': if (typeof m.texto === 'string' && m.texto) clipboard.writeText(m.texto); break;
      case 'pdf': {
        const h = new Date(), dia = [h.getFullYear(), h.getMonth() + 1, h.getDate()].map(x => String(x).padStart(2, '0')).join('-');
        const r = await dialog.showSaveDialog(janela, { defaultPath: path.join(app.getPath('documents'), `Por que desligou ${dia}.pdf`), filters: [{ name: 'PDF', extensions: ['pdf'] }] });
        if (!r.canceled && r.filePath) fs.writeFileSync(r.filePath, await pdf());
        break; }
      case 'analisar': await analisar(); break;
      case 'fechar': app.quit(); break;
    }
  } catch (e) { dialog.showErrorBox(TITULO, e.message); }
});
const pdf = () => janela.webContents.printToPDF({ printBackground: true, preferCSSPageSize: true });

if (!app.requestSingleInstanceLock()) app.quit();
else {
  app.on('second-instance', () => { if (janela) { if (janela.isMinimized()) janela.restore(); janela.focus(); } });
  app.on('window-all-closed', () => app.quit());
  app.whenReady().then(async () => {
    session.defaultSession.setSpellCheckerEnabled(false);
    session.defaultSession.setSpellCheckerLanguages([]);
    Menu.setApplicationMenu(null);
    nativeTheme.themeSource = lerTema();
    protocol.handle('painel', r => {
      const p = new URL(r.url).pathname, t = { 'content-type': 'text/html; charset=utf-8' };
      if (p === '/carregando') return new Response(arquivo('carregando.html'), { headers: t });
      if (p === '/painel') return new Response(html, { headers: t });
      return new Response('', { status: 404 });
    });
    // Se o AppImage mudou de lugar, conserta o início automático
    try { if (process.env.APPIMAGE && fs.existsSync(AUTO)) mudarInicio(true); } catch { /* segue */ }
    await analisar();
    // Para testes automáticos: grava a tela e o PDF e sai
    const saida = opcao('--testar');
    if (saida) { await espera(1500); fs.writeFileSync(saida + '.png', (await janela.webContents.capturePage()).toPNG()); fs.writeFileSync(saida + '.pdf', await pdf()); app.quit(); }
  });
}

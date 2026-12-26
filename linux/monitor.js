'use strict';
// Processo leve que fica em segundo plano e grava uma medição a cada 2 segundos.
const fs = require('fs');
const os = require('os');
const path = require('path');
const H = require('./historico');
const trava = () => path.join(process.env.XDG_RUNTIME_DIR || path.dirname(H.pasta()), 'por-que-desligou-monitor.pid');

/** pid do monitor ligado, ou 0. Confere a linha de comando porque o número pode ter sido reaproveitado. */
function ligado() {
  try {
    const pid = Number(fs.readFileSync(trava(), 'utf8'));
    return pid > 0 && fs.readFileSync(`/proc/${pid}/cmdline`, 'utf8').includes('monitor.js') ? pid : 0;
  } catch { return 0; }
}

function executar() {
  if (ligado()) return;
  const { Sensores } = require('./sensores'), d = H.pasta();
  fs.mkdirSync(path.dirname(trava()), { recursive: true });
  fs.writeFileSync(trava(), String(process.pid), { mode: 0o600 });
  try { os.setPriority(-5); } catch { /* sem permissão: segue normal */ }
  const s = new Sensores(); let g = null, fim = false;
  const volta = () => {
    try {
      if (!g || g.dia !== new Date().toDateString()) { if (g) g.fechar(); g = null; g = new H.Gravador(d); H.apagarAntigos(d); }
      g.gravar(H.linha(Date.now(), s.medir()));
    } catch (e) { console.error(e.message); }
  };
  const sair = () => {
    if (fim) return; fim = true;
    s.fechar(); if (g) g.fechar();
    try { if (Number(fs.readFileSync(trava(), 'utf8')) === process.pid) fs.unlinkSync(trava()); } catch { /* já saiu */ }
    process.exit(0);
  };
  // O systemd manda SIGTERM ao desligar: marca o fim para não ser confundido com uma queda
  for (const x of ['SIGTERM', 'SIGINT', 'SIGHUP']) process.on(x, sair);
  setTimeout(volta, 300); setInterval(volta, 2000);
}
module.exports = { ligado };
if (require.main === module) executar();

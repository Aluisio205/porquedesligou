'use strict';
// Mesmo formato do Windows: um arquivo por execução ou dia; "#fim" no final indica encerramento normal.
const fs = require('fs');
const os = require('os');
const path = require('path');
const FIM = '#fim', NOME = /^monitor-.*\.csv$/, MIN = 6e4, FINAIS = 10, GUARDAR = 30 * 864e5;
const pasta = () => path.join(process.env.XDG_STATE_HOME || path.join(os.homedir(), '.local/state'), 'por-que-desligou', 'monitor');
const arquivos = d => { try { return fs.readdirSync(d).filter(f => NOME.test(f)).sort(); } catch { return []; } };

class Gravador {
  constructor(d) {
    fs.mkdirSync(d, { recursive: true, mode: 0o700 });
    const z = n => String(n).padStart(2, '0'), a = new Date();
    this.dia = a.toDateString();
    this.nome = `monitor-${a.getFullYear()}${z(a.getMonth() + 1)}${z(a.getDate())}-${z(a.getHours())}${z(a.getMinutes())}${z(a.getSeconds())}-${process.pid}.csv`;
    this.fd = fs.openSync(path.join(d, this.nome), 'wx', 0o600);
    this.gravar('#pqd2');
  }
  // fsync: cada medição chega ao disco e sobrevive a um corte de energia
  gravar(l) { fs.writeSync(this.fd, l + '\n'); fs.fsyncSync(this.fd); }
  fechar() { try { this.gravar(FIM); } catch { /* disco cheio */ } fs.closeSync(this.fd); }
}
const linha = (t, v) => [t, ...v.map(x => x == null ? '' : +x.toFixed(1))].join(';');
function lerLinha(l) {
  const p = l.split(';'), t = Number(p[0]);
  if (p.length !== 8 || !(t > 1e12)) return null;
  const v = p.slice(1).map(x => x === '' ? null : Number(x));
  return v.some(Number.isNaN) ? null : [t, ...v];
}
function final(arq) {
  const fd = fs.openSync(arq, 'r');
  try {
    const n = fs.fstatSync(fd).size, k = Math.min(n, FINAIS * 60 * 80), b = Buffer.alloc(k);
    fs.readSync(fd, b, 0, k, n - k);
    const l = b.toString('latin1').split('\n').map(x => x.replace(/\0/g, '').trim()).filter(Boolean), a = l.map(lerLinha).filter(Boolean);
    return { limpo: l[l.length - 1] === FIM, lista: a.length ? a.filter(x => x[0] >= a[a.length - 1][0] - FINAIS * MIN) : [] };
  } finally { fs.closeSync(fd); }
}
/** Final das gravações que pararam sem aviso. "ativo" é o pid do monitor ligado agora. */
function interrompidas(desde, ativo, d = pasta()) {
  const r = [];
  for (const f of arquivos(d)) {
    if (ativo && f.endsWith('-' + ativo + '.csv') && f === arquivos(d).pop()) continue;
    try { if (fs.statSync(path.join(d, f)).mtimeMs < desde) continue; const x = final(path.join(d, f)); if (!x.limpo && x.lista.length) r.push(x.lista); } catch { /* arquivo ilegível */ }
  }
  return r;
}
function aoVivo(d = pasta()) { const f = arquivos(d).pop(); try { return f ? final(path.join(d, f)).lista : []; } catch { return []; } }
function apagarAntigos(d) { for (const f of arquivos(d)) try { const c = path.join(d, f); if (Date.now() - fs.statSync(c).mtimeMs > GUARDAR) fs.unlinkSync(c); } catch { /* segue */ } }
module.exports = { Gravador, linha, final, interrompidas, aoVivo, apagarAntigos, pasta };

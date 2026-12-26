'use strict';
const fs = require('fs');
const { spawn } = require('child_process');
const { ambiente } = require('./coletor');
const ler = f => { try { return fs.readFileSync(f, 'utf8').trim(); } catch { return ''; } };
const listar = d => { try { return fs.readdirSync(d); } catch { return []; } };
const num = v => v === '' || !Number.isFinite(Number(v)) ? null : Number(v);
const maior = (a, b) => a == null ? b : b == null ? a : Math.max(a, b);
const temp = v => v != null && v > 1 && v < 130 ? v : null;

/** Lê os sensores que o próprio kernel publica em /sys. Não precisa de senha nem de driver extra. */
class Sensores {
  constructor(raiz = '') {
    this.raiz = raiz; this.nv = null; this.nvDados = null; this.tempos = this.lerCpu();
    if (raiz || !fs.existsSync('/proc/driver/nvidia')) return;
    // O nvidia-smi fica aberto e responde a cada 2 s, em vez de ser iniciado a cada medição
    this.nv = spawn('nvidia-smi', ['--query-gpu=temperature.gpu,utilization.gpu,power.draw', '--format=csv,noheader,nounits', '-l', '2'], { env: ambiente(), stdio: ['ignore', 'pipe', 'ignore'] });
    let resto = '';
    this.nv.on('error', () => {});
    this.nv.stdout.on('data', d => {
      const l = (resto + d).split('\n'); resto = l.pop();
      for (const x of l) { const [t, u, w] = x.split(',').map(y => num(y.trim())); this.nvDados = { em: Date.now(), t, u, w }; }
    });
  }
  lerCpu() { const v = ler(this.raiz + '/proc/stat').split('\n')[0].split(/\s+/).slice(1, 9).map(Number); return { total: v.reduce((a, b) => a + b, 0), ocioso: (v[3] || 0) + (v[4] || 0) }; }
  /** Devolve [cpu%, ram%, °C cpu, gpu%, °C gpu, W cpu, W gpu]; null quando não há sensor. */
  medir() {
    const a = this.tempos, b = this.tempos = this.lerCpu(), dt = b.total - a.total;
    const cpu = dt > 0 ? Math.max(0, Math.min(100, 100 * (dt - (b.ocioso - a.ocioso)) / dt)) : null;
    const m = ler(this.raiz + '/proc/meminfo'), kb = n => Number((m.match(new RegExp('^' + n + ':\\s+(\\d+)', 'm')) || [])[1]);
    const ram = kb('MemTotal') ? 100 * (1 - kb('MemAvailable') / kb('MemTotal')) : null;
    let tc = null, tg = null, ug = null, wg = null;
    const H = this.raiz + '/sys/class/hwmon/';
    for (const h of listar(H)) {
      const d = H + h + '/', nome = ler(d + 'name');
      if (/^(coretemp|k10temp|zenpower|cpu_thermal)$/.test(nome)) {
        const s = listar(d).filter(f => /^temp\d+_input$/.test(f)).map(f => [ler(d + f.replace('input', 'label')), temp(num(ler(d + f)) / 1000)]);
        const certo = s.filter(x => /^(Package|Tctl|Tdie)/.test(x[0])), l = certo.length ? certo : s;
        for (const x of l) tc = maior(tc, x[1]);
      } else if (nome === 'amdgpu' || nome === 'nouveau' || nome === 'i915' || nome === 'xe') {
        tg = maior(tg, temp(num(ler(d + 'temp1_input')) / 1000));
        ug = maior(ug, num(ler(d + 'device/gpu_busy_percent')));
        const w = num(ler(d + 'power1_average')) || num(ler(d + 'power1_input'));
        if (w) wg = maior(wg, w / 1e6);
      }
    }
    if (tc == null) {
      const Z = this.raiz + '/sys/class/thermal/';
      for (const z of listar(Z)) if (/^(x86_pkg_temp|cpu.*thermal)$/i.test(ler(Z + z + '/type'))) tc = maior(tc, temp(num(ler(Z + z + '/temp')) / 1000));
    }
    const n = this.nvDados;
    if (n && Date.now() - n.em < 10000) { tg = maior(tg, temp(n.t)); ug = maior(ug, n.u); wg = maior(wg, n.w); }
    return [cpu, ram, tc, ug, tg, null, wg];
  }
  fechar() { if (this.nv) this.nv.kill(); }
}
module.exports = { Sensores };

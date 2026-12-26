'use strict';
// Lê o diário do systemd e os dados do computador (somente leitura) e monta o JSON que o painel usa.
const { execFile, spawn } = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');
const { kernel, servico } = require('./classificar');

const LIMITE = 4000, DIA = 864e5;
const ID = {
  desligar: '98268866d1d54a499c4e98921d93bc40', diarioFim: 'd93fb3c9c24d451a97cea615ce59c00b',
  suspender: '6bbd95ee977941e497c48be27c254128', acordar: '8811e6df2a8e40f58a94cea26f8ebf14',
  despejo: 'fc2e22bc6ee647b6b90729ab34a250b1',
};
const CAMPOS = '--output-fields=MESSAGE,PRIORITY,SYSLOG_IDENTIFIER,_COMM,_TRANSPORT,_BOOT_ID,MESSAGE_ID,COREDUMP_EXE,COREDUMP_COMM,COREDUMP_SIGNAL_NAME,_SYSTEMD_UNIT';

// Os programas do sistema não podem herdar as bibliotecas embutidas no AppImage
function ambiente() {
  const e = Object.assign({}, process.env, { LC_ALL: 'C.UTF-8' });
  delete e.LD_LIBRARY_PATH; delete e.LD_PRELOAD; delete e.ELECTRON_RUN_AS_NODE;
  return e;
}

function rodar(cmd, args, ms = 60000) {
  return new Promise(ok => execFile(cmd, args, { maxBuffer: 512e6, timeout: ms, env: ambiente() },
    (erro, saida, aviso) => ok({ erro, saida: saida || '', aviso: aviso || '' })));
}

const ler = f => { try { return fs.readFileSync(f, 'utf8').trim(); } catch { return ''; } };
const texto = v => Array.isArray(v) ? Buffer.from(v).toString('utf8') : v == null ? '' : String(v);

function registros(saida) {
  const r = [];
  for (const l of saida.split('\n')) {
    if (!l) continue;
    try {
      const o = JSON.parse(l);
      r.push({ t: Math.floor(Number(o.__REALTIME_TIMESTAMP) / 1000), boot: texto(o._BOOT_ID), msg: texto(o.MESSAGE).slice(0, 1200), id: texto(o.MESSAGE_ID),
        nivel: Number(texto(o.PRIORITY) || 6), quem: texto(o.SYSLOG_IDENTIFIER) || texto(o._COMM), kernel: o._TRANSPORT === 'kernel', o });
    } catch { /* linha incompleta */ }
  }
  return r;
}

/** Primeira linha de uma sessão, sem ler o resto dela. */
function primeira(args) {
  return new Promise(ok => {
    const p = spawn('journalctl', args, { env: ambiente(), stdio: ['ignore', 'pipe', 'ignore'] });
    let s = '';
    const fim = () => { ok(registros(s.split('\n')[0])[0] || null); };
    p.stdout.on('data', d => { s += d; if (s.includes('\n')) p.kill(); });
    p.on('error', () => ok(null)); p.on('close', fim);
  });
}

/** Como a sessão terminou, olhando as últimas mensagens dela. */
function final(cauda, desligou) {
  const u = cauda.length ? cauda[cauda.length - 1].t : 0;
  const perto = cauda.filter(e => u - e.t < 10 * 60e3);
  if (perto.some(e => e.kernel && /critical temperature reached/i.test(e.msg))) return 'quente';
  if (perto.some(e => e.kernel && /kernel panic/i.test(e.msg))) return 'azul';
  if (desligou || cauda.slice(-8).some(e => e.id === ID.diarioFim)) return null;
  // "PM: suspend entry" sem o "exit" correspondente: caiu ao suspender, suspenso ou ao voltar
  const sono = cauda.filter(e => e.id === ID.suspender || e.id === ID.acordar || (e.kernel && /PM: (suspend|hibernation).*(entry|exit)/i.test(e.msg))).pop();
  if (sono && sono.id !== ID.acordar && !/exit/i.test(sono.msg)) return 'sono';
  return 'corte';
}

async function emLotes(lista, n, f) {
  const r = []; let i = 0;
  await Promise.all(Array.from({ length: n }, async () => { while (i < lista.length) { const j = i++; r[j] = await f(lista[j], j); } }));
  return r;
}

async function coletar(dias, passo = () => {}, diario = null) {
  const agora = Date.now(), inicio = agora - dias * DIA, avisos = [], onde = diario ? ['-D', diario] : [];
  const j = (...a) => rodar('journalctl', [...onde, '--no-pager', '-q', '-o', 'json', CAMPOS, ...a]);
  const desde = '--since=@' + Math.floor(inicio / 1000);

  passo(4, 'Lendo o histórico de ligar e desligar');
  const lista = await rodar('journalctl', [...onde, '--no-pager', '--list-boots']);
  let ids = [...lista.saida.matchAll(/^\s*-?\d+\s+([0-9a-f]{32})\s/gm)].map(m => m[1]);
  if (lista.erro && !ids.length) avisos.push('Diário do sistema: não foi possível ler. ' + (lista.erro.code === 'ENOENT' ? 'Este programa precisa do systemd (journalctl).' : (lista.aviso.trim().split('\n')[0] || lista.erro.message)));

  // Sem este grupo, o journalctl mostra só as mensagens da própria pessoa
  const restrito = !diario && /not seeing messages from other users/i.test((await rodar('journalctl', ['--no-pager', '-n', '1'])).aviso);
  if (restrito) avisos.push('Diário do sistema: não foi possível ler as mensagens do sistema com a sua conta. No terminal, rode: sudo usermod -aG systemd-journal $USER  Depois, reinicie o PC.');
  if (!diario && !fs.existsSync('/var/log/journal')) avisos.push('Este Linux apaga o log a cada reinício, então as quedas antigas não aparecem. Para guardar, rode: sudo mkdir -p /var/log/journal && sudo systemctl restart systemd-journald');

  passo(12, 'Verificando como cada sessão terminou');
  const desligamentos = registros((await j(desde, '-n', String(LIMITE), 'MESSAGE_ID=' + ID.desligar)).saida);
  const comPedido = new Set(desligamentos.map(e => e.boot));
  let feitos = 0;
  ids = ids.slice(-400);
  const boots = (await emLotes(ids, 4, async id => {
    const [ini, cauda] = await Promise.all([primeira([...onde, '--no-pager', '-q', '-o', 'json', CAMPOS, '-b', id]), j('-b', id, '-n', '80')]);
    passo(12 + Math.round(38 * ++feitos / ids.length), 'Verificando como cada sessão terminou');
    const c = registros(cauda.saida);
    return ini && c.length ? { id, ini: ini.t, fim: c[c.length - 1].t, cauda: c } : null;
  })).filter(Boolean).sort((a, b) => a.ini - b.ini);

  const eventos = []; let n = 0;
  const por = (e, k, extra) => { const x = Object.assign({ r: ++n, log: 'System', prov: e.quem || 'kernel', ev: 0, nivel: e.nivel, t: e.t, msg: e.msg, d: {}, k }, extra); eventos.push(x); return x.r; };
  const quedas = [];
  if (!restrito) boots.forEach((b, i) => {
    const prox = boots[i + 1];
    if (b.fim < inicio || (!prox && !diario)) return; // a última sessão é a atual
    if (!prox) return;
    const tipo = final(b.cauda, comPedido.has(b.id));
    if (!tipo) return;
    const fim = b.cauda.slice(-6), r = ++n;
    eventos.push({ r, log: 'System', prov: 'journald', ev: 0, nivel: 2, t: b.fim, normal: null, queda: 1, d: {}, k: null,
      msg: 'Últimas mensagens antes da queda:\n' + fim.map(e => new Date(e.t).toLocaleTimeString('pt-BR') + '  ' + (e.quem || 'kernel') + ': ' + e.msg).join('\n') });
    quedas.push({ boot: prox.ini, ultimo: b.fim, ini: b.ini, tipo, regs: [r] });
  });

  passo(52, 'Lendo erros do kernel e dos serviços');
  const [k, s, c, z] = await Promise.all([
    j(desde, '-n', String(LIMITE), '-p', '0..4', '_TRANSPORT=kernel'), j(desde, '-n', String(LIMITE), '-p', '0..3', '_TRANSPORT=journal', '+', '_TRANSPORT=stdout', '+', '_TRANSPORT=syslog'),
    j(desde, '-n', '1000', 'MESSAGE_ID=' + ID.despejo), j(desde, '-n', '1000', 'MESSAGE_ID=' + ID.suspender)]);
  passo(72, 'Interpretando os registros');
  const doKernel = registros(k.saida), dosServicos = registros(s.saida);
  for (const [l, nome] of [[doKernel, 'Mensagens do kernel'], [dosServicos, 'Mensagens de serviços']])
    if (l.length >= LIMITE) avisos.push(nome + ': há mensagens demais; só as ' + LIMITE + ' mais recentes foram lidas (desde ' + new Date(l[0].t).toLocaleDateString('pt-BR') + ').');
  for (const e of doKernel) por(e, kernel(e.msg), { prov: 'kernel' });
  for (const e of dosServicos) if (e.id !== ID.despejo) por(e, servico(e.quem, e.msg));
  for (const e of registros(c.saida)) {
    const exe = path.basename(texto(e.o.COREDUMP_EXE) || texto(e.o.COREDUMP_COMM) || 'desconhecido');
    por(e, { c: 'programa', n: 'Programa fechou com erro: ' + exe, x: 'Erro de um programa. Sozinho, não desliga o PC.', p: 0 }, { log: 'Application' });
  }
  for (const e of desligamentos) por(e, null, { normal: /reboot/i.test(e.msg) ? 'Reinício pedido' : 'Desligamento pedido' });
  for (const e of registros(z.saida)) por(e, null, { suspendeu: 1 });

  passo(84, 'Verificando peças e discos');
  const pc = diario ? {} : await computador(avisos);
  if (diario) avisos.push('Este relatório usa o log copiado de outro computador, por isso não mostra as peças.');
  passo(96, 'Montando o relatório');
  return { so: 'linux', geradoEm: agora, dias, inicio, maisAntigo: boots.length ? boots[0].ini : null, admin: true, avisos, quedas, eventos, pc };
}

async function computador(avisos) {
  const dmi = x => ler('/sys/class/dmi/id/' + x), limpo = v => /^(default string|to be filled.*|system (product name|manufacturer)|not specified|none|unknown)$/i.test(v) ? '' : v;
  const [lspci, mem, blocos, ud, nv] = await Promise.all([rodar('lspci', ['-mm'], 8000), rodar('udevadm', ['info', '-q', 'property', '-p', '/sys/devices/virtual/dmi/id'], 8000),
    rodar('lsblk', ['-J', '-b', '-d', '-o', 'NAME,MODEL,SERIAL,SIZE,ROTA,TYPE,TRAN'], 8000),
    rodar('busctl', ['--json=short', 'call', 'org.freedesktop.UDisks2', '/org/freedesktop/UDisks2', 'org.freedesktop.DBus.ObjectManager', 'GetManagedObjects'], 8000),
    rodar('nvidia-smi', ['--query-gpu=driver_version', '--format=csv,noheader'], 8000)]);

  const videos = lspci.saida.split('\n').filter(l => /"(VGA compatible|3D|Display) controller"/.test(l)).map(l => {
    const p = [...l.matchAll(/"([^"]*)"/g)].map(m => m[1]);
    return { nome: (p[1] + ' ' + p[2]).replace(/ Corporation| Co\., Ltd\.?|Advanced Micro Devices, Inc\. /g, ''), driver: /nvidia/i.test(p[1]) ? nv.saida.split('\n')[0].trim() : '' };
  });
  const prop = Object.fromEntries(mem.saida.split('\n').map(l => { const i = l.indexOf('='); return [l.slice(0, i), l.slice(i + 1)]; }));
  const memorias = [];
  for (let i = 0; i < 32; i++) {
    const p = 'MEMORY_DEVICE_' + i + '_', tam = Number(prop[p + 'SIZE']);
    if (tam > 0) memorias.push({ gb: Math.round(tam / 2 ** 30), marca: (prop[p + 'MANUFACTURER'] || '').trim(), modelo: (prop[p + 'PART_NUMBER'] || '').trim(), mhz: prop[p + 'CONFIGURED_SPEED_MTS'] || '', slot: prop[p + 'LOCATOR'] || '' });
  }
  if (!memorias.length) memorias.push({ gb: Math.round(os.totalmem() / 2 ** 30), marca: '', modelo: '', mhz: '', slot: '' });

  let discos = [];
  try { discos = JSON.parse(blocos.saida).blockdevices.filter(d => d.type === 'disk' && !/^(zram|loop|ram)/.test(d.name) && Number(d.size) > 1e9); } catch { /* sem lsblk */ }
  const saude = saudeDiscos(ud.saida);
  discos = discos.map(d => Object.assign({ nome: (d.model || d.name).trim(), numero: d.name, gb: Math.round(Number(d.size) / 1e9), saude: '' }, saude[(d.serial || '').trim()]));
  if (discos.length && !discos.some(d => d.saude)) avisos.push('A saúde dos discos não pôde ser lida (serviço udisks2). Use o GNOME Discos ou o smartctl para verificar.');

  const so = Object.fromEntries(ler('/etc/os-release').split('\n').map(l => l.split(/=(.*)/s).slice(0, 2).map(x => (x || '').replace(/^"|"$/g, ''))));
  const cpu = os.cpus()[0];
  return {
    windows: (so.PRETTY_NAME || 'Linux') + ' (kernel ' + os.release() + ')', ligadoDesde: Date.now() - os.uptime() * 1000,
    modelo: [dmi('sys_vendor'), dmi('product_name')].map(limpo).filter(Boolean).join(' '), notebook: ['8', '9', '10', '14', '31', '32'].includes(dmi('chassis_type')),
    placa: [dmi('board_vendor'), dmi('board_name')].map(limpo).filter(Boolean).join(' '), bios: dmi('bios_version'), biosData: Date.parse(dmi('bios_date')) || null,
    cpu: cpu ? cpu.model.trim() : '', videos, memorias, discos, defeituosos: [], dumps: [],
  };
}

/** O udisks2 informa o SMART sem precisar de senha. */
function saudeDiscos(json) {
  const r = {};
  try {
    const objetos = JSON.parse(json).data[0], v = (o, i, p) => o[i] && o[i][p] ? o[i][p].data : undefined;
    for (const o of Object.values(objetos)) {
      const serie = v(o, 'org.freedesktop.UDisks2.Drive', 'Serial'); if (!serie) continue;
      const A = 'org.freedesktop.UDisks2.Drive.Ata', N = 'org.freedesktop.UDisks2.NVMe.Controller', d = {};
      if (o[A] && v(o, A, 'SmartUpdated')) {
        d.saude = v(o, A, 'SmartFailing') ? 'Unhealthy' : 'Healthy';
        d.temp = Math.round(v(o, A, 'SmartTemperature') - 273.15); d.horas = Math.round(v(o, A, 'SmartPowerOnSeconds') / 3600);
      } else if (o[N] && v(o, N, 'SmartUpdated')) {
        d.saude = (v(o, N, 'SmartCriticalWarning') || []).length ? 'Unhealthy' : 'Healthy';
        d.temp = Math.round(v(o, N, 'SmartTemperature') - 273.15); d.horas = v(o, N, 'SmartPowerOnHours');
      } else continue;
      if (!(d.temp > 0)) d.temp = null;
      r[serie.trim()] = d;
    }
  } catch { /* sem udisks2 */ }
  return r;
}

module.exports = { coletar, saudeDiscos, ambiente };

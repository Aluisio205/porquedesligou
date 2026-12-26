'use strict';
// Rode com: node --test linux/testes/testar.js
const test = require('node:test'), assert = require('node:assert'), fs = require('fs'), os = require('os'), path = require('path');
const { kernel } = require('../classificar'), { saudeDiscos } = require('../coletor'), { Sensores } = require('../sensores'), H = require('../historico');
const tmp = () => fs.mkdtempSync(path.join(os.tmpdir(), 'pqd-'));
const por = (r, f, v) => { fs.mkdirSync(path.dirname(path.join(r, f)), { recursive: true }); fs.writeFileSync(path.join(r, f), v + '\n'); };

test('mensagens do kernel caem na categoria certa', () => {
  for (const [m, c] of [
    ['mce: CPU0: Core temperature above threshold, cpu clock throttled', 'temperatura'], ['thermal_zone0: critical temperature reached, shutting down', 'temperatura'],
    ['NVRM: Xid (PCI:0000:01:00): 79, GPU has fallen off the bus.', 'video'], ['amdgpu 0000:0b:00.0: [drm] *ERROR* ring gfx_0.0.0 timeout', 'video'], ['i915 0000:00:02.0: [drm] GPU HANG: ecode 9:1', 'video'],
    ['nvme nvme0: I/O 12 QID 3 timeout, aborting', 'disco'], ['ata1.00: failed command: READ FPDMA QUEUED', 'disco'], ['EXT4-fs error (device sda2): bad entry', 'disco'],
    ['mce: [Hardware Error]: Machine check events logged', 'cpu'], ['watchdog: BUG: soft lockup - CPU#3 stuck for 22s!', 'cpu'], ['pcieport 0000:00:1c.0: AER: Corrected error received', 'cpu'],
    ['EDAC MC0: 1 CE memory read error', 'ram'], ['Out of memory: Killed process 99 (chrome)', 'ram'], ['BUG: unable to handle page fault for address', 'driver'],
    ['ACPI BIOS Error (bug): Could not resolve symbol', 'ruido'], ['iwlwifi 0000:02:00.0: Microcode SW error detected', 'rede'], ['foo: algo novo', 'outro']]) assert.equal(kernel(m).c, c, m);
  assert.equal(kernel('pcieport 0000:00:1c.0: AER: Corrected error received').p, 1);
  assert.equal(kernel('pcieport 0000:00:1c.0: PCIe Bus Error: severity=Uncorrected (Fatal)').p, 3);
});

test('sensores leem processador, vídeo e memória do /sys', () => {
  const r = tmp();
  por(r, 'proc/stat', 'cpu 100 0 100 800 0 0 0 0 0 0'); por(r, 'proc/meminfo', 'MemTotal: 1000 kB\nMemAvailable: 400 kB');
  por(r, 'sys/class/hwmon/hwmon0/name', 'k10temp'); por(r, 'sys/class/hwmon/hwmon0/temp1_input', '67500'); por(r, 'sys/class/hwmon/hwmon0/temp1_label', 'Tctl');
  por(r, 'sys/class/hwmon/hwmon0/temp3_input', '71000'); por(r, 'sys/class/hwmon/hwmon0/temp3_label', 'Tccd1');
  por(r, 'sys/class/hwmon/hwmon1/name', 'amdgpu'); por(r, 'sys/class/hwmon/hwmon1/temp1_input', '58000'); por(r, 'sys/class/hwmon/hwmon1/device/gpu_busy_percent', '83'); por(r, 'sys/class/hwmon/hwmon1/power1_average', '145000000');
  const s = new Sensores(r); por(r, 'proc/stat', 'cpu 150 0 150 900 0 0 0 0 0 0');
  assert.deepEqual(s.medir(), [50, 60, 67.5, 83, 58, null, 145]);
});

test('gravação: distingue fim normal de queda e tolera arquivo cortado', () => {
  const d = tmp(), t = Date.now(), g = new H.Gravador(d);
  g.gravar(H.linha(t, [1.25, 50, null, null, 60, null, null])); fs.closeSync(g.fd);
  const f = path.join(d, g.nome); fs.appendFileSync(f, t + 2000 + ';3;5'); fs.appendFileSync(f, Buffer.alloc(200));
  assert.deepEqual(H.interrompidas(0, 0, d), [[[t, 1.3, 50, null, null, 60, null, null]]]);
  assert.deepEqual(H.interrompidas(0, process.pid, d), []); // gravação em andamento
  fs.appendFileSync(f, '\n#fim\n'); assert.deepEqual(H.interrompidas(0, 0, d), []);
});

test('saúde dos discos vem do udisks2', () => {
  const v = data => ({ type: '?', data });
  const j = JSON.stringify({ type: 'a', data: [{ '/a': { 'org.freedesktop.UDisks2.Drive': { Serial: v('S1') }, 'org.freedesktop.UDisks2.Drive.Ata': { SmartUpdated: v(1), SmartFailing: v(true), SmartTemperature: v(313.15), SmartPowerOnSeconds: v(7200) } },
    '/b': { 'org.freedesktop.UDisks2.Drive': { Serial: v('S2') }, 'org.freedesktop.UDisks2.NVMe.Controller': { SmartUpdated: v(1), SmartCriticalWarning: v([]), SmartTemperature: v(318), SmartPowerOnHours: v(99) } } }] });
  assert.deepEqual(saudeDiscos(j), { S1: { saude: 'Unhealthy', temp: 40, horas: 2 }, S2: { saude: 'Healthy', temp: 45, horas: 99 } });
  assert.deepEqual(saudeDiscos('lixo'), {});
});

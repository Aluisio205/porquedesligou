'use strict';
// Traduz mensagens do diário do Linux para as categorias do painel.
// p = peso como indício de queda (0 = não pesa).
const K = [
  [/critical temperature reached|temperature.*critical.*shutting down/i, 'temperatura', 'Desligamento por temperatura crítica', 'O kernel desligou o PC porque um sensor atingiu a temperatura limite.', 9],
  [/temperature above threshold|cpu clock throttled/i, 'temperatura', 'Processador reduziu a velocidade por calor', 'O processador passou do limite de temperatura e ficou mais lento para esfriar.', 1.5],
  [/EDAC .*\bUE\b|uncorrected.*memory error/i, 'ram', 'Erro grave de memória relatado pelo hardware', 'A placa-mãe detectou um erro na memória que não pôde ser corrigido.', 6],
  [/EDAC .*\bCE\b/i, 'ram', 'Erro de memória corrigido', 'A placa-mãe detectou e corrigiu um erro na memória RAM.', 3],
  [/(AER|pcieport).*(uncorrect|fatal)/i, 'cpu', 'Erro grave no barramento PCI Express', 'A comunicação com uma placa ou SSD falhou.', 3, /corrected error|severity=corrected/i],
  [/\bAER\b|PCIe Bus Error/i, 'cpu', 'Erro corrigido no barramento PCI Express', 'Comunicação instável com uma placa ou SSD. Costuma ser inofensivo se for raro.', 1],
  [/\[Hardware Error\].*(uncorrected|fatal)|mce:.*(uncorrected|fatal|panic)/i, 'cpu', 'Erro fatal de hardware (MCE)', 'O processador relatou um erro que não pôde ser corrigido.', 6],
  [/\[Hardware Error\]|\bmce: .*(error|event)/i, 'cpu', 'Erro de hardware relatado pelo processador (MCE)', 'O processador relatou um erro interno. Se for repetido, indica instabilidade.', 2],
  [/NVRM: Xid.*: 79,|fallen off the bus/i, 'video', 'A placa de vídeo sumiu do sistema', 'O sistema perdeu contato com a placa. Energia, encaixe e a própria placa são causas comuns.', 6],
  [/NVRM: Xid/i, 'video', 'Erro da placa de vídeo NVIDIA', 'O driver relatou uma falha da placa. O número Xid está na mensagem.', 2],
  [/(amdgpu|radeon).*(ring .*timeout|gpu reset|gpu fault|hang)|i915.*(gpu hang|reset)|\bxe\b.*(gpu hang|reset)|nouveau.*(fault|timeout)|drm.*gpu hang/i, 'video', 'A placa de vídeo travou', 'A placa parou de responder e o driver tentou recuperá-la.', 2.5],
  [/critical medium error|unrecovered read error|uncorrectable error.*(sd|nvme)/i, 'disco', 'Setor defeituoso no disco', 'O disco não conseguiu ler parte dos dados.', 4],
  [/nvme.*(timeout|controller is down|I\/O error|resetting)|\bata\d.*(failed command|exception|hard resetting|link is slow)/i, 'disco', 'Disco parou de responder', 'O disco demorou demais ou perdeu a conexão.', 2.5],
  [/I\/O error|Buffer I\/O/i, 'disco', 'Erro ao ler ou gravar no disco', 'Pode ser defeito no disco, cabo ou conexão. Confira na mensagem qual é o disco: pode ser um pen drive.', 2],
  [/(EXT4-fs|BTRFS|XFS|F2FS).*(error|corrupt)/i, 'disco', 'Sistema de arquivos com erro', 'Pode ser causa ou consequência das quedas: desligar de repente também corrompe arquivos.', 1.5],
  [/hard lockup|soft lockup|rcu.*stall|clocksource.*unstable/i, 'cpu', 'Um núcleo do processador parou de responder', 'Pode ser driver, overclock ou tensão instável.', 4, /clocksource/i],
  [/kernel panic|\bOops\b|kernel BUG|BUG: |general protection fault|unable to handle (kernel|page)/i, 'driver', 'Erro grave no kernel', 'O kernel ou um módulo falhou. O nome do módulo costuma aparecer na mensagem.', 4],
  [/blocked for more than \d+ seconds/i, 'driver', 'Tarefa travada no kernel', 'Um processo ficou preso, em geral esperando disco, rede ou driver.', 1],
  [/out of memory|oom-kill/i, 'ram', 'Memória cheia: o Linux encerrou um programa', 'Programas usaram quase toda a memória. Causa travamento e lentidão, não corte de energia.', 0],
  [/ACPI (BIOS )?(Error|Warning)|firmware bug|Bluetooth: hci|unknown key|tsc: |secureboot|x\.509|taints kernel|module verification/i, 'ruido', 'Aviso rotineiro do kernel', 'Aparece em muitos computadores e raramente tem relação com desligamentos.', 0],
  [/iwlwifi|ath\d+k|rtw\d*|r8169|e1000|igc |wlan|wlp|enp|brcm|mt76|cfg80211/i, 'rede', 'Aviso de rede', 'Problema de rede ou Wi-Fi. Raramente desliga o PC.', 0],
];

function kernel(msg) {
  for (const [re, c, n, x, p, exceto] of K) if (re.test(msg) && !(exceto && exceto.test(msg))) return { c, n, x, p };
  const m = msg.match(/^([\w./-]+)[ :]/);
  return { c: 'outro', n: 'Aviso do kernel' + (m ? ' (' + m[1].replace(/[\d:.]+$/, '') + ')' : ''), x: 'Mensagem sem explicação cadastrada. Leia a mensagem original.', p: 0 };
}

function servico(ident, msg) {
  const f = msg.match(/^Failed to start (.+?)\.?$/);
  if (f) return { c: 'servico', n: 'Serviço não iniciou: ' + f[1].slice(0, 80), x: 'Um serviço do sistema falhou ao iniciar. Raramente desliga o PC.', p: 0 };
  return { c: 'servico', n: 'Erro de ' + (ident || 'serviço'), x: 'Um serviço ou programa registrou um erro. Raramente desliga o PC.', p: 0 };
}

module.exports = { kernel, servico };

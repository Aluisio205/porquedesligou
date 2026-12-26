using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace PorQueDesligou
{
    /// <summary>Uso vem direto do Windows; temperaturas e consumo vêm da LibreHardwareMonitor.</summary>
    sealed class Sensores : IDisposable
    {
        readonly List<object> leitores = new List<object>(); // Computer, guardado como object para o resto funcionar se a biblioteca não carregar
        ulong ocioso, total;
        public string Falha { get; private set; }

        public Sensores()
        {
            LerTempos(out ocioso, out total);
            // Separados: se o vídeo falhar, o processador continua, e vice-versa
            foreach (var video in new[] { false, true })
                try { Abrir(video); } catch (Exception e) { Falha += (video ? "Vídeo: " : "Processador: ") + e + "\r\n"; }
        }

        /// <summary>Sem o driver PawnIO, o Windows não dá acesso à temperatura do processador.</summary>
        public static bool TemPawnIO()
        {
            foreach (var visao in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                using (var raiz = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, visao))
                using (var k = raiz.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                    if (k != null) return true;
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void Abrir(bool video)
        {
            // Só processador e vídeo: quanto menos componentes forem consultados num PC instável, melhor
            var c = new Computer { IsCpuEnabled = !video, IsGpuEnabled = video };
            c.Open();
            leitores.Add(c);
        }

        public Amostra Medir()
        {
            var a = new Amostra { T = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Cpu = UsoCpu(), Ram = UsoRam() };
            foreach (var leitor in leitores)
                try { Completar(leitor, a); } catch (Exception e) { if (Falha == null) Falha = e.ToString(); }
            return a;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void Completar(object leitor, Amostra a)
        {
            foreach (var h in ((Computer)leitor).Hardware)
            {
                h.Update();
                foreach (var s in h.SubHardware) s.Update();
                var todos = h.Sensors.Concat(h.SubHardware.SelectMany(x => x.Sensors)).ToArray();
                if (h.HardwareType == HardwareType.Cpu)
                {
                    // "Distance to TjMax" também é do tipo temperatura, mas mede o contrário
                    var t = todos.Where(s => s.SensorType == SensorType.Temperature && s.Name.IndexOf("Distance", StringComparison.OrdinalIgnoreCase) < 0).ToArray();
                    var principal = t.Where(s => s.Name == "CPU Package" || s.Name.StartsWith("Core (T", StringComparison.Ordinal)).ToArray();
                    a.TempCpu = Maior(a.TempCpu, Temperatura(principal) ?? Temperatura(t));
                    a.WattsCpu = Maior(a.WattsCpu, Positivo(todos, SensorType.Power, "CPU Package", "Package"));
                }
                else if (h.HardwareType == HardwareType.GpuNvidia || h.HardwareType == HardwareType.GpuAmd || h.HardwareType == HardwareType.GpuIntel)
                {
                    var t = todos.Where(s => s.SensorType == SensorType.Temperature).ToArray();
                    a.TempGpu = Maior(a.TempGpu, Temperatura(t.Where(s => s.Name == "GPU Core").ToArray()) ?? Temperatura(t));
                    var uso = todos.Where(s => s.SensorType == SensorType.Load && (s.Name == "GPU Core" || s.Name == "D3D 3D") && s.Value.HasValue).Select(s => s.Value).Max();
                    a.Gpu = Maior(a.Gpu, uso);
                    a.WattsGpu = Maior(a.WattsGpu, Positivo(todos, SensorType.Power, "GPU Package", "GPU Core", "GPU Power"));
                }
            }
        }

        static float? Maior(float? a, float? b) { return !a.HasValue ? b : !b.HasValue ? a : Math.Max(a.Value, b.Value); }
        static float? Temperatura(ISensor[] s) { return s.Where(x => x.Value > 1 && x.Value < 130).Select(x => x.Value).Max(); }
        static float? Positivo(ISensor[] s, SensorType tipo, params string[] nomes)
        {
            foreach (var n in nomes)
            {
                var v = s.Where(x => x.SensorType == tipo && x.Name == n && x.Value > 0).Select(x => x.Value).Max();
                if (v.HasValue) return v;
            }
            return null;
        }

        float? UsoCpu()
        {
            if (!LerTempos(out var o, out var t)) return null;
            var dO = o - ocioso; var dT = t - total; ocioso = o; total = t;
            return dT == 0 ? (float?)null : Math.Max(0, Math.Min(100, 100f * (dT - dO) / dT));
        }

        static float? UsoRam()
        {
            var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            return GlobalMemoryStatusEx(ref m) ? m.dwMemoryLoad : (float?)null;
        }

        static bool LerTempos(out ulong ocioso, out ulong total)
        {
            var ok = GetSystemTimes(out var i, out var k, out var u); // o tempo de núcleo já inclui o ocioso
            ocioso = (ulong)i; total = (ulong)(k + u);
            return ok;
        }

        public void Dispose() { foreach (var l in leitores) try { Fechar(l); } catch (Exception) { } leitores.Clear(); }
        [MethodImpl(MethodImplOptions.NoInlining)] static void Fechar(object leitor) { ((Computer)leitor).Close(); }

        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong a, b, c, d, e, f, g; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long ocioso, out long nucleo, out long usuario);
    }
}

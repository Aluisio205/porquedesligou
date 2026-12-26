using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PorQueDesligou
{
    /// <summary>Fica ao lado do relógio e grava uma medição a cada 2 segundos.</summary>
    sealed class MonitorBandeja : ApplicationContext
    {
        const int Intervalo = 2000;
        readonly NotifyIcon icone;
        readonly ManualResetEvent encerrar = new ManualResetEvent(false);
        readonly EventWaitHandle parar;
        readonly Thread leitura;
        readonly Control tela = new Control();

        public static bool Ligado { get { return Sinal.Existe(Sinal.PararMonitor); } }

        public static void Ligar(string exe)
        {
            if (!Ligado) using (Process.Start(new ProcessStartInfo(exe, "--monitor") { UseShellExecute = false })) { }
        }

        public static bool Desligar()
        {
            if (!Sinal.Enviar(Sinal.PararMonitor)) return !Ligado;
            for (var i = 0; i < 50 && Ligado; i++) Thread.Sleep(100);
            return !Ligado;
        }

        public static void Executar()
        {
            using (var parar = Sinal.Criar(Sinal.PararMonitor, out var novo))
                if (novo) Application.Run(new MonitorBandeja(parar));
        }

        MonitorBandeja(EventWaitHandle parar)
        {
            this.parar = parar;
            tela.CreateControl(); var _ = tela.Handle;
            var menu = new ContextMenuStrip();
            menu.Items.Add("Abrir painel", null, (s, e) => AbrirPainel());
            menu.Items.Add("Desligar monitor", null, (s, e) => Encerrar());
            icone = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath), Text = "Por que desligou? Monitor ligado", ContextMenuStrip = menu, Visible = true };
            icone.DoubleClick += (s, e) => AbrirPainel();
            SystemEvents.SessionEnding += AoSairDoWindows;
            leitura = new Thread(Ler) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            leitura.Start();
        }

        static void AbrirPainel() { using (Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = false })) { } }

        // Desligamento normal do Windows: marca o fim para não ser confundido com uma queda
        void AoSairDoWindows(object s, SessionEndingEventArgs e) { encerrar.Set(); leitura.Join(3000); }

        void Ler()
        {
            var pasta = Pastas.Monitor;
            Historico.Gravador g = null;
            var falha = ""; // diferente de null para limpar a falha antiga na primeira volta
            try
            {
                using (var sensores = new Sensores())
                {
                    var relogio = Stopwatch.StartNew();
                    var espera = new WaitHandle[] { encerrar, parar };
                    while (true)
                    {
                        var inicio = relogio.ElapsedMilliseconds;
                        var a = sensores.Medir();
                        try
                        {
                            if (g == null || g.Dia != DateTime.Today)
                            {
                                g?.Dispose(); g = null;
                                g = new Historico.Gravador(pasta);
                                g.Gravar("#pqd2");
                                Historico.ApagarAntigos(pasta);
                            }
                            if (sensores.Falha != falha) Historico.GuardarFalha(pasta, falha = sensores.Falha);
                            g.Gravar(a.Linha());
                            Dica(a, null);
                        }
                        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Dica(a, "Não consegui gravar"); }
                        var resta = (int)Math.Max(200, Intervalo - (relogio.ElapsedMilliseconds - inicio));
                        if (WaitHandle.WaitAny(espera, resta) != WaitHandle.WaitTimeout) break;
                    }
                }
            }
            finally { g?.Dispose(); NaTela(Encerrar); }
        }

        void Dica(Amostra a, string aviso)
        {
            var t = aviso ?? "Monitor: processador " + (a.TempCpu.HasValue ? a.TempCpu.Value.ToString("0") + " °C" : (a.Cpu ?? 0).ToString("0") + "%")
                + (a.TempGpu.HasValue ? ", vídeo " + a.TempGpu.Value.ToString("0") + " °C" : "");
            NaTela(() => icone.Text = t.Length > 63 ? t.Substring(0, 63) : t);
        }

        void NaTela(Action a) { try { tela.BeginInvoke(a); } catch (InvalidOperationException) { } }

        void Encerrar()
        {
            encerrar.Set();
            if (Thread.CurrentThread != leitura) leitura.Join(5000);
            SystemEvents.SessionEnding -= AoSairDoWindows;
            icone.Visible = false;
            ExitThread();
        }
    }
}

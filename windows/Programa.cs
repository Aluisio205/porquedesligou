using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace PorQueDesligou
{
    static class Programa
    {
        [STAThread]
        static int Main(string[] args)
        {
            Bibliotecas.Registrar();
            return Iniciar(args);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Iniciar(string[] args)
        {
            var dias = 90;
            var semAdmin = false;
            for (var i = 0; i < args.Length; i++)
            {
                if (args[i] == "--sem-admin") semAdmin = true;
                else if (args[i] == "--dias" && i + 1 < args.Length && int.TryParse(args[i + 1], out var n) && n > 0 && n <= 3650) { dias = n; i++; }
                else if (args[i] == "--monitor") { MonitorBandeja.Executar(); return 0; }
                else if (args[i] == "--parar-monitor") return MonitorBandeja.Desligar() ? 0 : 1;
                else if (args[i] == "--inicio" && i + 1 < args.Length)
                {
                    try { if (args[i + 1] == "1") InicioAutomatico.Ligar(); else InicioAutomatico.Desligar(); return 0; }
                    catch (Exception) { return 1; }
                }
            }

            if (Sinal.Enviar(Sinal.MostrarJanela)) return 0; // já está aberto: só traz para a frente

            // Pede administrador (saúde dos discos e temperatura). Se a pessoa recusar, segue sem essa parte.
            if (!semAdmin && !EhAdmin())
                using (var p = ComoAdmin("--sem-admin --dias " + dias))
                    if (p != null) return 0;

            using (var mostrar = Sinal.Criar(Sinal.MostrarJanela, out var primeiro))
            {
                if (!primeiro) return 0;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Janelas(dias, mostrar));
            }
            return 0;
        }

        public static bool EhAdmin()
        {
            using (var quem = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(quem).IsInRole(WindowsBuiltInRole.Administrator);
        }

        /// <summary>Abre outra cópia como administrador. Devolve null se a pessoa recusar.</summary>
        public static Process ComoAdmin(string argumentos)
        {
            try { return Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true, Verb = "runas", Arguments = argumentos }); }
            catch (Win32Exception) { return null; }
        }
    }

    /// <summary>Alterna entre a tela de carregamento e a janela principal.</summary>
    sealed class Janelas : ApplicationContext
    {
        readonly int dias;

        public Janelas(int dias, EventWaitHandle mostrar)
        {
            this.dias = dias;
            Analisar();
            ThreadPool.RegisterWaitForSingleObject(mostrar, (s, venceu) => { var j = MainForm; if (j != null && j.IsHandleCreated) try { j.BeginInvoke((Action)(() => { if (j.WindowState == FormWindowState.Minimized) j.WindowState = FormWindowState.Normal; j.Activate(); })); } catch (InvalidOperationException) { } }, null, -1, false);
        }

        void Analisar() { Trocar(new TelaCarregamento(dias, html => Trocar(new JanelaPrincipal(html, Analisar)))); }

        void Trocar(Form nova)
        {
            var antiga = MainForm;
            MainForm = nova; // antes de fechar a antiga, para o programa não encerrar
            nova.Show();
            antiga?.Close();
        }
    }
}

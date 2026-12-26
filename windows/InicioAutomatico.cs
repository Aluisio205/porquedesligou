using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace PorQueDesligou
{
    /// <summary>Liga o monitor junto com o Windows, por uma tarefa agendada. Precisa de administrador.</summary>
    static class InicioAutomatico
    {
        const string Tarefa = "Por que desligou - Monitor";

        public static bool Ligado { get { return Schtasks("/query /tn \"" + Tarefa + "\"") == 0; } }

        public static void Ligar()
        {
            // A tarefa roda com privilégio alto, então o .exe precisa ficar onde só administradores alteram
            var destino = Pastas.Instalado; var origem = Application.ExecutablePath;
            if (!MonitorBandeja.Desligar()) throw new IOException("Não consegui reiniciar o monitor.");
            if (!string.Equals(origem, destino, StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destino));
                File.Copy(origem, destino, true);
            }
            var xml = Path.Combine(Path.GetDirectoryName(destino), "tarefa.xml");
            File.WriteAllText(xml, Definicao(destino), Encoding.Unicode);
            var ok = Schtasks("/create /tn \"" + Tarefa + "\" /xml \"" + xml + "\" /f") == 0;
            File.Delete(xml);
            if (!ok) throw new IOException("O Agendador de Tarefas recusou a criação.");
            Schtasks("/run /tn \"" + Tarefa + "\"");
        }

        public static void Desligar()
        {
            if (Ligado && Schtasks("/delete /tn \"" + Tarefa + "\" /f") != 0) throw new IOException("O Agendador de Tarefas recusou a remoção.");
            var destino = Pastas.Instalado;
            if (!File.Exists(destino) || string.Equals(Application.ExecutablePath, destino, StringComparison.OrdinalIgnoreCase)) return;
            var estava = MonitorBandeja.Ligado;
            MonitorBandeja.Desligar();
            try { System.Threading.Thread.Sleep(500); File.Delete(destino); Directory.Delete(Path.GetDirectoryName(destino)); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (estava) MonitorBandeja.Ligar(Application.ExecutablePath);
        }

        static string Definicao(string exe)
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">"
                + "<RegistrationInfo><Description>Grava temperatura e uso para descobrir por que o PC desliga.</Description></RegistrationInfo>"
                + "<Triggers><LogonTrigger><Enabled>true</Enabled></LogonTrigger></Triggers>"
                + "<Principals><Principal id=\"Author\"><GroupId>S-1-5-32-545</GroupId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>"
                + "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>"
                + "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit></Settings>"
                + "<Actions Context=\"Author\"><Exec><Command>" + System.Security.SecurityElement.Escape(exe) + "</Command><Arguments>--monitor</Arguments></Exec></Actions></Task>";
        }

        static int Schtasks(string args)
        {
            var exe = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
            using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true }))
            {
                if (!p.WaitForExit(15000)) return -1;
                return p.ExitCode;
            }
        }
    }
}

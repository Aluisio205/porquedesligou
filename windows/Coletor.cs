using System;
using System.IO;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Reflection;
using System.Text;

namespace PorQueDesligou
{
    /// <summary>Roda o coletar.ps1 embutido usando o PowerShell do próprio Windows, sem abrir janela nem gravar scripts em disco.</summary>
    public static class Coletor
    {
        public static string Coletar(int dias, Action<int, string> aoAvancar)
        {
            using (var espaco = RunspaceFactory.CreateRunspace(InitialSessionState.CreateDefault()))
            {
                espaco.Open();
                return Coletar(espaco, dias, aoAvancar);
            }
        }

        public static string Coletar(Runspace espaco, int dias, Action<int, string> aoAvancar)
        {
            // Vale só para este processo: o módulo de discos do Windows não carrega na política padrão.
            using (var ps = PowerShell.Create())
            {
                ps.Runspace = espaco;
                try { ps.AddScript("Set-ExecutionPolicy Bypass -Scope Process -Force").Invoke(); }
                catch (RuntimeException) { /* política da empresa: segue sem os dados de disco */ }
            }

            using (var ps = PowerShell.Create())
            {
                ps.Runspace = espaco;
                ps.Streams.Information.DataAdded += (s, e) =>
                {
                    var partes = Convert.ToString(((PSDataCollection<InformationRecord>)s)[e.Index].MessageData).Split(new[] { '|' }, 2);
                    int pct;
                    if (partes.Length == 2 && int.TryParse(partes[0], out pct)) aoAvancar(pct, partes[1]);
                };
                ps.AddScript(Recurso("coletar.ps1")).AddParameter("Dias", dias);
                var json = ps.Invoke().Select(x => x == null ? "" : x.ToString()).LastOrDefault();
                if (string.IsNullOrEmpty(json) || json[0] != '{')
                    throw new InvalidOperationException("A leitura terminou sem resultado. " + string.Join(" ", ps.Streams.Error.Select(x => x.ToString())));
                return json;
            }
        }

        public static string Recurso(string nome)
        {
            using (var fluxo = typeof(Coletor).Assembly.GetManifestResourceStream(nome))
            using (var leitor = new StreamReader(fluxo, Encoding.UTF8, true))
                return leitor.ReadToEnd();
        }
    }
}

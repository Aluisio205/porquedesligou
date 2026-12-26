using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PorQueDesligou
{
    /// <summary>Lê e grava os arquivos do monitor. Cada execução (ou dia) é um arquivo; "#fim" no final indica encerramento normal.</summary>
    public static class Historico
    {
        public const string Fim = "#fim", Padrao = "monitor-*.csv";
        public const int MinutosFinais = 10, DiasGuardados = 30;

        public sealed class Gravador : IDisposable
        {
            readonly FileStream arquivo;
            public readonly DateTime Dia = DateTime.Today;

            public Gravador(string pasta)
            {
                Directory.CreateDirectory(pasta);
                var nome = "monitor-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + System.Diagnostics.Process.GetCurrentProcess().Id + ".csv";
                // WriteThrough: cada medição vai direto ao disco e sobrevive a um corte de energia
                arquivo = new FileStream(Path.Combine(pasta, nome), FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough);
            }

            public void Gravar(string linha)
            {
                var b = Encoding.ASCII.GetBytes(linha + "\n");
                arquivo.Write(b, 0, b.Length);
                arquivo.Flush(true);
            }

            public void Dispose()
            {
                try { Gravar(Fim); } catch (IOException) { }
                arquivo.Dispose();
            }
        }

        /// <summary>Motivo de os sensores não responderem, para o painel mostrar. Null apaga.</summary>
        public static void GuardarFalha(string pasta, string falha) { File.WriteAllText(Path.Combine(pasta, "sensores.txt"), falha ?? ""); }

        public static string Falha(string pasta)
        {
            try { return File.ReadAllText(Path.Combine(pasta, "sensores.txt")); }
            catch (IOException) { return ""; } catch (UnauthorizedAccessException) { return ""; }
        }

        public static void ApagarAntigos(string pasta)
        {
            foreach (var f in new DirectoryInfo(pasta).GetFiles(Padrao))
                if (f.LastWriteTime < DateTime.Now.AddDays(-DiasGuardados))
                    try { f.Delete(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        /// <summary>Últimas medições de um arquivo, lendo só o final dele.</summary>
        public static List<Amostra> Final(string arquivo, int minutos, out bool limpo)
        {
            string texto;
            using (var f = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                f.Seek(-Math.Min(f.Length, minutos * 60 * 80), SeekOrigin.End);
                using (var r = new StreamReader(f, Encoding.ASCII)) texto = r.ReadToEnd();
            }
            // Depois de um corte de energia, o NTFS pode deixar zeros no fim do arquivo
            var linhas = texto.Split('\n').Select(l => l.Trim('\0', '\r', ' ')).Where(l => l.Length > 0).ToList();
            limpo = linhas.Count > 0 && linhas[linhas.Count - 1] == Fim;
            var a = linhas.Select(Amostra.Ler).Where(x => x != null).ToList();
            if (a.Count == 0) return a;
            var corte = a[a.Count - 1].T - minutos * 60000L;
            return a.Where(x => x.T >= corte).ToList();
        }

        static bool EmUso(string arquivo)
        {
            try { using (new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.Read)) return false; }
            catch (IOException) { return true; }
        }

        /// <summary>JSON com o final de cada gravação que terminou sem aviso (possível queda).</summary>
        public static string Interrompidas(string pasta, DateTime desde)
        {
            var partes = new List<string>();
            if (Directory.Exists(pasta))
                foreach (var f in new DirectoryInfo(pasta).GetFiles(Padrao).Where(x => x.LastWriteTime >= desde).OrderBy(x => x.Name))
                    try
                    {
                        if (EmUso(f.FullName)) continue;
                        var a = Final(f.FullName, MinutosFinais, out var limpo);
                        if (!limpo && a.Count > 0) partes.Add("[" + string.Join(",", a.Select(x => x.Json())) + "]");
                    }
                    catch (IOException) { } catch (UnauthorizedAccessException) { }
            return "[" + string.Join(",", partes) + "]";
        }

        public static List<Amostra> AoVivo(string pasta)
        {
            if (!Directory.Exists(pasta)) return new List<Amostra>();
            var f = new DirectoryInfo(pasta).GetFiles(Padrao).OrderByDescending(x => x.Name).FirstOrDefault();
            if (f == null) return new List<Amostra>();
            try { return Final(f.FullName, MinutosFinais, out _); }
            catch (IOException) { return new List<Amostra>(); }
            catch (UnauthorizedAccessException) { return new List<Amostra>(); }
        }
    }
}

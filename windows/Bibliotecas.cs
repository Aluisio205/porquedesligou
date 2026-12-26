using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace PorQueDesligou
{
    /// <summary>Carrega da memória as bibliotecas embutidas no .exe.</summary>
    static class Bibliotecas
    {
        static readonly Dictionary<string, Assembly> carregadas = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

        public static void Registrar()
        {
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                var nome = new AssemblyName(e.Name).Name;
                lock (carregadas)
                {
                    if (carregadas.TryGetValue(nome, out var pronta)) return pronta;
                    var dados = Bytes("lib/" + nome + ".dll");
                    return dados == null ? null : carregadas[nome] = Assembly.Load(dados);
                }
            };
        }

        public static byte[] Bytes(string recurso)
        {
            using (var fluxo = typeof(Bibliotecas).Assembly.GetManifestResourceStream(recurso))
            {
                if (fluxo == null) return null;
                using (var m = new MemoryStream()) { fluxo.CopyTo(m); return m.ToArray(); }
            }
        }
    }
}

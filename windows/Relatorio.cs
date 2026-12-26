using System;

namespace PorQueDesligou
{
    public static class Relatorio
    {
        const string Marca = "/*DADOS*/null";

        /// <summary>Junta os dados do Windows com os do monitor e devolve o painel pronto.</summary>
        public static string Montar(string json, string pastaMonitor, int dias)
        {
            var modelo = Coletor.Recurso("painel.html");
            if (!modelo.Contains(Marca)) throw new InvalidOperationException("Modelo do painel inválido.");
            json = json.TrimEnd();
            if (!json.EndsWith("}")) throw new InvalidOperationException("Dados incompletos.");
            var completo = json.Substring(0, json.Length - 1) + ",\"monitor\":" + Historico.Interrompidas(pastaMonitor, DateTime.Now.AddDays(-dias)) + "}";
            return modelo.Replace(Marca, completo);
        }
    }
}

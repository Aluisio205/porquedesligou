using System;
using System.Globalization;
using System.Linq;

namespace PorQueDesligou
{
    /// <summary>Uma medição. Campo sem sensor fica vazio (null), nunca zero.</summary>
    public sealed class Amostra
    {
        public long T;
        public float? Cpu, Ram, TempCpu, Gpu, TempGpu, WattsCpu, WattsGpu;

        static string N(float? v) { return v.HasValue ? v.Value.ToString("0.#", CultureInfo.InvariantCulture) : ""; }
        float?[] Campos { get { return new[] { Cpu, Ram, TempCpu, Gpu, TempGpu, WattsCpu, WattsGpu }; } }

        public string Linha() { return T + ";" + string.Join(";", Campos.Select(N)); }

        public string Json() { return "[" + T + "," + string.Join(",", Campos.Select(c => c.HasValue ? N(c) : "null")) + "]"; }

        /// <summary>Devolve null se a linha estiver incompleta, o que é normal na última linha antes de uma queda de energia.</summary>
        public static Amostra Ler(string linha)
        {
            var p = linha.Split(';');
            if (p.Length != 8 || !long.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out var t) || t < 1000000000000) return null;
            var v = new float?[7];
            for (var i = 0; i < 7; i++)
            {
                if (p[i + 1].Length == 0) continue;
                if (!float.TryParse(p[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return null;
                v[i] = n;
            }
            return new Amostra { T = t, Cpu = v[0], Ram = v[1], TempCpu = v[2], Gpu = v[3], TempGpu = v[4], WattsCpu = v[5], WattsGpu = v[6] };
        }
    }
}

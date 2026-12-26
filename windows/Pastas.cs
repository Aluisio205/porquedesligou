using System;
using System.IO;

namespace PorQueDesligou
{
    static class Pastas
    {
        const string Nome = "Por que desligou";
        static string Em(Environment.SpecialFolder raiz, string sub) { return Path.Combine(Environment.GetFolderPath(raiz), Nome, sub); }

        /// <summary>Medições: pasta comum, para valer com ou sem administrador.</summary>
        public static string Monitor { get { return Em(Environment.SpecialFolder.CommonApplicationData, "monitor"); } }
        public static string Painel { get { return Em(Environment.SpecialFolder.LocalApplicationData, "painel"); } }
        public static string Navegador { get { return Em(Environment.SpecialFolder.LocalApplicationData, "webview"); } }
        public static string Tema { get { return Em(Environment.SpecialFolder.LocalApplicationData, "tema.txt"); } }
        public static string Componentes { get { return Em(Environment.SpecialFolder.LocalApplicationData, "componentes"); } }
        public static string Instalado { get { return Em(Environment.SpecialFolder.ProgramFiles, "PorQueDesligou.exe"); } }
    }
}

using System;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace PorQueDesligou
{
    /// <summary>Avisos entre as janelas do programa, que podem estar rodando com ou sem administrador.</summary>
    static class Sinal
    {
        public const string PararMonitor = @"Local\PorQueDesligou.PararMonitor", MostrarJanela = @"Local\PorQueDesligou.MostrarJanela";

        /// <summary>Cria o sinal. Se já existir, outra cópia do programa está fazendo esse papel.</summary>
        public static EventWaitHandle Criar(string nome, out bool novo)
        {
            try
            {
                var regras = new EventWaitHandleSecurity();
                regras.AddAccessRule(new EventWaitHandleAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
                    EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize, AccessControlType.Allow));
                regras.AddAccessRule(new EventWaitHandleAccessRule(WindowsIdentity.GetCurrent().User, EventWaitHandleRights.FullControl, AccessControlType.Allow));
                return new EventWaitHandle(false, EventResetMode.AutoReset, nome, out novo, regras);
            }
            catch (UnauthorizedAccessException) { novo = false; return null; }
        }

        public static bool Existe(string nome)
        {
            if (!EventWaitHandle.TryOpenExisting(nome, EventWaitHandleRights.Synchronize, out var h)) return false;
            h.Dispose();
            return true;
        }

        public static bool Enviar(string nome)
        {
            if (!EventWaitHandle.TryOpenExisting(nome, EventWaitHandleRights.Modify, out var h)) return false;
            using (h) return h.Set();
        }
    }
}

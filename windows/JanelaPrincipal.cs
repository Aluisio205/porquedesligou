using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;

namespace PorQueDesligou
{
    /// <summary>Janela do programa. O painel é desenhado pelo WebView2, componente do próprio Windows.</summary>
    sealed class JanelaPrincipal : Form
    {
        const string Endereco = "painel.example"; // domínio reservado: nunca sai para a internet
        readonly string html;
        readonly Action analisarDeNovo;
        readonly System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer { Interval = 2000 };
        WebView2 tela;
        FileStream trava;
        long ultima;
        bool ocupado;

        public JanelaPrincipal(string html, Action analisarDeNovo)
        {
            this.html = html; this.analisarDeNovo = analisarDeNovo;
            Text = "Por que desligou?";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Fundo(Escuro());
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            StartPosition = FormStartPosition.Manual;
            Size = new Size((int)(area.Width * .86), (int)(area.Height * .9));
            Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
            MinimumSize = new Size(480, 420);
            relogio.Tick += (s, e) => EnviarMedicoes();
        }

        static Color Fundo(bool escuro) { return escuro ? Color.FromArgb(15, 21, 20) : Color.FromArgb(243, 245, 244); }

        /// <summary>Tema escolhido no painel; sem escolha, o do Windows. Fica em arquivo para a janela já abrir na cor certa.</summary>
        static bool Escuro()
        {
            try { var t = File.ReadAllText(Pastas.Tema); if (t == "claro" || t == "escuro") return t == "escuro"; }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int v && v == 0;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            PintarBorda(Escuro());
        }

        void PintarBorda(bool escuro)
        {
            var sim = escuro ? 1 : 0;
            try { DwmSetWindowAttribute(Handle, 20, ref sim, 4); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            try { await AbrirPainel(); }
            catch (Exception erro) { if (!IsDisposed) SemComponente(erro); }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            relogio.Dispose();
            trava?.Dispose();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        async Task AbrirPainel()
        {
            Directory.CreateDirectory(Pastas.Painel);
            File.WriteAllText(Path.Combine(Pastas.Painel, "index.html"), html, new UTF8Encoding(false));
            CoreWebView2Environment.SetLoaderDllFolderPath(PrepararCarregador());
            var ambiente = await CoreWebView2Environment.CreateAsync(null, Pastas.Navegador);

            tela = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
            Controls.Add(tela);
            await tela.EnsureCoreWebView2Async(ambiente);
            var n = tela.CoreWebView2;
            n.Settings.AreDevToolsEnabled = false;
            n.Settings.AreDefaultContextMenusEnabled = false;
            n.Settings.IsStatusBarEnabled = false;
            n.SetVirtualHostNameToFolderMapping(Endereco, Pastas.Painel, CoreWebView2HostResourceAccessKind.DenyCors);
            n.NavigationStarting += (s, a) => { if (!DoPainel(a.Uri)) a.Cancel = true; };
            n.NewWindowRequested += (s, a) => a.Handled = true;
            n.WebMessageReceived += (s, a) => { if (DoPainel(a.Source)) Receber(a.WebMessageAsJson); };
            n.Navigate("https://" + Endereco + "/index.html");
        }

        static bool DoPainel(string uri) { return Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme == "https" && u.Host == Endereco; }

        /// <summary>O WebView2 exige um arquivo em disco. Ele fica travado e conferido enquanto a janela está aberta, para ninguém trocá-lo.</summary>
        string PrepararCarregador()
        {
            var certo = Bibliotecas.Bytes("WebView2Loader.dll");
            Directory.CreateDirectory(Pastas.Componentes);
            var caminho = Path.Combine(Pastas.Componentes, "WebView2Loader.dll");
            if (!File.Exists(caminho) || !File.ReadAllBytes(caminho).SequenceEqual(certo)) File.WriteAllBytes(caminho, certo);
            trava = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read);
            var lido = new byte[certo.Length];
            if (trava.Length != certo.Length || trava.Read(lido, 0, lido.Length) != lido.Length || !lido.SequenceEqual(certo)) throw new IOException("Componente alterado.");
            return Pastas.Componentes;
        }

        async void Receber(string json)
        {
            try
            {
                var m = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                var acao = m.TryGetValue("acao", out var x) ? x as string : null;
                var ligar = m.TryGetValue("ligar", out var y) && y is bool b && b;
                switch (acao)
                {
                    case "pronto": ultima = 0; await EnviarEstado(); EnviarMedicoes(); relogio.Start(); break;
                    case "estado": await EnviarEstado(); break;
                    case "monitor": await Mudar(() => { if (ligar) { MonitorBandeja.Ligar(Application.ExecutablePath); for (var i = 0; i < 50 && !MonitorBandeja.Ligado; i++) System.Threading.Thread.Sleep(100); } else if (!MonitorBandeja.Desligar()) throw new IOException("O monitor não respondeu."); }); break;
                    case "inicio": await Mudar(() => MudarInicio(ligar)); break;
                    case "tema": MudarTema(m.TryGetValue("tema", out var q) ? q as string : null, m.TryGetValue("escuro", out var w) && w is bool k && k); break;
                    case "pdf": await SalvarPdf(); break;
                    case "copiar": if (m.TryGetValue("texto", out var t) && t is string s && s.Length > 0) Clipboard.SetText(s); break;
                    case "pawnio": using (Process.Start("explorer.exe", "https://pawnio.eu/")) { } break;
                    case "analisar": analisarDeNovo(); break;
                }
            }
            catch (Exception e) { MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        void MudarTema(string tema, bool escuro)
        {
            BackColor = tela.DefaultBackgroundColor = Fundo(escuro);
            PintarBorda(escuro);
            File.WriteAllText(Pastas.Tema, tema == "claro" || tema == "escuro" ? tema : "auto");
        }

        static void MudarInicio(bool ligar)
        {
            if (Programa.EhAdmin()) { if (ligar) InicioAutomatico.Ligar(); else InicioAutomatico.Desligar(); return; }
            using (var p = Programa.ComoAdmin("--inicio " + (ligar ? "1" : "0")))
            {
                if (p == null) return; // a pessoa recusou o pedido
                p.WaitForExit();
                if (p.ExitCode != 0) throw new IOException("Não consegui mudar a inicialização automática.");
            }
        }

        async Task Mudar(Action a)
        {
            if (ocupado) return;
            ocupado = true;
            try { await Task.Run(a); }
            finally { ocupado = false; if (!IsDisposed) await EnviarEstado(); }
        }

        async Task EnviarEstado()
        {
            var e = await Task.Run(() => new { tipo = "estado", ligado = MonitorBandeja.Ligado, inicio = InicioAutomatico.Ligado, pawnio = Sensores.TemPawnIO(), admin = Programa.EhAdmin(), falha = Historico.Falha(Pastas.Monitor) });
            Enviar(new JavaScriptSerializer().Serialize(e));
        }

        void EnviarMedicoes()
        {
            var ligado = MonitorBandeja.Ligado;
            var novas = ligado ? Historico.AoVivo(Pastas.Monitor).Where(a => a.T > ultima).ToList() : new List<Amostra>();
            if (novas.Count > 0) ultima = novas[novas.Count - 1].T;
            Enviar("{\"tipo\":\"medicoes\",\"ligado\":" + (ligado ? "true" : "false") + ",\"lista\":[" + string.Join(",", novas.Select(a => a.Json())) + "]}");
        }

        void Enviar(string json) { if (!IsDisposed && tela?.CoreWebView2 != null) tela.CoreWebView2.PostWebMessageAsJson(json); }

        async Task SalvarPdf()
        {
            using (var d = new SaveFileDialog { Filter = "PDF|*.pdf", FileName = "Por que desligou " + DateTime.Now.ToString("yyyy-MM-dd") + ".pdf" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                // Assim o PDF sai com as cores de fundo e as margens definidas no painel, no tema em uso
                var r = await tela.CoreWebView2.CallDevToolsProtocolMethodAsync("Page.printToPDF", "{\"printBackground\":true,\"preferCSSPageSize\":true}");
                var o = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(r);
                try { File.WriteAllBytes(d.FileName, Convert.FromBase64String((string)o["data"])); }
                catch (IOException) { throw new IOException("Não consegui salvar o PDF. Feche o arquivo se ele estiver aberto e tente de novo."); }
            }
        }

        void SemComponente(Exception erro)
        {
            Controls.Clear();
            var claro = !Escuro(); var tinta = claro ? Color.FromArgb(20, 32, 31) : Color.FromArgb(234, 240, 239);
            var caixa = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(40), AutoScroll = true };
            var falta = erro is WebView2RuntimeNotFoundException;
            caixa.Controls.Add(new Label { AutoSize = true, ForeColor = tinta, Font = new Font("Segoe UI", 16, FontStyle.Bold), Text = falta ? "Falta um componente do Windows" : "Não consegui abrir o painel" });
            caixa.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(640, 0), Margin = new Padding(3, 8, 3, 16), ForeColor = tinta, Font = new Font("Segoe UI", 10.5f),
                Text = falta ? "O painel usa o WebView2, da Microsoft, que não está neste computador. Instale-o e abra o programa de novo." : erro.Message });
            if (falta) caixa.Controls.Add(Botao("Baixar da Microsoft", () => { using (Process.Start("explorer.exe", "https://go.microsoft.com/fwlink/p/?LinkId=2124703")) { } }));
            else caixa.Controls.Add(Botao("Copiar detalhes", () => Clipboard.SetText(Application.ProductVersion + "\r\n" + erro)));
            Controls.Add(caixa);
        }

        static Button Botao(string texto, Action a)
        {
            var b = new Button { Text = texto, AutoSize = true, Padding = new Padding(12, 6, 12, 6), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(77, 189, 178), ForeColor = Color.FromArgb(10, 35, 34), Font = new Font("Segoe UI", 10.5f, FontStyle.Bold) };
            b.FlatAppearance.BorderSize = 0;
            b.Click += (s, e) => a();
            return b;
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int valor, int tamanho);
    }
}

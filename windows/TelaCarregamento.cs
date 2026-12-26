using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PorQueDesligou
{
    /// <summary>Janela sem borda exibida durante a análise. Dá lugar à janela principal no final.</summary>
    sealed class TelaCarregamento : Form
    {
        static readonly Color Fundo = Color.FromArgb(13, 43, 42), Trilho = Color.FromArgb(32, 72, 69), Marca = Color.FromArgb(77, 189, 178),
            Tinta = Color.FromArgb(10, 35, 34), Texto = Color.FromArgb(240, 247, 246), Suave = Color.FromArgb(157, 183, 179), Aviso = Color.FromArgb(251, 179, 21);

        readonly int dias; readonly Action<string> aoTerminar;
        readonly System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer { Interval = 16 };
        readonly Stopwatch tempo = Stopwatch.StartNew();
        readonly Font fTitulo, fPasso, fMiudo;
        readonly Image logo = Image.FromStream(typeof(TelaCarregamento).Assembly.GetManifestResourceStream("logo.png"));
        readonly float escala;
        readonly BotaoPlano fechar, copiar, sair;
        string passo = "Preparando a análise", erro, detalhes;
        double alvo = 2, atual;
        bool pronto;

        public TelaCarregamento(int dias, Action<string> aoTerminar)
        {
            this.dias = dias; this.aoTerminar = aoTerminar;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) escala = g.DpiX / 96f;
            Text = "Por que desligou?";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(E(520), E(320));
            BackColor = Fundo; DoubleBuffered = true; ResizeRedraw = true;
            fTitulo = Fonte(22, FontStyle.Bold); fPasso = Fonte(15, FontStyle.Regular); fMiudo = Fonte(12.5f, FontStyle.Regular);

            fechar = Botao("\u00D7", "Cancelar análise", E(476), E(8), E(36), E(32), false);
            fechar.Font = Fonte(20, FontStyle.Regular);
            fechar.Click += (s, e) => Close();
            copiar = Botao("Copiar detalhes", "Copiar detalhes do erro", E(40), E(252), E(144), E(38), true);
            copiar.Click += (s, e) => { try { Clipboard.SetText(detalhes); copiar.Text = "Copiado"; } catch (ExternalException) { copiar.Text = "Tente de novo"; } };
            sair = Botao("Fechar", "Fechar", E(194), E(252), E(100), E(38), false);
            sair.Click += (s, e) => Close();
            copiar.Visible = sair.Visible = false;
            CancelButton = fechar;

            relogio.Tick += (s, e) => Animar();
        }

        int E(float v) { return (int)Math.Round(v * escala); }
        Font Fonte(float px, FontStyle estilo) { return new Font("Segoe UI", px * escala, estilo, GraphicsUnit.Pixel); }

        BotaoPlano Botao(string texto, string nome, int x, int y, int l, int a, bool principal)
        {
            var b = new BotaoPlano { Text = texto, AccessibleName = nome, Bounds = new Rectangle(x, y, l, a), Font = Fonte(14, principal ? FontStyle.Bold : FontStyle.Regular),
                BackColor = principal ? Marca : Fundo, ForeColor = principal ? Tinta : Texto };
            b.FlatAppearance.MouseOverBackColor = principal ? Color.FromArgb(110, 208, 198) : Trilho;
            b.FlatAppearance.MouseDownBackColor = b.FlatAppearance.MouseOverBackColor;
            Controls.Add(b);
            return b;
        }

        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ClassStyle |= 0x20000; /* sombra */ p.Style |= 0x20000; /* minimizar pela barra de tarefas */ return p; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            var cantos = 2; // cantos arredondados do Windows 11; ignorado no 10
            try { DwmSetWindowAttribute(Handle, 33, ref cantos, 4); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ActiveControl = null;
            Activate();
            relogio.Start();
            Task.Factory.StartNew(Analisar, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            relogio.Stop();
            // A leitura não altera nada, então cancelar é só encerrar o processo.
            if (!pronto) Environment.Exit(0);
        }

        void Analisar()
        {
            try
            {
                var json = Ler();
                var html = Relatorio.Montar(json, Pastas.Monitor, dias);
                NaTela(() => { pronto = true; alvo = 100; passo = "Pronto"; });
                Thread.Sleep(500);
                NaTela(() => aoTerminar(html));
            }
            catch (Exception e) { NaTela(() => MostrarErro(e)); }
        }

        // Método separado: se faltar o PowerShell do Windows, a falha acontece aqui dentro e vira mensagem na tela.
        [MethodImpl(MethodImplOptions.NoInlining)]
        string Ler() { return Coletor.Coletar(dias, Avancar); }

        void Avancar(int pct, string texto) { NaTela(() => { alvo = Math.Max(alvo, pct); passo = texto; }); }

        void NaTela(Action a)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (InvalidOperationException) { }
        }

        void MostrarErro(Exception e)
        {
            relogio.Stop();
            pronto = true;
            erro = e.Message;
            detalhes = "Por que desligou? " + Application.ProductVersion + "\r\n" + Environment.OSVersion + "\r\nEtapa: " + passo + "\r\n" + e;
            fechar.Visible = false; copiar.Visible = sair.Visible = true;
            CancelButton = sair; copiar.Focus();
            Text = "Por que desligou? Erro";
            Invalidate();
        }

        void Animar()
        {
            // Aproxima a barra do valor real aos poucos; nunca passa dele
            atual += (alvo - atual) * 0.09;
            if (alvo - atual < 0.1) atual = alvo;
            var t = (int)atual + "% - Por que desligou?";
            if (Text != t) Text = t;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(logo, new Rectangle(E(40), E(40), E(64), E(64)));
            Escrever(g, "Por que desligou?", fTitulo, Texto, new Rectangle(E(40), E(122), E(440), E(34)));

            if (erro != null)
            {
                Escrever(g, "Não foi possível concluir a análise", fPasso, Aviso, new Rectangle(E(40), E(160), E(440), E(24)));
                Escrever(g, erro, fMiudo, Suave, new Rectangle(E(40), E(186), E(440), E(56)), TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
                return;
            }

            Escrever(g, "Analisando os últimos " + dias + " dias deste computador", fPasso, Suave, new Rectangle(E(40), E(158), E(440), E(24)));
            Escrever(g, passo, fPasso, Texto, new Rectangle(E(40), E(212), E(380), E(24)));
            Escrever(g, (int)atual + "%", fPasso, Texto, new Rectangle(E(420), E(212), E(60), E(24)), TextFormatFlags.Right);

            var trilho = new RectangleF(E(40), E(244), E(440), E(8));
            Barra(g, trilho, Trilho);
            var cheio = new RectangleF(trilho.X, trilho.Y, Math.Max(trilho.Height, (float)(trilho.Width * atual / 100)), trilho.Height);
            Barra(g, cheio, Marca);
            if (SystemInformation.UIEffectsEnabled && cheio.Width > E(30))
            {
                // brilho que percorre a barra: mostra que o programa está vivo mesmo numa etapa demorada
                var x = cheio.X + (float)(tempo.Elapsed.TotalSeconds / 1.6 % 1) * (cheio.Width + E(80)) - E(80);
                using (var forma = Arredondado(cheio, cheio.Height / 2))
                using (var luz = new LinearGradientBrush(new RectangleF(x - 1, cheio.Y, E(80) + 2, cheio.Height), Color.Transparent, Color.Transparent, 0f))
                {
                    luz.InterpolationColors = new ColorBlend { Positions = new[] { 0f, .5f, 1f }, Colors = new[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(110, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) } };
                    var antes = g.Save();
                    g.SetClip(forma);
                    g.FillRectangle(luz, x, cheio.Y, E(80), cheio.Height);
                    g.Restore(antes);
                }
            }
            Escrever(g, "Só leitura. Os dados ficam neste computador.", fMiudo, Suave, new Rectangle(E(40), E(268), E(440), E(22)));
        }

        static void Escrever(Graphics g, string t, Font f, Color c, Rectangle r, TextFormatFlags extra = TextFormatFlags.EndEllipsis)
        {
            TextRenderer.DrawText(g, t, f, r, c, extra | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        static void Barra(Graphics g, RectangleF r, Color c)
        {
            using (var p = Arredondado(r, r.Height / 2)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        static GraphicsPath Arredondado(RectangleF r, float raio)
        {
            var d = raio * 2; var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        // Arrastar a janela por qualquer ponto
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
        }

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int valor, int tamanho);

        sealed class BotaoPlano : Button
        {
            public BotaoPlano() { FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand; UseVisualStyleBackColor = false; }
        }
    }
}

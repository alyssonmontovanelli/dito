// A janela do Dito: lista de calls, análise, transcrição colorida, pessoas (renomear) e chat. Só texto.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

static class Tema
{
    // moldura escura, leitura em papel claro; todo texto tem contraste de pelo menos 4,5 com o fundo dele
    public static readonly Color Fundo = C("#0B0D1A"), Painel = C("#171B33"), Cartao = C("#262C4F"), Linha = C("#363E6B"),
        Texto = Color.White, Fraco = C("#B9BEDD"), Roxo = C("#6A45FF"), Ambar = C("#FFC15E"), Vermelho = C("#D92645"), Verde = C("#3DDC97"),
        Papel = C("#F7F6FD"), Campo = C("#E9E6FA"), Lilas = C("#DDD5FF"), Tinta = C("#191B30"), TintaFraca = C("#565B7C"), Destaque = C("#5A38E0"), Alerta = C("#C4183A");
    static readonly Color[] Vozes = { C("#9A5200"), C("#04724D"), C("#0B63A5"), C("#B3196B"), C("#7A2FBF"), C("#B23B12"), C("#4A6B0A") }; // no papel
    static Color C(string h) { return ColorTranslator.FromHtml(h); }

    public static Color Voz(string rotulo)
    {
        int n;
        return rotulo.StartsWith("Pessoa ") && int.TryParse(rotulo.Substring(7), out n) && n > 0 ? Vozes[(n - 1) % Vozes.Length] : Destaque;
    }

    public static Color Mistura(Color a, Color b, float q)
    {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * q), (int)(a.G + (b.G - a.G) * q), (int)(a.B + (b.B - a.B) * q));
    }

    public static GraphicsPath Redondo(Rectangle r, int raio)
    {
        var p = new GraphicsPath();
        int d = raio * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

// Leva um valor até o alvo em uns 150 ms e redesenha o controle. Parado, não gasta nada.
class Suave
{
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint acao, uint p, ref bool valor, uint f);
    public static readonly bool Ligado = Animacoes();
    readonly System.Windows.Forms.Timer passo = new System.Windows.Forms.Timer { Interval = 15 };
    readonly Control dono;
    float alvo;
    public float Valor;

    static bool Animacoes() { bool sim = true; SystemParametersInfo(0x1042, 0, ref sim, 0); return sim; } // respeita "Efeitos de animação" do Windows

    public Suave(Control c)
    {
        dono = c;
        c.Disposed += delegate { passo.Dispose(); };
        passo.Tick += delegate
        {
            Valor += (alvo - Valor) * 0.35f;
            if (Math.Abs(alvo - Valor) < 0.02f) { Valor = alvo; passo.Stop(); }
            dono.Invalidate();
        };
    }

    public void Ir(float a)
    {
        alvo = a;
        if (Ligado && dono.IsHandleCreated && dono.Visible) { passo.Start(); return; }
        passo.Stop();
        Valor = a;
        dono.Invalidate();
    }
}

class Botao : Button
{
    Color antes = Tema.Cartao, cor = Tema.Cartao;
    readonly Suave troca, sobre;
    bool apertado;
    public int Raio = 14;

    public Color Cor
    {
        get { return cor; }
        set
        {
            if (value == cor) return;
            antes = Tema.Mistura(antes, cor, troca.Valor);
            cor = value;
            troca.Valor = 0;
            troca.Ir(1);
        }
    }

    public Botao()
    {
        troca = new Suave(this) { Valor = 1 };
        sobre = new Suave(this);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        ForeColor = Tema.Texto;
        Font = new Font("Segoe UI Semibold", 9.75f);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnMouseEnter(EventArgs e) { sobre.Ir(1); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { sobre.Ir(0); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { apertado = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { apertado = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent.BackColor);
        var c = !Enabled ? Tema.Linha : Tema.Mistura(Tema.Mistura(antes, cor, troca.Valor), Color.White, 0.14f * sobre.Valor);
        if (Enabled && apertado) c = Tema.Mistura(c, Color.Black, 0.18f);
        using (var p = Tema.Redondo(new Rectangle(0, 0, Width - 1, Height - 1), Math.Min(Height / 2 - 1, Raio)))
        using (var b = new SolidBrush(c)) g.FillPath(b, p);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Enabled ? ForeColor : Tema.Fraco, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -6, -6));
    }
}

// RichTextBox com o motor de texto atual do Windows: monta uma call longa 4x mais rápido e rola certo além de 65 mil pixels.
class Texto : RichTextBox
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string nome);
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; if (LoadLibrary("msftedit.dll") != IntPtr.Zero) p.ClassName = "RICHEDIT50W"; return p; }
    }
}

// Painel de cantos redondos.
class Moldura : Panel
{
    public Moldura() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(Parent.BackColor);
        using (var p = Tema.Redondo(new Rectangle(0, 0, Width - 1, Height - 1), 14))
        using (var b = new SolidBrush(BackColor)) e.Graphics.FillPath(b, p);
    }
}

// ListBox que não pisca e destaca o item sob o mouse.
class Lista : ListBox
{
    public int Sobre = -1;

    void Destacar(int n)
    {
        if (n == Sobre) return;
        foreach (var i in new[] { Sobre, n }) if (i >= 0 && i < Items.Count) Invalidate(GetItemRectangle(i));
        Sobre = n;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int n = IndexFromPoint(e.Location);
        Destacar(n >= 0 && n < Items.Count ? n : -1);
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { Destacar(-1); base.OnMouseLeave(e); }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x14 && Items.Count > 0) // apagar o fundo: só o que sobra abaixo do último item, cada item pinta o seu
        {
            int y = GetItemRectangle(Items.Count - 1).Bottom;
            if (y < Height)
                using (var g = Graphics.FromHdc(m.WParam))
                using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, 0, y, Width, Height - y);
            m.Result = (IntPtr)1;
            return;
        }
        base.WndProc(ref m);
    }
}

// Barra de rolagem fina por cima da nativa, que continua lá embaixo cuidando do teclado e do leitor de tela.
class Rolagem : Control
{
    [StructLayout(LayoutKind.Sequential)] struct Info { public int Tam, Quais, Min, Max, Pagina, Pos, Arrasto; }
    [DllImport("user32.dll")] static extern bool GetScrollInfo(IntPtr h, int barra, ref Info i);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int qual);

    class Ouvido : NativeWindow
    {
        public Rolagem Dono;
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x020A && Dono.Visible && ((long)m.WParam & 8) == 0) // com Ctrl é zoom, fica com o alvo
            {
                Dono.Girar((short)((long)m.WParam >> 16));
                return;
            }
            base.WndProc(ref m);
            if (m.Msg == 0x0F) Dono.Atualizar();
        }
    }

    readonly Control alvo;
    readonly int porGiro;
    readonly Action<int> ir;
    readonly Suave sobre;
    readonly System.Windows.Forms.Timer passo = new System.Windows.Forms.Timer { Interval = 15 };
    Info info;
    float atual, destino;
    int pega = -1;

    // porGiro: quanto anda a cada clique da roda, na unidade da barra do alvo (pixel ou item)
    public Rolagem(Control alvo, int porGiro, Action<int> ir)
    {
        this.alvo = alvo;
        this.porGiro = porGiro;
        this.ir = ir;
        sobre = new Suave(this);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Visible = false;
        var ouvido = new Ouvido { Dono = this };
        alvo.HandleCreated += delegate { ouvido.AssignHandle(alvo.Handle); };
        if (alvo.IsHandleCreated) ouvido.AssignHandle(alvo.Handle);
        alvo.Resize += delegate { Atualizar(); };
        alvo.VisibleChanged += delegate { Atualizar(); };
        passo.Tick += delegate
        {
            atual += (destino - atual) * 0.3f;
            if (Math.Abs(destino - atual) < 1) { atual = destino; passo.Stop(); }
            ir((int)Math.Round(atual));
        };
        Disposed += delegate { passo.Dispose(); };
        alvo.Parent.Controls.Add(this);
        BringToFront();
    }

    int Fim { get { return info.Tam == 0 ? 0 : Math.Max(0, info.Max - info.Min - info.Pagina + 1); } }
    int Altura { get { return Math.Max(Width * 2, (int)((long)Height * info.Pagina / Math.Max(1, info.Max - info.Min + 1))); } }
    int Topo { get { return Fim == 0 ? 0 : (int)((long)(Height - Altura) * Math.Min(info.Pos, Fim) / Fim); } }

    void Atualizar()
    {
        if (!alvo.IsHandleCreated) return;
        var novo = new Info { Tam = 28, Quais = 0x17 };
        if ((GetWindowLong(alvo.Handle, -16) & 0x200000) == 0 || !GetScrollInfo(alvo.Handle, 1, ref novo)) novo = new Info(); // sem barra nativa: tudo cabe
        if (novo.Max != info.Max) passo.Stop(); // o conteúdo mudou no meio da rolagem
        bool mudou = novo.Max != info.Max || novo.Pagina != info.Pagina || novo.Pos != info.Pos;
        info = novo;
        int w = SystemInformation.VerticalScrollBarWidth;
        var lugar = new Rectangle(alvo.Right - w, alvo.Top, w, alvo.Height);
        if (Bounds != lugar) Bounds = lugar;
        bool ver = alvo.Visible && Fim > 0;
        if (Visible != ver) Visible = ver;
        if (mudou) Invalidate();
    }

    void Girar(int delta)
    {
        Atualizar();
        if (!passo.Enabled && Math.Abs(atual - info.Pos) >= 1) atual = destino = info.Pos; // rolou por teclado ou arrastando
        destino = Math.Max(0, Math.Min(Fim, destino - delta / 120f * porGiro));
        if (Suave.Ligado && porGiro > 1) { passo.Start(); return; }
        atual = destino;
        ir((int)Math.Round(destino));
    }

    protected override void OnMouseWheel(MouseEventArgs e) { Girar(e.Delta); }
    protected override void OnMouseEnter(EventArgs e) { sobre.Ir(1); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { sobre.Ir(0); base.OnMouseLeave(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pega = -1; base.OnMouseUp(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        passo.Stop();
        pega = e.Y >= Topo && e.Y < Topo + Altura ? e.Y - Topo : Altura / 2; // fora da alça: ela vem até o mouse
        OnMouseMove(e);
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (pega >= 0 && Height > Altura)
        {
            ir((int)Math.Max(0, Math.Min(Fim, (long)(e.Y - pega) * Fim / (Height - Altura))));
            Atualizar();
        }
        base.OnMouseMove(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent.BackColor);
        int w = Width * 2 / 5 + (int)(Width / 6f * sobre.Valor);
        using (var p = Tema.Redondo(new Rectangle((Width - w) / 2, Topo + 1, w, Altura - 3), w / 2))
        using (var b = new SolidBrush(Tema.Mistura(Tema.Linha, Tema.Fraco, 0.35f + 0.5f * sobre.Valor))) g.FillPath(b, p);
    }
}

// CheckBox com aparência de chave liga/desliga (continua sendo CheckBox: teclado e leitor de tela funcionam).
class Chave : CheckBox
{
    readonly Suave lado;

    public Chave()
    {
        lado = new Suave(this);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Hand;
        ForeColor = Tema.Fraco;
    }

    protected override void OnCheckedChanged(EventArgs e) { lado.Ir(Checked ? 1 : 0); base.OnCheckedChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent.BackColor);
        int h = Height * 2 / 3, w = h * 2, y = (Height - h) / 2;
        using (var p = Tema.Redondo(new Rectangle(1, y, w, h), h / 2))
        using (var b = new SolidBrush(Tema.Mistura(Tema.Linha, Tema.Roxo, lado.Valor))) g.FillPath(b, p);
        g.FillEllipse(Brushes.White, 3 + (w - h) * lado.Valor, y + 2, h - 4, h - 4);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(w + 10, 0, Width - w - 10, Height), ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
    }
}

// Aviso no canto da tela: não rouba o foco e fica fora do compartilhamento de tela.
class Aviso : Form
{
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint modo);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int atributo, ref int valor, int tamanho);
    static Aviso atual;
    readonly System.Windows.Forms.Timer fim = new System.Windows.Forms.Timer();

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80; return p; } // sem ativar, fora do Alt+Tab
    }

    public static void Mostrar(string titulo, string corpo, Action abrir)
    {
        if (atual != null) atual.Close();
        atual = new Aviso(titulo, corpo, abrir);
        atual.Show();
    }

    Aviso(string titulo, string corpo, Action abrir)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Tema.Cartao;
        StartPosition = FormStartPosition.Manual;
        float k;
        using (var g = CreateGraphics()) k = g.DpiX / 96f;
        int larg = (int)(400 * k), m = (int)(14 * k);
        var fonte = new Font("Segoe UI", 10);
        int alt = TextRenderer.MeasureText(corpo, fonte, new Size(larg - 2 * m, 0), TextFormatFlags.WordBreak).Height;
        alt = Math.Min(alt + 4, (int)(260 * k));
        var t = new Label { Text = titulo, Font = new Font("Segoe UI Semibold", 9.5f), ForeColor = Tema.Ambar, Bounds = new Rectangle(m, m, larg - 2 * m, (int)(20 * k)) };
        var c = new Label { Text = corpo, Font = fonte, ForeColor = Tema.Texto, UseMnemonic = false, Bounds = new Rectangle(m, m + (int)(24 * k), larg - 2 * m, alt) };
        Controls.Add(t);
        Controls.Add(c);
        ClientSize = new Size(larg, alt + (int)(24 * k) + 2 * m);
        var area = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(area.Right - Width - m, area.Bottom - Height - m);
        EventHandler clique = delegate { Close(); abrir(); };
        Click += clique;
        t.Click += clique;
        c.Click += clique;
        fim.Interval = 30000;
        fim.Tick += delegate { Close(); };
        fim.Start();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SetWindowDisplayAffinity(Handle, 0x11); int redondo = 2; DwmSetWindowAttribute(Handle, 33, ref redondo, 4); }
    protected override void OnFormClosed(FormClosedEventArgs e) { fim.Dispose(); if (atual == this) atual = null; base.OnFormClosed(e); }
}

class Janela : Form
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int atributo, ref int valor, int tamanho);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string ids);

    readonly NotifyIcon bandeja = new NotifyIcon();
    readonly Icon iconeNormal = Recurso("dito.ico"), iconeGravando = Recurso("gravando.ico");
    readonly Botao btGravar = new Botao(), btEnviar = new Botao(), btSalvarNomes = new Botao();
    readonly Botao[] abas = { new Botao(), new Botao(), new Botao(), new Botao(), new Botao() };
    readonly Botao btVoz = new Botao();
    readonly Chave modoAtivo = new Chave();
    class Item { public string Titulo, Hora, Corpo; public Color Cor; }
    readonly List<Item> feed = new List<Item>(); // linha do tempo do Ao vivo, mais recente por último
    readonly List<Item> chat = new List<Item>(); // conversa com a IA, até fechar o app
    readonly List<string> vistos = new List<string>(); // ordem de aparição = cor da pessoa
    string tituloCall = "", subCall = "";
    AoVivo sessao, avulsa;
    bool ouvindoPergunta;
    DateTime ouvindoDesde;
    readonly Label ouvindo = new Label(); // no lugar do campo enquanto o microfone está aberto
    readonly System.Windows.Forms.Timer pulso = new System.Windows.Forms.Timer { Interval = 500 };
    readonly Lista lista = new Lista();
    readonly Font miuda = new Font("Segoe UI", 8.5f);
    readonly Dictionary<string, string> vistas = new Dictionary<string, string>(); // calls já baixadas: reabrir é na hora
    readonly Texto texto = new Texto();
    readonly TableLayoutPanel pessoas = new TableLayoutPanel();
    readonly TextBox pergunta = new TextBox();
    readonly Label status = new Label(), titulo = new Label(), sub = new Label();
    readonly Chave detectar = new Chave(), semPerguntar = new Chave(), comWindows = new Chave();
    readonly System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer();
    readonly string config = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.txt");
    readonly Dictionary<string, TextBox> caixasNome = new Dictionary<string, TextBox>();
    bool autoIniciada, perguntando, recusada, sair, carregando = true, enviando, avisouErro, avisouMudo;
    DateTime semCallDesde = DateTime.MinValue, inicio;
    string falta, selecionada; // falta: call com a transcrição guardada e ainda sem resumo
    bool resumindo, resumoFalhou, adiantando;
    DateTime tentarResumo, tentarEnvio;
    Dictionary<string, object> call, montada; // montada: call que está na aba Pessoas
    int aba, ticks, paradas;

    static Icon Recurso(string nome)
    {
        using (var s = typeof(Janela).Assembly.GetManifestResourceStream(nome))
            return new Icon(s, SystemInformation.SmallIconSize.Width * 2, SystemInformation.SmallIconSize.Height * 2);
    }

    public Janela()
    {
        SuspendLayout();
        Text = "Dito";
        Icon = iconeNormal;
        Font = new Font("Segoe UI", 10);
        BackColor = Tema.Fundo;
        ForeColor = Tema.Texto;
        ClientSize = new Size(1080, 680);
        MinimumSize = new Size(900, 560);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;

        // cabeçalho
        var topo = new Panel { Bounds = new Rectangle(0, 0, 1080, 84), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Tema.Painel };
        var logo = new PictureBox { Bounds = new Rectangle(20, 16, 52, 52), SizeMode = PictureBoxSizeMode.Zoom, Image = Image.FromStream(typeof(Janela).Assembly.GetManifestResourceStream("dito.png")) };
        topo.Controls.Add(logo);
        topo.Controls.Add(new Label { Text = "Dito", Font = new Font("Segoe UI Semibold", 18), Bounds = new Rectangle(84, 12, 220, 36), ForeColor = Tema.Texto });
        status.SetBounds(86, 50, 770, 22);
        status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; // encolhe junto: não cobre o botão de gravar
        status.ForeColor = Tema.Fraco;
        status.AutoEllipsis = true;
        topo.Controls.Add(status);
        Por(topo, btGravar, "●  Gravar call", 872, 22, 188, 42, delegate { Alternar(); });
        btGravar.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btGravar.Cor = Tema.Roxo;
        Controls.Add(topo);

        // lista de calls
        Controls.Add(new Label { Text = "Conversas", Font = new Font("Segoe UI Semibold", 13), Bounds = new Rectangle(16, 94, 270, 30), ForeColor = Tema.Texto });
        lista.SetBounds(12, 128, 288, 484);
        lista.AccessibleName = "Conversas";
        lista.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
        lista.DrawMode = DrawMode.OwnerDrawFixed;
        lista.ItemHeight = 62;
        lista.BorderStyle = BorderStyle.None;
        lista.BackColor = Tema.Fundo;
        lista.IntegralHeight = false;
        lista.DrawItem += DesenharItem;
        lista.SelectedIndexChanged += delegate { if (!carregando) Abrir(); };
        lista.Click += delegate { if (aba > 2 && lista.SelectedIndex >= 0) { aba = 0; Mostrar_(); } }; // no Chat e no Ao vivo, clicar numa call não mostrava nada
        Controls.Add(lista);
        new Rolagem(lista, 1, delegate(int v) { lista.TopIndex = v; });

        // conteúdo
        var direita = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        titulo.SetBounds(318, 94, 744, 32);
        titulo.Font = new Font("Segoe UI Semibold", 15);
        titulo.AutoEllipsis = true;
        titulo.Anchor = direita;
        sub.SetBounds(320, 126, 742, 20);
        sub.ForeColor = Tema.Fraco;
        sub.Anchor = direita;
        sub.AutoEllipsis = true;
        Controls.Add(titulo);
        Controls.Add(sub);
        var nomesAbas = new[] { "Análise", "Transcrição", "Pessoas", "Ao vivo", "Chat" };
        for (int i = 0; i < abas.Length; i++)
        {
            int n = i;
            Por(this, abas[i], nomesAbas[i], 320 + i * 112, 152, 104, 32, delegate { aba = n; Mostrar_(); });
        }

        var cartao = new Moldura { Bounds = new Rectangle(320, 192, 748, 364), BackColor = Tema.Papel, Padding = new Padding(18, 14, 6, 12) };
        cartao.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        texto.Dock = DockStyle.Fill;
        texto.ReadOnly = true;
        texto.BorderStyle = BorderStyle.None;
        texto.BackColor = Tema.Papel;
        texto.ForeColor = Tema.Tinta;
        texto.ScrollBars = RichTextBoxScrollBars.Vertical;
        texto.DetectUrls = false; // transcrição é fala de terceiros: nada vira link clicável
        pessoas.Dock = DockStyle.Fill;
        pessoas.AutoScroll = true;
        pessoas.ColumnCount = 2;
        pessoas.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        pessoas.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        pessoas.Visible = false;
        cartao.Controls.Add(texto);
        cartao.Controls.Add(pessoas);
        Controls.Add(cartao);
        new Rolagem(texto, 96, RolarTexto);
        new Rolagem(pessoas, 96, delegate(int v) { pessoas.AutoScrollPosition = new Point(0, v); });

        // pergunta
        var barra = new Moldura { Bounds = new Rectangle(320, 566, 598, 46), BackColor = Tema.Papel };
        barra.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        pergunta.SetBounds(16, 12, 530, 24);
        pergunta.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        pergunta.BorderStyle = BorderStyle.None;
        pergunta.BackColor = Tema.Papel;
        pergunta.ForeColor = Tema.Tinta;
        pergunta.Font = new Font("Segoe UI", 11);
        pergunta.AccessibleName = "Pergunta sobre suas calls";
        pergunta.HandleCreated += delegate { SendMessage(pergunta.Handle, 0x1501, (IntPtr)1, "Pergunte sobre suas conversas…"); };
        barra.Controls.Add(pergunta);
        ouvindo.Bounds = pergunta.Bounds;
        ouvindo.Anchor = pergunta.Anchor;
        ouvindo.ForeColor = Tema.Alerta;
        ouvindo.Font = pergunta.Font;
        ouvindo.AutoEllipsis = true;
        ouvindo.Visible = false;
        barra.Controls.Add(ouvindo);
        Controls.Add(barra);
        Por(this, btEnviar, "Enviar", 930, 566, 138, 46, delegate { if (ouvindoPergunta) Voz(); else Perguntar(pergunta.Text.Trim(), false); });
        btEnviar.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        btEnviar.Cor = Tema.Roxo;
        AcceptButton = btEnviar;
        Por(barra, btVoz, "\uE720", 554, 4, 38, 38, delegate { Voz(); }); // microfone
        btVoz.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btVoz.Font = new Font("Segoe MDL2 Assets", 12);
        btVoz.Raio = 19;
        btVoz.Cor = Tema.Lilas;
        btVoz.ForeColor = Tema.Destaque;
        btVoz.AccessibleName = "Perguntar por voz";
        pulso.Tick += delegate { Pulsar(); };
        var dica = new ToolTip();
        dica.SetToolTip(btVoz, "Clique, fale e clique em Enviar. Esc cancela.");
        var avisoVoz = new Label { Text = "Por voz: clique no microfone, fale e clique em Enviar. Numa call, fique no mudo no Zoom/Meet: senão os outros ouvem.", Bounds = new Rectangle(320, 614, 748, 18), ForeColor = Tema.Fraco, Font = new Font("Segoe UI", 8.5f) };
        avisoVoz.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        Controls.Add(avisoVoz);

        Caixa(detectar, "Detectar Zoom e Meet", 16, 205);
        Caixa(semPerguntar, "Gravar sem perguntar", 228, 205);
        Caixa(comWindows, "Iniciar com o Windows", 440, 205);
        Caixa(modoAtivo, "Modo ativo (sugestões)", 652, 220);
        modoAtivo.CheckedChanged += delegate { if (sessao != null) sessao.Ativo = modoAtivo.Checked; };

        btSalvarNomes.Text = "Salvar nomes e refazer a análise";
        btSalvarNomes.Size = new Size(280, 40);
        btSalvarNomes.Cor = Tema.Roxo;
        btSalvarNomes.Click += delegate { SalvarNomes(); };

        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(false);
        PerformLayout();
        lista.ItemHeight = lista.ItemHeight * DeviceDpi / 96;

        var salvo = File.Exists(config) ? File.ReadAllText(config) : "detectar iniciar";
        detectar.Checked = salvo.Contains("detectar");
        semPerguntar.Checked = salvo.Contains("auto");
        comWindows.Checked = salvo.Contains("iniciar");
        modoAtivo.Checked = salvo.Contains("vivo");
        carregando = false;
        Salvar();

        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir", null, delegate { Mostrar(); });
        menu.Items.Add("Gravar / Parar", null, delegate { Alternar(); });
        menu.Items.Add("Sair", null, delegate { if (Gravador.Gravando) Alternar(); sair = true; Close(); });
        bandeja.ContextMenuStrip = menu;
        bandeja.Icon = iconeNormal;
        bandeja.Text = "Dito";
        bandeja.Visible = true;
        bandeja.DoubleClick += delegate { Mostrar(); };

        relogio.Interval = 3000;
        relogio.Tick += delegate { Tique(); };
        relogio.Start();
        Estado("Pronto para ouvir.   Ctrl+Alt+G grava · Ctrl+Alt+R abre a última análise");
        Titular("Carregando suas calls…", "");
        Mostrar_();
        Carregar(null);
        Enviar();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);

    static void Por(Control pai, Botao b, string t, int x, int y, int w, int h, EventHandler clique)
    {
        b.Text = t;
        b.SetBounds(x, y, w, h);
        b.Click += clique;
        pai.Controls.Add(b);
    }

    void Caixa(Chave c, string t, int x, int w)
    {
        c.Text = t;
        c.SetBounds(x, 636, w, 28);
        c.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        c.CheckedChanged += delegate { Salvar(); };
        Controls.Add(c);
    }

    void Salvar()
    {
        if (carregando) return;
        File.WriteAllText(config, (detectar.Checked ? "detectar " : "") + (semPerguntar.Checked ? "auto " : "") + (comWindows.Checked ? "iniciar " : "") + (modoAtivo.Checked ? "vivo" : ""));
        using (var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
        {
            if (comWindows.Checked) run.SetValue("Dito", "\"" + Application.ExecutablePath + "\" --bandeja");
            else run.DeleteValue("Dito", false);
            run.DeleteValue("Escriba", false); // nome antigo do app: sem isto o Windows abriria os dois
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int sim = 1;
        DwmSetWindowAttribute(Handle, 20, ref sim, 4); // barra de título escura
        int cor = ColorTranslator.ToWin32(Tema.Painel);
        DwmSetWindowAttribute(Handle, 35, ref cor, 4); // e da cor do cabeçalho (Windows 11)
        SetWindowTheme(lista.Handle, "DarkMode_Explorer", null);
        SetWindowTheme(texto.Handle, "DarkMode_Explorer", null);
        RegisterHotKey(Handle, 1, 0x4003, (uint)Keys.G); // Ctrl+Alt, sem repetir ao segurar
        RegisterHotKey(Handle, 2, 0x4003, (uint)Keys.R);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312) { if ((int)m.WParam == 1) Alternar(); else { Mostrar(); aba = 0; selecionada = null; Carregar(null); } }
        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (ouvindoPergunta) FecharMicrofone(); // janela fechada não fica ouvindo
        if (!sair && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
        if (Gravador.Gravando) Gravador.Parar(); // fica no disco e é enviada na próxima abertura
        bandeja.Visible = false;
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { base.OnFormClosed(e); Application.ExitThread(); }

    void Mostrar() { Show(); WindowState = FormWindowState.Normal; Activate(); }
    void Estado(string s) { status.Text = s; }
    void Avisar(string s) { Estado(s); bandeja.ShowBalloonTip(5000, "Dito", s, ToolTipIcon.None); }

    // ---------- gravação ----------

    void Alternar()
    {
        if (!Gravador.Gravando) { autoIniciada = false; Comecar("manual"); return; }
        Gravador.Parar();
        if (sessao != null) { sessao.Parar(); sessao = null; }
        btGravar.Text = "●  Gravar call";
        btGravar.Cor = Tema.Roxo;
        btGravar.Invalidate();
        Icon = bandeja.Icon = iconeNormal;
        Cabecalho();
        recusada = true; // não repergunta sobre a mesma call
        Avisar("Gravação encerrada. Transcrevendo…");
        Enviar();
    }

    void Comecar(string origem)
    {
        Gravador.Iniciar(origem);
        try { sessao = new AoVivo(Gravador.Id, Gravador.Base, modoAtivo.Checked, AoEvento); }
        catch (Exception e) { Avisar("Sem sessão ao vivo (a gravação continua): " + e.Message); }
        inicio = DateTime.Now;
        vistos.Clear();
        if (feed.Count > 0) Anotar(new Item { Titulo = "NOVA GRAVAÇÃO", Hora = inicio.ToString("HH:mm"), Corpo = "", Cor = Tema.TintaFraca }, feed);
        aba = 3;
        Mostrar_();
        avisouErro = avisouMudo = false;
        semCallDesde = DateTime.MinValue;
        btGravar.Text = "■  Parar gravação";
        btGravar.Cor = Tema.Vermelho;
        btGravar.Invalidate();
        Icon = bandeja.Icon = iconeGravando;
        Avisar("Ouvindo a call.");
    }

    void Tique()
    {
        if (Gravador.Gravando)
        {
            paradas = Gravador.Parado ? paradas + 1 : 0;
            if (paradas >= 2) { Reabrir(); return; }
            Cabecalho();
            // a janela costuma estar escondida: problema de áudio precisa de balão
            if (Gravador.Erro != null && !avisouErro) { avisouErro = true; Avisar("Problema no áudio: " + Gravador.Erro); }
            // o som dos outros também pode sumir no meio (ex.: o Zoom trocou de saída): sem aviso, o trecho se perde calado
            int mudo = Gravador.SegundosMudo;
            if (mudo < 5) avisouMudo = false;
            if (!avisouMudo && mudo > (Gravador.SistemaMudo ? 90 : 180))
            {
                avisouMudo = true;
                Avisar((Gravador.SistemaMudo ? "Nenhum som da call até agora." : "Faz 3 minutos que não ouço os outros.")
                    + " Confira se a saída de áudio do Zoom/Meet é a padrão do Windows.");
            }
            Estado("● Ouvindo há " + (DateTime.Now - inicio).ToString(@"hh\:mm\:ss") + (Gravador.Erro != null ? "  — problema no áudio: " + Gravador.Erro : ""));
            if (!autoIniciada) return;
            if (Detector.CallAtiva(true) != null) semCallDesde = DateTime.MinValue;
            else if (semCallDesde == DateTime.MinValue) semCallDesde = DateTime.Now;
            else if ((DateTime.Now - semCallDesde).TotalSeconds > 30) Alternar();
            return;
        }
        if (++ticks % 10 == 0)
        {
            if (falta != null) Resumir(falta);
            if (DateTime.Now >= tentarEnvio && Directory.Exists(Gravador.Pasta) && Directory.GetFiles(Gravador.Pasta, "*.origem").Length > 0) Enviar();
        }
        if (!detectar.Checked || perguntando) return;
        var app = Detector.CallAtiva(recusada);
        if (app == null) { recusada = false; return; }
        if (recusada) return;
        if (!semPerguntar.Checked)
        {
            perguntando = true;
            DialogResult r;
            using (var frente = new Form { TopMost = true }) // a janela principal fica escondida: sem dono no topo a pergunta some atrás da call
                r = MessageBox.Show(frente, "Detectei uma call no " + app + ". Ouvir e analisar?", "Dito",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            perguntando = false;
            if (r != DialogResult.Yes) { recusada = true; return; }
        }
        autoIniciada = true;
        if (!Gravador.Gravando) Comecar(app);
    }

    // O áudio travou dentro do processo: só um processo novo resolve. O que já foi gravado está no disco e é enviado por ele.
    void Reabrir()
    {
        bandeja.Visible = false;
        System.Diagnostics.Process.Start(Application.ExecutablePath, "--continuar");
        System.Diagnostics.Process.GetCurrentProcess().Kill();
    }

    public void Continuar()
    {
        var app = Detector.CallAtiva(true);
        autoIniciada = app != null;
        Comecar(app ?? "manual");
        Avisar("O áudio travou e o Dito reabriu sozinho. Já voltei a gravar.");
    }

    // ---------- ao vivo ----------

    void Anotar(string titulo, string corpo, Color cor, List<Item> onde) { Anotar(new Item { Titulo = titulo, Hora = DateTime.Now.ToString("HH:mm"), Corpo = corpo, Cor = cor }, onde); }

    void Anotar(Item item, List<Item> onde)
    {
        onde.Add(item);
        if (aba != (onde == chat ? 4 : 3)) return;
        if (onde.Count == 1) { Mostrar_(); return; } // tira o texto de instrução
        // quem rolou para cima para reler não é puxado de volta
        bool noFim = texto.GetPositionFromCharIndex(texto.TextLength).Y <= texto.ClientSize.Height + texto.Font.Height * 2;
        var lugar = new Point();
        SendMessage(texto.Handle, 0x4DD, IntPtr.Zero, ref lugar);
        SendMessage(texto.Handle, 0x0B, IntPtr.Zero, null); // sem redesenhar enquanto acrescenta
        EscreverItem(item);
        texto.SelectionStart = texto.TextLength;
        texto.SelectedRtf = Documento();
        if (noFim) { texto.SelectionStart = texto.TextLength; texto.ScrollToCaret(); }
        else SendMessage(texto.Handle, 0x4DE, IntPtr.Zero, ref lugar);
        SendMessage(texto.Handle, 0x0B, (IntPtr)1, null);
        texto.Invalidate();
    }

    void EscreverItem(Item item)
    {
        Escrever(item.Titulo, item.Cor, 10.5f, FontStyle.Bold);
        Escrever("   " + item.Hora + "\n", Tema.TintaFraca, 8.5f, FontStyle.Regular);
        Escrever(item.Corpo + "\n\n", Tema.Tinta, 10.5f, FontStyle.Regular);
    }

    // Um bloco transcrito (4 a 7 s). Se duas pessoas falaram no mesmo bloco, aparecem os dois nomes.
    void Fala(Dictionary<string, object> d)
    {
        var corpo = d["texto"].ToString();
        if (corpo.Length == 0) return;
        double t = d.ContainsKey("t") ? Convert.ToDouble(d["t"]) : (DateTime.Now - inicio).TotalSeconds;
        double fim = t + (d.ContainsKey("dur") ? Convert.ToDouble(d["dur"]) : AoVivo.Bloco / 32000.0);
        var quem = "Você";
        if (d["canal"].ToString() != "mic")
        {
            quem = Tela.QuemFalou(Tela.Entre(Gravador.Base + ".tela", t - 1, fim + 1));
            // a leitura da tela às vezes demora mais que um bloco: usa quem aparecia falando logo antes ou depois
            if (quem == "Outros") quem = Tela.QuemFalou(Tela.Entre(Gravador.Base + ".tela", t - 12, fim + 12), 1);
        }
        if (quem != "Você" && quem != "Outros" && !vistos.Contains(quem)) vistos.Add(quem);
        Anotar(new Item { Titulo = quem, Hora = inicio.AddSeconds(t).ToString("HH:mm:ss"), Corpo = corpo,
            Cor = quem == "Outros" ? Tema.TintaFraca : Tema.Voz("Pessoa " + (vistos.IndexOf(quem) + 1)) }, feed);
    }

    void Titular(string t, string s) { tituloCall = t; subCall = s; Cabecalho(); }

    void Cabecalho()
    {
        if (aba == 4) { titulo.Text = "Pergunte ao Dito"; sub.Text = "Ele consulta todas as conversas guardadas, e também a que estiver acontecendo"; return; }
        if (aba != 3 || !Gravador.Gravando) { titulo.Text = tituloCall; sub.Text = subCall; return; }
        titulo.Text = "Call em andamento";
        double agora = (DateTime.Now - inicio).TotalSeconds;
        var gente = new List<string>();
        string falando = null;
        foreach (var l in Tela.Entre(Gravador.Base + ".tela", agora - 60, agora + 5))
        {
            foreach (var n in l.Nomes) if (!gente.Contains(n)) gente.Add(n);
            falando = l.Falando;
        }
        sub.Text = gente.Count == 0 ? "Ninguém identificado na janela da call ainda"
            : "Na call: Você, " + string.Join(", ", gente.ToArray()) + (string.IsNullOrEmpty(falando) ? "" : "  ·  falando: " + falando);
    }

    void Ir(int n) { Mostrar(); aba = n; Mostrar_(); }

    // chega de outra thread
    void AoEvento(Dictionary<string, object> d)
    {
        try
        {
            BeginInvoke((Action)delegate
            {
                var tipo = d["tipo"].ToString();
                if (tipo == "sugestao")
                {
                    var fontes = new List<string>();
                    foreach (var f in (IEnumerable)d["fontes"]) fontes.Add(f.ToString());
                    var corpo = d["texto"] + "\n\nDe: " + string.Join("\nDe: ", fontes.ToArray());
                    Anotar("JÁ FALARAM SOBRE ISSO", corpo, Tema.Destaque, feed);
                    Aviso.Mostrar("Dito · do seu histórico", corpo, delegate { Ir(3); });
                }
                else if (tipo == "bloco") Fala(d);
                else if (tipo == "pergunta" || tipo == "erro")
                {
                    if (avulsa != null) { avulsa.Parar(); avulsa = null; }
                    if (tipo == "pergunta") Perguntar(d["texto"].ToString(), true);
                    else Avisar(d["texto"].ToString());
                }
            });
        }
        catch (InvalidOperationException) { }
    }

    // Um clique abre o microfone; outro, ou Enviar, manda a pergunta.
    void Voz()
    {
        if (!ouvindoPergunta)
        {
            Gravador.ComecarPergunta();
            ouvindoPergunta = true;
            ouvindoDesde = DateTime.Now;
            btVoz.ForeColor = Color.White;
            btVoz.AccessibleName = "Enviar a pergunta por voz";
            pergunta.Visible = false;
            ouvindo.Visible = true;
            Pulsar();
            pulso.Start();
            return;
        }
        var pcm = FecharMicrofone();
        if (pcm == null || pcm.Length < 16000) { Estado("Não deu tempo de ouvir. Clique no microfone, fale e clique em Enviar."); return; }
        if (pcm.Length > 16000 * 2 * 120) Array.Resize(ref pcm, 16000 * 2 * 120);
        try
        {
            var alvo = sessao;
            if (alvo == null) alvo = avulsa = new AoVivo(DateTime.Now.ToString("yyyyMMdd-HHmmss"), null, false, AoEvento);
            if (!alvo.Perguntar(pcm)) Avisar("Não consegui enviar a pergunta.");
            else Estado("Entendendo sua pergunta…");
        }
        catch (Exception e) { Avisar("Não consegui enviar a pergunta: " + e.Message); }
    }

    byte[] FecharMicrofone()
    {
        pulso.Stop();
        ouvindoPergunta = false;
        btVoz.Cor = Tema.Lilas;
        btVoz.ForeColor = Tema.Destaque;
        btVoz.AccessibleName = "Perguntar por voz";
        ouvindo.Visible = false;
        pergunta.Visible = true;
        return Gravador.TerminarPergunta();
    }

    void Pulsar()
    {
        int s = (int)(DateTime.Now - ouvindoDesde).TotalSeconds;
        if (s >= 120) { Voz(); return; } // esquecido aberto, a sua voz ficaria fora da gravação da call
        ouvindo.Text = "Ouvindo  " + s / 60 + ":" + (s % 60).ToString("00") + "   ·   fale e clique em Enviar  (Esc cancela)";
        btVoz.Cor = Suave.Ligado && btVoz.Cor == Tema.Vermelho ? Tema.Alerta : Tema.Vermelho;
    }

    protected override bool ProcessCmdKey(ref Message m, Keys tecla)
    {
        if (tecla != Keys.Escape || !ouvindoPergunta) return base.ProcessCmdKey(ref m, tecla);
        FecharMicrofone();
        Estado("Pergunta por voz cancelada.");
        return true;
    }

    // ---------- servidor ----------

    void EmSegundoPlano(Func<string> trabalho, Action<string> pronto, Action<string> falhou)
    {
        if (!IsHandleCreated) CreateHandle();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string r = null, erro = null;
            try { r = trabalho(); }
            catch (Exception e) { erro = e.Message; }
            try
            {
                BeginInvoke((Action)delegate
                {
                    try
                    {
                        if (erro == null) pronto(r);
                        else if (falhou != null) falhou(erro);
                        else Avisar("Falha ao falar com o servidor: " + erro);
                    }
                    catch (Exception e) { Avisar("Resposta inesperada do servidor: " + e.Message); }
                });
            }
            catch (InvalidOperationException) { }
        });
    }

    void Enviar()
    {
        if (enviando) return;
        enviando = true;
        List<string> ids = null;
        EmSegundoPlano(delegate { ids = Gravador.EnviarPendentes(); return ""; }, delegate
        {
            enviando = false;
            if (ids.Count == 0) return;
            Estado("Transcrição guardada.");
            Carregar(ids[ids.Count - 1]);
        }, delegate(string erro)
        {
            enviando = false;
            tentarEnvio = DateTime.Now.AddMinutes(5);
            Avisar("A transcrição falhou; o áudio continua salvo no PC e tento de novo em 5 minutos. " + erro);
        });
    }

    // A transcrição já está guardada no servidor; o resumo é feito pelo Claude deste PC e guardado lá.
    void Resumir(string cid)
    {
        if (resumindo || DateTime.Now < tentarResumo) return;
        resumindo = true;
        Estado("Transcrição guardada. Fazendo o resumo neste PC…");
        EmSegundoPlano(delegate { return Servidor.Conversar("resumir " + cid); }, delegate(string s)
        {
            resumindo = resumoFalhou = false;
            if (s == "pronta") Avisar("Análise pronta. Ctrl+Alt+R para abrir.");
            Carregar(null); // acha a próxima sem resumo, ou esta mesma se um nome mudou no meio
        }, delegate(string erro)
        {
            resumindo = false;
            tentarResumo = DateTime.Now.AddMinutes(10);
            var m = "A transcrição está guardada, mas o resumo não saiu. Tento de novo em 10 minutos. " + erro;
            if (resumoFalhou) Estado(m); else Avisar(m); // o balão só na primeira vez
            resumoFalhou = true;
        });
    }

    static object Json(string s) { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(s); }
    static string S(object d, string chave)
    {
        object v;
        return ((Dictionary<string, object>)d).TryGetValue(chave, out v) && v != null ? v.ToString() : "";
    }
    static IEnumerable L(object d, string chave) { return (IEnumerable)((Dictionary<string, object>)d)[chave]; }

    static string Quando(string id)
    {
        return id.Substring(6, 2) + "/" + id.Substring(4, 2) + " às " + id.Substring(9, 2) + ":" + id.Substring(11, 2);
    }

    void Carregar(string escolher)
    {
        EmSegundoPlano(delegate { return Servidor.Rodar("dados", null); }, delegate(string json)
        {
            var alvo = escolher ?? selecionada;
            var calls = (object[])Json(json);
            carregando = true;
            int topo = lista.TopIndex;
            lista.BeginUpdate();
            lista.Items.Clear();
            lista.Items.AddRange(calls);
            for (int i = 0; i < lista.Items.Count; i++)
                if (S(lista.Items[i], "id") == alvo) lista.SelectedIndex = i;
            if (lista.SelectedIndex < 0 && lista.Items.Count > 0) lista.SelectedIndex = 0;
            if (alvo == selecionada && topo > 0) lista.TopIndex = topo;
            lista.EndUpdate();
            falta = null;
            foreach (var c in lista.Items) if (S(c, "status") == "falta resumo") falta = S(c, "id");
            if (falta != null) Resumir(falta);
            carregando = false;
            if (lista.Items.Count == 0) Titular("Nenhuma call ainda", "Entre numa call e aperte Gravar.");
            else Abrir();
        }, delegate(string erro) { Titular("Sem conexão com o servidor", erro); Avisar("Falha ao falar com o servidor: " + erro); });
    }

    void Abrir()
    {
        if (lista.SelectedItem == null) return;
        var id = S(lista.SelectedItem, "id");
        string guardada;
        if (id != selecionada)
        {
            selecionada = id;
            if (vistas.TryGetValue(id, out guardada)) Exibir(id, guardada);
            else { call = null; Titular("Abrindo…", ""); Mostrar_(); }
        }
        EmSegundoPlano(delegate { return Baixar(id); }, delegate(string json)
        {
            bool igual = vistas.TryGetValue(id, out guardada) && guardada == json;
            vistas[id] = json;
            if (id == selecionada && (call == null || !igual)) Exibir(id, json); // nada mudou: não mexe na tela nem na rolagem
            Adiantar();
        }, null);
    }

    // Só devolve o que dá para abrir: resposta quebrada vira erro aqui e não fica guardada.
    static string Baixar(string id)
    {
        var json = Servidor.Rodar("dados " + id, null);
        S(Json(json), "id");
        return json;
    }

    // Baixa as 10 mais recentes, uma por vez, para abrirem na hora.
    void Adiantar()
    {
        if (adiantando || Gravador.Gravando) return;
        for (int i = 0; i < Math.Min(10, lista.Items.Count); i++)
        {
            var id = S(lista.Items[i], "id");
            if (vistas.ContainsKey(id)) continue;
            adiantando = true;
            EmSegundoPlano(delegate { return Baixar(id); },
                delegate(string json) { adiantando = false; vistas[id] = json; Adiantar(); }, delegate { adiantando = false; });
            return;
        }
    }

    void Exibir(string id, string json)
    {
        call = (Dictionary<string, object>)Json(json);
        var st = S(call, "status");
        var nomeCall = S(call, "titulo").Length > 0 ? S(call, "titulo") : "Falta o resumo";
        var gente = new List<string>();
        foreach (var p in L(call, "participantes")) gente.Add(p.ToString());
        Titular(nomeCall, Quando(id) + "  ·  " + S(call, "origem") + (st == "pronta" ? "" : "  ·  " + st) +
                   (gente.Count > 0 ? "  ·  na call: " + string.Join(", ", gente.ToArray()) : ""));
        Mostrar_();
    }

    // ---------- conteúdo ----------

    // O texto é montado inteiro em RTF e entregue de uma vez: trecho a trecho, uma call longa congelava a janela por segundos.
    static readonly StringBuilder rtf = new StringBuilder();
    static readonly List<Color> cores = new List<Color>();

    // recuo: as linhas de baixo alinham com o texto depois do marcador
    public static void Escrever(string t, Color cor, float tamanho, FontStyle estilo, int recuo = 0)
    {
        if (!cores.Contains(cor)) cores.Add(cor);
        rtf.Append(@"{\f").Append(estilo == FontStyle.Bold ? 1 : 0).Append(@"\fs").Append((int)(tamanho * 2)).Append(@"\cf").Append(cores.IndexOf(cor) + 1);
        if (recuo > 0) rtf.Append(@"\li").Append(recuo).Append(@"\fi-").Append(recuo).Append(@"\tx").Append(recuo);
        rtf.Append(' ');
        foreach (char ch in t) // fala de terceiros: nada dela pode virar comando RTF
            if (ch == '\\' || ch == '{' || ch == '}') rtf.Append('\\').Append(ch);
            else if (ch == '\n') rtf.Append(@"\par ");
            else if (ch == '\t') rtf.Append(@"\tab ");
            else if (ch > 126) rtf.Append(@"\u").Append((short)ch).Append('?');
            else if (ch >= ' ') rtf.Append(ch);
        rtf.Append('}');
    }

    public static string Documento()
    {
        var s = new StringBuilder(@"{\rtf1\ansi\uc1\deff0{\fonttbl{\f0\fnil Segoe UI;}{\f1\fnil Segoe UI Semibold;}}{\colortbl ;");
        foreach (var c in cores) s.Append(@"\red").Append(c.R).Append(@"\green").Append(c.G).Append(@"\blue").Append(c.B).Append(';');
        s.Append(@"}\pard\sl276\slmult1 ").Append(rtf).Append('}');
        rtf.Clear();
        return s.ToString();
    }

    void RolarTexto(int y) { var p = new Point(0, y); SendMessage(texto.Handle, 0x4DE, IntPtr.Zero, ref p); }
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, ref Point l);

    string Nome(string rotulo)
    {
        foreach (var f in L(call, "falantes"))
            if (S(f, "rotulo") == rotulo && S(f, "nome").Length > 0) return S(f, "nome");
        return rotulo;
    }

    void Mostrar_()
    {
        for (int i = 0; i < abas.Length; i++) { abas[i].Cor = i == aba ? Tema.Roxo : Tema.Cartao; abas[i].Invalidate(); }
        if (aba == 2 && call != null && montada != call) { MontarPessoas(); montada = call; }
        pessoas.Visible = aba == 2 && call != null;
        texto.Visible = !pessoas.Visible;
        Cabecalho();
        if (aba == 2 && call != null) return;
        if (aba >= 3)
        {
            var itens = aba == 3 ? feed : chat;
            if (itens.Count == 0) Escrever(aba == 4 ? "Pergunte ou peça o que quiser na caixa abaixo. Por exemplo:\n\n- O que ficou para eu fazer esta semana?\n- Resuma tudo que a Ana pediu nas últimas calls\n- Em qual call falamos de preço, e o que ficou decidido?\n- Monte uma mensagem para o time com as decisões da daily de hoje"
                : Gravador.Gravando ? "Ouvindo… as falas aparecem aqui poucos segundos depois de ditas."
                : "Durante a call, as falas aparecem aqui conforme são transcritas.\nAs sugestões do Modo ativo também.", Tema.TintaFraca, 11, FontStyle.Regular);
            foreach (var item in itens) EscreverItem(item);
        }
        else if (call == null)
        {
            if (Gravador.Gravando) Escrever("Esta aba é preenchida quando a call terminar. Para acompanhar agora, abra Ao vivo.", Tema.TintaFraca, 11, FontStyle.Regular);
        }
        else if (aba == 0)
        {
            if (S(call, "status") == "falta resumo") Escrever("A transcrição já está guardada (aba Transcrição). O resumo é feito neste PC e aparece aqui quando terminar.", Tema.TintaFraca, 11, FontStyle.Regular);
            else
            {
                Escrever("RESUMO\n", Tema.Destaque, 9.5f, FontStyle.Bold);
                Escrever(S(call, "resumo") + "\n", Tema.Tinta, 10.5f, FontStyle.Regular);
                foreach (var secao in L(call, "secoes"))
                {
                    Escrever("\n" + S(secao, "titulo").ToUpper() + "\n", Tema.Destaque, 9.5f, FontStyle.Bold);
                    foreach (var linha in L(secao, "linhas")) Escrever("•\t" + linha + "\n", Tema.Tinta, 10.5f, FontStyle.Regular, 240);
                }
            }
        }
        else if (aba == 1)
            foreach (var f in L(call, "falas"))
            {
                var rotulo = S(f, "rotulo");
                Escrever(Nome(rotulo), Tema.Voz(rotulo), 10.5f, FontStyle.Bold);
                Escrever("   " + S(f, "hora") + "\n", Tema.TintaFraca, 8.5f, FontStyle.Regular);
                Escrever(S(f, "texto") + "\n\n", Tema.Tinta, 10.5f, FontStyle.Regular);
            }
        SendMessage(texto.Handle, 0x0B, IntPtr.Zero, null); // troca tudo antes de redesenhar
        float zoom = texto.ZoomFactor;
        texto.Rtf = Documento();
        texto.ZoomFactor = 1; // o Rtf novo desfaz o zoom sem avisar o controle
        texto.ZoomFactor = zoom;
        texto.SelectionStart = aba >= 3 ? texto.TextLength : 0;
        texto.ScrollToCaret();
        SendMessage(texto.Handle, 0x0B, (IntPtr)1, null);
        texto.Invalidate();
    }

    void MontarPessoas()
    {
        pessoas.SuspendLayout();
        pessoas.Controls.Remove(btSalvarNomes);
        while (pessoas.Controls.Count > 0) pessoas.Controls[0].Dispose();
        caixasNome.Clear();
        int alt = 46 * DeviceDpi / 96;
        foreach (var f in L(call, "falantes"))
        {
            var rotulo = S(f, "rotulo");
            int seg = Convert.ToInt32(((Dictionary<string, object>)f)["segundos"]);
            var origem = S(f, "origem") == "tela" ? "nome visto na call" : S(f, "origem") == "conversa" ? "nome dito na conversa" :
                         S(f, "origem") == "manual" ? "nome dado por você" : rotulo == "Você" ? "seu microfone" : "sem nome confirmado";
            pessoas.Controls.Add(new Label { Text = "●  " + rotulo + "\n     " + seg / 60 + " min " + seg % 60 + " s · " + origem, ForeColor = Tema.Voz(rotulo), AutoSize = false, Height = alt, Dock = DockStyle.Top });
            var caixa = new TextBox { Text = rotulo == "Você" ? "(você, pelo seu microfone)" : S(f, "nome"), BackColor = Tema.Campo, ForeColor = Tema.Tinta, BorderStyle = BorderStyle.None, Dock = DockStyle.Top, Enabled = rotulo != "Você", MaxLength = 60, AccessibleName = "Nome de " + rotulo };
            var campo = new Moldura { BackColor = Tema.Campo, Height = alt * 4 / 5, Dock = DockStyle.Top, Padding = new Padding(alt / 4, (alt * 4 / 5 - caixa.PreferredHeight) / 2, alt / 4, 0) };
            campo.Controls.Add(caixa);
            pessoas.Controls.Add(campo);
            if (rotulo != "Você") caixasNome[rotulo] = caixa;
        }
        if (caixasNome.Count > 0)
        {
            btSalvarNomes.Height = 40 * DeviceDpi / 96;
            btSalvarNomes.Width = 280 * DeviceDpi / 96;
            pessoas.Controls.Add(btSalvarNomes);
            pessoas.SetColumnSpan(btSalvarNomes, 2);
        }
        pessoas.ResumeLayout();
    }

    void SalvarNomes()
    {
        var mapa = new Dictionary<string, string>();
        foreach (var par in caixasNome) mapa[par.Key] = par.Value.Text.Trim();
        var json = new JavaScriptSerializer().Serialize(mapa);
        var id = selecionada;
        btSalvarNomes.Enabled = false;
        Estado("Salvando nomes…");
        EmSegundoPlano(delegate { return Servidor.Rodar("renomear " + id, new MemoryStream(Encoding.UTF8.GetBytes(json))); }, delegate
        {
            btSalvarNomes.Enabled = true;
            tentarResumo = DateTime.MinValue;
            Estado("Nomes salvos. Refazendo a análise…");
            Carregar(id);
        }, delegate(string erro) { btSalvarNomes.Enabled = true; Avisar("Não salvou os nomes: " + erro); });
    }

    void Perguntar(string q, bool porVoz)
    {
        if (q.Length == 0 || !porVoz && !btEnviar.Enabled) return;
        var conversa = "";
        foreach (var i in chat.GetRange(Math.Max(0, chat.Count - 16), Math.Min(16, chat.Count))) conversa += i.Titulo + ": " + i.Corpo + "\n";
        Anotar("Você", q, Tema.Voz("Você"), chat);
        if (Visible) { aba = 4; Mostrar_(); }
        Estado("Consultando suas calls…");
        if (!porVoz) { btEnviar.Enabled = false; pergunta.Text = ""; }
        EmSegundoPlano(delegate { return Claude.Conversar(conversa, q); }, delegate(string r)
        {
            btEnviar.Enabled = true;
            Estado("Pronto.");
            Anotar("Dito", r.Replace("\r", ""), Tema.Destaque, chat);
            if (porVoz) Aviso.Mostrar("Dito", r.Replace("\r", ""), delegate { Ir(4); });
        }, delegate(string erro)
        {
            btEnviar.Enabled = true;
            if (!porVoz && pergunta.Text.Length == 0) pergunta.Text = q; // não precisa digitar de novo
            Anotar("Não deu certo", erro, Tema.Alerta, chat);
            Avisar("Não consegui responder: " + erro);
        });
    }

    void DesenharItem(object s, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Bounds.Width <= 0 || e.Bounds.Height <= 0) return;
        using (var tela = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds)) // pinta fora da tela: sem piscar
        {
            var g = tela.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var d = lista.Items[e.Index];
            bool sel = (e.State & DrawItemState.Selected) != 0;
            int k = e.Bounds.Height;
            g.Clear(Tema.Fundo);
            var r = new Rectangle(e.Bounds.X, e.Bounds.Y + 2, e.Bounds.Width - 4, k - 6);
            using (var p = Tema.Redondo(r, 12))
            using (var b = new SolidBrush(sel ? Tema.Papel : e.Index == lista.Sobre ? Tema.Cartao : Tema.Painel)) g.FillPath(b, p);
            var st = S(d, "status");
            using (var b = new SolidBrush(Tema.Mistura(st == "pronta" ? Tema.Verde : st == "erro" ? Tema.Vermelho : Tema.Ambar, Color.Black, sel ? 0.4f : 0)))
                g.FillEllipse(b, r.X + k / 6, r.Y + k / 5, k / 8, k / 8);
            var t = S(d, "titulo").Length > 0 ? S(d, "titulo") : st;
            var modo = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsTranslateTransform;
            TextRenderer.DrawText(g, t, Font, new Rectangle(r.X + k / 2, r.Y + k / 14, r.Width - k / 2 - 8, k * 2 / 5), sel ? Tema.Tinta : Tema.Texto, modo);
            TextRenderer.DrawText(g, Quando(S(d, "id")) + "  ·  " + S(d, "origem"), miuda, new Rectangle(r.X + k / 2, r.Y + k / 2, r.Width - k / 2 - 8, k * 2 / 5), sel ? Tema.TintaFraca : Tema.Fraco, modo);
            tela.Render();
        }
    }
}

static class Programa
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    static int Testar()
    {
        var chrome = new List<string> { @"c:#program files#google#chrome#application#chrome.exe" };
        var falhas = 0;
        if (Detector.Classificar(chrome, false) != null) falhas++;
        if (Detector.Classificar(chrome, true) != "Meet") falhas++;
        if (Detector.Classificar(new List<string> { @"c:#users#x#appdata#roaming#zoom#bin#zoom.exe" }, false) != "Zoom") falhas++;
        if (Detector.Classificar(new List<string> { "c:#dito#dito.exe" }, true) != null) falhas++;
        if (!Detector.EhTituloDeCall("Meet - abc-defg-hij - Google Chrome") || Detector.EhTituloDeCall("Meeting notes - Docs")) falhas++;

        var zoom = Tela.Interpretar(new[] { "Ana Lima(Host), Screen sharing, Computer audio unmuted,Video off,Notes transcription on",
            "Bruno, Computer audio muted,Video off", "Eu Mesmo(Me), Computer audio unmuted,Video off", "Ana Lima(Host), Screen sharing",
            "Caio, Computer audio unmuted,Video off, Active speaker", "Mute my audio (Alt+A)", "Standard Video renders, use arrow key to navigate", "Oi, meu audio ficou ruim" });
        if (string.Join("|", zoom.Nomes.ToArray()) != "Ana Lima|Bruno|Caio") falhas++;
        if (string.Join("|", zoom.Abertos.ToArray()) != "Ana Lima|Caio" || zoom.Falando != "Caio") falhas++;
        var meet = Tela.Interpretar(new[] { "Mais opções para Carla Souza", "Silenciar o microfone de Carla Souza", "Fixar Davi na sua tela",
            "More options for Eu (You)", "Mais opções", "Desativar microfone (ctrl + d)" });
        if (string.Join("|", meet.Nomes.ToArray()) != "Carla Souza|Davi") falhas++;
        if (string.Join("|", meet.Abertos.ToArray()) != "Carla Souza") falhas++;

        // leitura real do Zoom: conteúdo de vídeo, botões e robô de notas não são gente
        zoom = Tela.Interpretar(new[] { "Davi, Computer audio unmuted,Video on", "Video content Davi, Computer audio unmuted, Active speaker",
            "Davi's Fathom Notetaker, Computer audio unmuted,Video off", "participants, no audio connected" });
        if (string.Join("|", zoom.Nomes.ToArray()) != "Davi" || string.Join("|", zoom.Abertos.ToArray()) != "Davi" || zoom.Falando != "Davi") falhas++;
        var arq = Path.GetTempFileName();
        File.WriteAllText(arq, Tela.Linha(1, zoom) + "\n" + Tela.Linha(4, new Leitura { Falando = "Ana" }) + "\n" + Tela.Linha(6, zoom) + "\n" + Tela.Linha(40, new Leitura()) + "\n{\"t\":4");
        if (Tela.QuemFalou(Tela.Entre(arq, 0, 15)) != "Davi e Ana" || Tela.QuemFalou(Tela.Entre(arq, 30, 45)) != "Outros") falhas++;
        File.Delete(arq);

        // o bloco é cortado na pausa (aqui, silêncio só entre 5,0 e 5,3 s)
        var som = new byte[AoVivo.Bloco];
        for (int i = 0; i < som.Length; i += 2) if (i < 160000 || i >= 169600) som[i + 1] = 10;
        int corte = AoVivo.Corte(som, new byte[AoVivo.Bloco]);
        if (corte < 160000 || corte > 169600 || corte % 2 != 0) falhas++;
        // o texto do pedido chega ao Claude com aspas, barras e quebras de linha intactas
        if (Claude.Aspas("a \"b\" c\\") != "\"a \\\"b\\\" c\\\\\"" || Claude.Aspas("x\\\"") != "\"x\\\\\\\"\"") falhas++;
        // fala com barra, chave, acento e emoji chega igual à tela, sem virar comando RTF
        var fala = "ação {b} \\par c:\\x\n\t😀 fim";
        Janela.Escrever(fala, Tema.Tinta, 10.5f, FontStyle.Regular);
        using (var caixa = new Texto { Rtf = Janela.Documento() }) if (caixa.Text != fala) falhas++;
        return falhas;
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--teste") return Testar();
        if (args.Length > 1 && args[0] == "--ler-call") // diagnóstico: o que o Dito enxerga na janela da call (Zoom ou Meet)
        {
            List<string> textos = null;
            var mta = new Thread(delegate() { textos = Tela.Textos(args[1]); }); // UI Automation precisa de thread MTA (a gravação já usa uma)
            mta.SetApartmentState(ApartmentState.MTA);
            mta.Start();
            mta.Join();
            var r = Tela.Interpretar(textos);
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "leitura-da-call.txt"),
                "Entendido: " + Tela.Linha(0, r) + Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, textos.ToArray()));
            return 0;
        }
        if (args.Length > 1 && args[0] == "--testar-aovivo") // <pasta com mic.pcm, sys.pcm e, opcional, pergunta.pcm>
        {
            var log = Path.Combine(args[1], "aovivo.log");
            var respondeu = false;
            var s = new AoVivo(DateTime.Now.ToString("yyyyMMdd-HHmmss"), Path.Combine(args[1], "fala"), true, delegate(Dictionary<string, object> d)
            {
                lock (log) File.AppendAllText(log, new JavaScriptSerializer().Serialize(d) + Environment.NewLine);
                if (d["tipo"].ToString() == "pergunta" || d["tipo"].ToString() == "erro") respondeu = true;
            });
            s.AtrasoMaximo = long.MaxValue;
            var total = new FileInfo(Path.Combine(args[1], "fala.mic.pcm")).Length;
            for (int i = 0; i < 300 && !(s.Enviado + AoVivo.Bloco > total && s.EmDia); i++) Thread.Sleep(1000);
            var q = Path.Combine(args[1], "pergunta.pcm");
            if (File.Exists(q)) { s.Perguntar(File.ReadAllBytes(q)); for (int i = 0; i < 120 && !respondeu; i++) Thread.Sleep(1000); }
            Thread.Sleep(25000); // sugestão ainda em preparo
            s.Parar();
            Thread.Sleep(20000);
            return 0;
        }
        if (args.Length > 1 && args[0] == "--gravar") // teste de captura sem janela
        {
            Gravador.Iniciar("teste");
            Thread.Sleep(int.Parse(args[1]) * 1000);
            var erro = Gravador.Erro;
            var cid = Gravador.Parar();
            var log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "teste.log");
            var niveis = "";
            foreach (var canal in new[] { "mic", "sys" })
            {
                var b = File.ReadAllBytes(Path.Combine(Gravador.Pasta, cid + "." + canal + ".pcm"));
                var pico = 0;
                for (int i = 0; i + 1 < b.Length; i += 2) pico = Math.Max(pico, Math.Abs((int)BitConverter.ToInt16(b, i)));
                niveis += " " + canal + "=" + (b.Length / 32000.0).ToString("0.0") + "s,pico=" + pico;
            }
            try { File.WriteAllText(log, cid + niveis + " erro=" + erro + " enviados=" + string.Join(",", Gravador.EnviarPendentes().ToArray())); return 0; }
            catch (Exception e) { File.WriteAllText(log, cid + " " + e.Message); return 1; }
        }
        bool novo, continuar = args.Length > 0 && args[0] == "--continuar";
        using (var unico = new Mutex(true, "DitoApp", out novo))
        {
            if (!novo && continuar) // espera o processo travado sair
                try { novo = unico.WaitOne(10000); } catch (AbandonedMutexException) { novo = true; }
            if (!novo) { MessageBox.Show("O Dito já está aberto (ícone perto do relógio).", "Dito"); return 0; }
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            var janela = new Janela();
            if (args.Length == 0 || continuar) janela.Show();
            if (continuar) janela.Continuar();
            Application.Run();
        }
        return 0;
    }
}

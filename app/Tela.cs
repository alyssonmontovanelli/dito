// Lê, pela acessibilidade do Windows (UI Automation), quem aparece na janela da call. Só as janelas do Zoom e do Meet.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;

class Leitura
{
    public List<string> Nomes = new List<string>();   // participantes vistos (sem o próprio usuário)
    public List<string> Abertos = new List<string>(); // com microfone aberto
    public string Falando;                            // quando a call mostra quem está falando
}

static class Tela
{
    // shortcut: os rótulos abaixo (pt/en) seguem a interface atual do Zoom/Meet; se mudarem, ajustar com --ler-call
    static readonly Regex FalandoRx = new Regex(@"^(?:Talking|Falando|Speaking):\s*(.+?)\s*;?$", RegexOptions.IgnoreCase);
    // item da lista do Zoom: "Nome(Host), Screen sharing, Computer audio unmuted,Video off, Active speaker"
    // exige o estado do áudio por extenso: mensagem de chat que cite "audio" não vira participante
    static readonly Regex ZoomRx = new Regex(@"^([^,]+?)(?:\s*\(([^)]*)\))?,(?:.*?,)?\s*((?:(?:computer|telephone|phone) audio (?:un)?muted|no audio connected|áudio d[oe] (?:computador|telefone)|sem áudio).*)$", RegexOptions.IgnoreCase);
    static readonly Regex MeetRx = new Regex(@"^(?:Mais opções para|More options for|Fixar|Pin) (.+?)(?: na sua tela(?: principal)?| na tela principal| to your main screen| to the screen)?$", RegexOptions.IgnoreCase);
    static readonly Regex MeetMudoRx = new Regex(@"^(?:Silenciar o microfone de (.+)|Mute (.+?)(?:'s|’s) microphone)$", RegexOptions.IgnoreCase);

    public static Leitura Interpretar(IEnumerable<string> textos)
    {
        var r = new Leitura();
        foreach (var bruto in textos)
        {
            var t = (bruto ?? "").Trim();
            if (t.Length == 0 || t.Length > 160) continue;
            Match m;
            if ((m = FalandoRx.Match(t)).Success) { var quem = Limpar(m.Groups[1].Value); if (quem.Length > 0) { r.Falando = quem; Somar(r.Nomes, quem); } }
            else if ((m = ZoomRx.Match(t)).Success)
            {
                if (Regex.IsMatch(m.Groups[2].Value, @"\b(me|eu)\b", RegexOptions.IgnoreCase)) continue;
                var nome = Limpar(m.Groups[1].Value);
                if (nome.Length == 0) continue;
                Somar(r.Nomes, nome);
                var resto = m.Groups[3].Value;
                if (!Regex.IsMatch(resto, "(\\bmuted|audio desativado|áudio desativado|sem som|no audio|sem áudio)", RegexOptions.IgnoreCase)) Somar(r.Abertos, nome);
                if (Regex.IsMatch(resto, "(active speaker|orador ativo|falante ativo)", RegexOptions.IgnoreCase)) r.Falando = nome;
            }
            else if ((m = MeetMudoRx.Match(t)).Success)
            {
                var nome = Limpar(m.Groups[1].Value + m.Groups[2].Value);
                Somar(r.Nomes, nome);
                Somar(r.Abertos, nome); // o Meet só oferece "silenciar" para quem está com o microfone aberto
            }
            else if ((m = MeetRx.Match(t)).Success) Somar(r.Nomes, Limpar(m.Groups[1].Value));
        }
        return r;
    }

    static string Limpar(string nome)
    {
        if (Regex.IsMatch(nome, @"\((você|you|eu|me)\)", RegexOptions.IgnoreCase)) return "";
        nome = Regex.Replace(nome, @"^video content |\s*\([^)]*\)\s*$", "", RegexOptions.IgnoreCase).Trim();
        return Regex.IsMatch(nome, @"^(participants|participantes|chat|bate-papo)$|note ?taker", RegexOptions.IgnoreCase) ? "" : nome;
    }

    // Leituras do arquivo .tela entre dois instantes da gravação (em segundos). Compartilha o arquivo com quem grava.
    public static List<Leitura> Entre(string arquivo, double de, double ate)
    {
        var r = new List<Leitura>();
        if (!File.Exists(arquivo)) return r;
        var s = new System.Web.Script.Serialization.JavaScriptSerializer();
        using (var f = new StreamReader(new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)))
            for (string linha; (linha = f.ReadLine()) != null;)
            {
                Dictionary<string, object> d;
                try { d = (Dictionary<string, object>)s.DeserializeObject(linha); }
                catch (ArgumentException) { continue; } // linha ainda sendo escrita
                double t = Convert.ToDouble(d["t"]);
                if (t < de || t > ate) continue;
                var l = new Leitura { Falando = (string)d["falando"] };
                foreach (var n in (object[])d["nomes"]) l.Nomes.Add((string)n);
                foreach (var n in (object[])d["abertos"]) l.Abertos.Add((string)n);
                r.Add(l);
            }
        return r;
    }

    // Quem a call mostrou falando no trecho, do mais visto ao menos; no máximo 2. Sem pista, "Outros".
    public static string QuemFalou(List<Leitura> leituras, int maximo = 2)
    {
        var votos = new Dictionary<string, int>();
        foreach (var l in leituras)
        {
            var quem = !string.IsNullOrEmpty(l.Falando) ? l.Falando : l.Abertos.Count == 1 ? l.Abertos[0] : null;
            if (quem != null) votos[quem] = (votos.ContainsKey(quem) ? votos[quem] : 0) + 1;
        }
        var nomes = votos.OrderByDescending(v => v.Value).Take(maximo).Select(v => v.Key).ToArray();
        return nomes.Length == 0 ? "Outros" : string.Join(" e ", nomes);
    }

    static void Somar(List<string> lista, string nome)
    {
        if (!string.IsNullOrEmpty(nome) && !lista.Contains(nome)) lista.Add(nome);
    }

    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr pai, EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr h, uint id, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object obj);

    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("oleacc.dll")] static extern int AccessibleChildren(Accessibility.IAccessible pai, int inicio, int n, [Out] object[] filhos, out int obtidos);

    // Navegador: só o conteúdo da aba ativa (a área da página; nada de abas, favoritos ou barra de endereço).
    // Lido por MSAA, a interface nativa do Chrome/Edge; pedir o nome é o que faz o navegador montar a árvore.
    static void TextosDaPagina(IntPtr janela, List<string> textos)
    {
        EnumChildWindows(janela, delegate(IntPtr h, IntPtr l)
        {
            var classe = new StringBuilder(100);
            GetClassName(h, classe, classe.Capacity);
            if (classe.ToString() != "Chrome_RenderWidgetHostHWND") return true;
            // avisos que leitores de tela mandam (UIA e MSAA); é com eles que o Chrome liga a árvore da página
            SendMessage(h, 0x3D, IntPtr.Zero, new IntPtr(-25));
            SendMessage(h, 0x3D, IntPtr.Zero, new IntPtr(1));
            var iid = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71"); // IAccessible
            object o;
            if (AccessibleObjectFromWindow(h, 0xFFFFFFFC, ref iid, out o) == 0 && o != null)
            {
                int antes = textos.Count, restam = 6000;
                for (int i = 0; i < 6 && textos.Count - antes < 2; i++) // a árvore aparece um instante depois do primeiro pedido
                {
                    if (i > 0) System.Threading.Thread.Sleep(500);
                    textos.RemoveRange(antes, textos.Count - antes);
                    restam = 6000;
                    Descer((Accessibility.IAccessible)o, textos, 0, ref restam);
                }
            }
            return true;
        }, IntPtr.Zero);
    }

    static void Descer(Accessibility.IAccessible no, List<string> textos, int nivel, ref int restam)
    {
        if (nivel > 60 || --restam < 0) return;
        try
        {
            Nomear(no, 0, textos);
            int n = no.accChildCount, obtidos;
            if (n <= 0) return;
            var filhos = new object[Math.Min(n, 1000)];
            if (AccessibleChildren(no, 0, filhos.Length, filhos, out obtidos) != 0 && obtidos == 0) return;
            for (int i = 0; i < obtidos; i++)
            {
                var filho = filhos[i] as Accessibility.IAccessible;
                if (filho != null) Descer(filho, textos, nivel + 1, ref restam);
                else if (filhos[i] is int) Nomear(no, (int)filhos[i], textos);
            }
        }
        catch (Exception) { } // nó que sumiu no meio da leitura
    }

    static void Nomear(Accessibility.IAccessible no, int filho, List<string> textos)
    {
        try
        {
            var nome = no.get_accName(filho);
            if (!string.IsNullOrEmpty(nome)) textos.Add(nome);
        }
        catch (Exception) { }
    }

    public static List<string> Textos(string app)
    {
        var textos = new List<string>();
        var processos = new List<int>();
        foreach (var n in app == "Zoom" ? new[] { "Zoom" } : new[] { "chrome", "msedge", "brave", "opera" })
            foreach (var p in Process.GetProcessesByName(n)) processos.Add(p.Id);
        var cache = new CacheRequest();
        cache.Add(AutomationElement.NameProperty);
        foreach (AutomationElement janela in AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition))
        {
            try
            {
                if (!processos.Contains(janela.Current.ProcessId)) continue;
                if (app != "Zoom")
                {
                    if (Detector.EhTituloDeCall(janela.Current.Name)) TextosDaPagina(new IntPtr(janela.Current.NativeWindowHandle), textos);
                    continue;
                }
                using (cache.Activate())
                    foreach (AutomationElement e in janela.FindAll(TreeScope.Descendants, Condition.TrueCondition))
                    {
                        var nome = e.Cached.Name;
                        if (!string.IsNullOrEmpty(nome)) textos.Add(nome);
                    }
            }
            catch (ElementNotAvailableException) { } // a janela fechou no meio da leitura
        }
        return textos;
    }

    // Uma linha do arquivo .tela: o que se via t segundos depois do início da gravação.
    public static string Linha(double t, Leitura r)
    {
        var s = new System.Web.Script.Serialization.JavaScriptSerializer();
        var d = new Dictionary<string, object>();
        d["t"] = Math.Round(t, 1);
        d["nomes"] = r.Nomes;
        d["abertos"] = r.Abertos;
        d["falando"] = r.Falando;
        return s.Serialize(d);
    }
}

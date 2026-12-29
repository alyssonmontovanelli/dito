// Sessão ao vivo: acompanha os arquivos que estão sendo gravados e manda blocos de áudio ao servidor por SSH.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

class AoVivo
{
    public const int Bloco = 16000 * 2 * 7, Minimo = 16000 * 2 * 4; // cada bloco tem de 4 a 7 s, cortado numa pausa
    readonly string id, baseArquivos;
    readonly Action<Dictionary<string, object>> evento;
    readonly object trava = new object();
    Process ssh;
    Thread thread;
    volatile bool parar, ativo;
    int pendentes, perguntas; // blocos e perguntas por voz ainda sem transcrição
    long enviado;
    ConcurrentQueue<double[]> inicios = new ConcurrentQueue<double[]>(); // {início, duração}; o servidor responde os blocos na ordem em que foram
    public long AtrasoMaximo = Bloco * 6; // passou disso, pula para o que está sendo dito agora

    public AoVivo(string id, string baseArquivos, bool ativo, Action<Dictionary<string, object>> evento)
    {
        this.id = id;
        this.baseArquivos = baseArquivos; // null = sessão só para uma pergunta fora de call
        this.ativo = ativo;
        this.evento = evento;
        Conectar();
        if (baseArquivos != null)
        {
            thread = new Thread(Acompanhar);
            thread.IsBackground = true;
            thread.Start();
        }
    }

    public bool Ativo
    {
        set
        {
            ativo = value;
            Mandar("ativo", null, value ? "1" : "0");
        }
    }

    public bool EmDia { get { return pendentes == 0; } }
    public long Enviado { get { return enviado; } }

    void Conectar()
    {
        var p = Process.Start(Servidor.Ssh("aovivo " + id));
        p.OutputDataReceived += delegate(object s, DataReceivedEventArgs a)
        {
            if (a.Data == null) return;
            try
            {
                var d = (Dictionary<string, object>)Servidor.Json().DeserializeObject(a.Data);
                var tipo = d["tipo"].ToString();
                if (tipo == "claude") // em outra thread: as falas continuam chegando enquanto o Claude pensa
                {
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        var r = Encoding.UTF8.GetBytes(Claude.Responder(d));
                        if (ssh == p) Mandar("claude", r); // se a conexão caiu, quem pediu já não existe
                    });
                    return;
                }
                if (tipo == "pergunta" || tipo == "erro") Interlocked.Decrement(ref perguntas);
                if (tipo == "bloco")
                {
                    Interlocked.Decrement(ref pendentes);
                    double[] t;
                    if (inicios.TryDequeue(out t)) { d["t"] = t[0]; d["dur"] = t[1]; }
                }
                evento(d);
            }
            catch (Exception) { } // linha que não é evento
        };
        p.ErrorDataReceived += delegate { };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        lock (trava) ssh = p;
        pendentes = perguntas = 0;
        inicios = new ConcurrentQueue<double[]>();
        Mandar("ativo", null, ativo ? "1" : "0");
    }

    // Quadro "canal n\n" + dados. Para "ativo", o n é o próprio valor.
    bool Mandar(string canal, byte[] dados, string valor = null)
    {
        lock (trava)
        {
            try
            {
                var cab = Encoding.ASCII.GetBytes(canal + " " + (valor ?? dados.Length.ToString()) + "\n");
                var s = ssh.StandardInput.BaseStream;
                s.Write(cab, 0, cab.Length);
                if (dados != null) s.Write(dados, 0, dados.Length);
                s.Flush();
                return true;
            }
            catch (Exception) { return false; }
        }
    }

    public bool Perguntar(byte[] pcm)
    {
        Interlocked.Increment(ref perguntas);
        if (Mandar("pergunta", pcm)) return true;
        Interlocked.Decrement(ref perguntas);
        return false;
    }

    static long Tamanho(string arquivo) { var f = new FileInfo(arquivo); return f.Exists ? f.Length : 0; }

    static byte[] Ler(string arquivo, long inicio, int n)
    {
        var b = new byte[n];
        if (!File.Exists(arquivo)) return b;
        using (var f = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            f.Position = Math.Min(inicio, f.Length);
            int lidos = 0, k;
            while (lidos < n && (k = f.Read(b, lidos, n - lidos)) > 0) lidos += k;
        }
        return b;
    }

    public static bool TemSom(byte[] b)
    {
        for (int i = 0; i + 1 < b.Length; i += 2)
            if (Math.Abs((int)BitConverter.ToInt16(b, i)) > 300) return true;
        return false;
    }

    // Ponto mais quieto entre o mínimo e o fim do bloco, para não cortar uma palavra ao meio.
    public static int Corte(byte[] mic, byte[] sis)
    {
        const int janela = 3200; // 0,1 s
        int melhor = mic.Length;
        long menor = long.MaxValue;
        for (int p = Minimo; p + janela <= mic.Length; p += janela)
        {
            long soma = 0;
            for (int i = p; i < p + janela; i += 2) soma += Math.Abs((int)BitConverter.ToInt16(mic, i)) + Math.Abs((int)BitConverter.ToInt16(sis, i));
            if (soma < menor) { menor = soma; melhor = p + janela / 2; }
        }
        return melhor;
    }

    // Soma a saída de comunicações (headset) ao som do sistema.
    public static void Somar(byte[] destino, byte[] outro)
    {
        for (int i = 0; i + 1 < destino.Length; i += 2)
        {
            int s = BitConverter.ToInt16(destino, i) + BitConverter.ToInt16(outro, i);
            s = Math.Max(short.MinValue, Math.Min(short.MaxValue, s));
            destino[i] = (byte)s;
            destino[i + 1] = (byte)(s >> 8);
        }
    }

    void MandarBloco(string canal, byte[] dados, double t)
    {
        inicios.Enqueue(new[] { t, dados.Length / 32000.0 }); // antes de mandar: a resposta chega em outra thread
        Interlocked.Increment(ref pendentes);
        if (!Mandar(canal, dados)) Interlocked.Decrement(ref pendentes); // conexão caiu: Conectar zera a fila
    }

    void Acompanhar()
    {
        string mic = baseArquivos + ".mic.pcm", sis = baseArquivos + ".sys.pcm", com = baseArquivos + ".com.pcm";
        while (!parar)
        {
            try
            {
                Thread.Sleep(500);
                if (ssh.HasExited) { Thread.Sleep(10000); if (!parar) Conectar(); continue; }
                long pronto = Math.Min(Tamanho(mic), Tamanho(sis));
                if (pronto - enviado > AtrasoMaximo) enviado = (pronto - Bloco) / 2 * 2;
                if (pronto - enviado < Bloco || pendentes >= 3) continue;
                var m = Ler(mic, enviado, Bloco);
                var s = Ler(sis, enviado, Bloco);
                Somar(s, Ler(com, enviado, Bloco));
                double t = enviado / 32000.0;
                int n = Corte(m, s);
                Array.Resize(ref m, n);
                Array.Resize(ref s, n);
                enviado += n;
                // silêncio não vai: poupa o servidor
                if (TemSom(m)) MandarBloco("mic", m, t);
                if (TemSom(s)) MandarBloco("sys", s, t);
            }
            catch (Exception) { } // arquivo sumindo no fim da gravação não derruba o app
        }
    }

    // Fecha a entrada (o servidor encerra a sessão) sem travar a interface.
    public void Parar()
    {
        parar = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                if (thread != null) thread.Join(15000);
                // pergunta por voz feita no fim da call: ainda falta o servidor dizer o que foi perguntado
                for (int i = 0; i < 120 && perguntas > 0 && !ssh.HasExited; i++) Thread.Sleep(1000);
                lock (trava) ssh.StandardInput.Close();
                if (!ssh.WaitForExit(150000)) ssh.Kill();
            }
            catch (Exception) { }
        });
    }
}

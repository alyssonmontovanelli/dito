// Captura WASAPI (microfone e áudio do sistema) direto em PCM 16 kHz mono 16-bit.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
class MMDeviceEnumerator { }

[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator
{
    void EnumAudioEndpoints(int fluxo, int estado, out IntPtr lista);
    void GetDefaultAudioEndpoint(int fluxo, int papel, out IMMDevice dispositivo);
}

[Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice
{
    void Activate(ref Guid iid, int contexto, IntPtr parametros, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
    void OpenPropertyStore(int acesso, out IntPtr propriedades);
    void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
}

[Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioClient
{
    void Initialize(int modo, uint flags, long duracao, long periodo, IntPtr formato, IntPtr sessao);
    void GetBufferSize(out uint quadros);
    void GetStreamLatency(out long latencia);
    void GetCurrentPadding(out uint quadros);
    void IsFormatSupported(int modo, IntPtr formato, out IntPtr proximo);
    void GetMixFormat(out IntPtr formato);
    void GetDevicePeriod(out long padrao, out long minimo);
    void Start();
    void Stop();
    void Reset();
    void SetEventHandle(IntPtr evento);
    void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object servico);
}

[Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioCaptureClient
{
    void GetBuffer(out IntPtr dados, out uint quadros, out uint flags, out long posicao, out long qpc);
    void ReleaseBuffer(uint quadros);
    void GetNextPacketSize(out uint quadros);
}

class Captura
{
    const int Taxa = 16000, BytesPorSeg = Taxa * 2;
    readonly bool sistema;
    readonly int papel;               // 0 = padrão do sistema, 2 = padrão de comunicações
    public volatile bool OuviuAlgo;
    volatile int ultimoSom = Environment.TickCount;
    public int SegundosMudo { get { return unchecked(Environment.TickCount - ultimoSom) / 1000; } }
    public volatile bool Mudo;        // grava silêncio (durante a pergunta por voz)
    readonly string arquivo;
    readonly Stopwatch relogio;
    volatile bool parar;
    Thread thread;
    long escritos;
    public string Erro;
    volatile string alvoAtual = "";   // dispositivo padrão visto pelo vigia; "" = ainda não sei
    int ultimoPasso = Environment.TickCount;

    // A thread de captura não dá sinal de vida há 15 s (já aconteceu numa call: o Windows não respondeu e a gravação parou calada).
    public bool Parada { get { return unchecked(Environment.TickCount - ultimoPasso) > 15000; } }

    public Captura(bool sistema, int papel, string arquivo, Stopwatch relogio)
    {
        this.sistema = sistema;
        this.papel = papel;
        this.arquivo = arquivo;
        this.relogio = relogio;
    }

    public void Iniciar()
    {
        thread = new Thread(Rodar);
        thread.IsBackground = true;
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        // consultar o dispositivo padrão pode travar: fica numa thread à parte para nunca segurar a gravação
        var vigia = new Thread(delegate()
        {
            while (!parar)
            {
                try { IMMDevice d; alvoAtual = Alvo(out d); } catch (Exception) { }
                Thread.Sleep(2000);
            }
        });
        vigia.IsBackground = true;
        vigia.SetApartmentState(ApartmentState.MTA);
        vigia.Start();
    }

    public void Parar()
    {
        parar = true;
        thread.Join(5000);
    }

    void Rodar()
    {
        // nada pode escapar desta thread: uma exceção solta (disco cheio, arquivo preso) fecharia o app
        try
        {
            using (var saida = new FileStream(arquivo, FileMode.Create, FileAccess.Write, FileShare.Read))
            {
                // Se o fone for trocado ou desconectado, reabre no dispositivo padrão novo.
                while (!parar)
                {
                    ultimoPasso = Environment.TickCount;
                    try { Capturar(saida); }
                    catch (Exception e) { Erro = e.Message; Completar(saida, 0); Thread.Sleep(1000); }
                }
                Completar(saida, 0);
            }
        }
        catch (Exception e) { Erro = "gravação interrompida: " + e.Message; }
    }

    string IdPadrao(int fluxo, int p, out IMMDevice disp)
    {
        var enumerador = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        enumerador.GetDefaultAudioEndpoint(fluxo, p, out disp);
        string id;
        disp.GetId(out id);
        return id;
    }

    // Dispositivo que esta captura deve ouvir agora; null = nada a fazer (comunicações é o mesmo que o padrão).
    string Alvo(out IMMDevice disp)
    {
        var id = IdPadrao(sistema ? 0 : 1, papel, out disp);
        IMMDevice outro;
        if (sistema && papel == 2 && id == IdPadrao(0, 0, out outro)) return null;
        return id;
    }

    // O loopback não entrega pacotes no silêncio: preenche com zeros para os dois canais ficarem alinhados.
    void Completar(Stream saida, double folga)
    {
        long alvo = (long)((relogio.Elapsed.TotalSeconds - folga) * Taxa) * 2;
        var zeros = new byte[BytesPorSeg];
        while (escritos < alvo)
        {
            int n = (int)Math.Min(alvo - escritos, zeros.Length);
            saida.Write(zeros, 0, n);
            escritos += n;
        }
    }

    void Capturar(Stream saida)
    {
        IMMDevice disp = null;
        var alvo = alvoAtual == null ? null : Alvo(out disp);
        if (alvo == null) { Erro = null; Thread.Sleep(1000); Completar(saida, 0.5); return; }
        var iidCliente = typeof(IAudioClient).GUID;
        object o;
        disp.Activate(ref iidCliente, 23, IntPtr.Zero, out o);
        var cliente = (IAudioClient)o;

        IntPtr fmt = Marshal.AllocHGlobal(18);
        Marshal.WriteInt16(fmt, 0, 1);              // PCM
        Marshal.WriteInt16(fmt, 2, 1);              // mono
        Marshal.WriteInt32(fmt, 4, Taxa);
        Marshal.WriteInt32(fmt, 8, BytesPorSeg);
        Marshal.WriteInt16(fmt, 12, 2);
        Marshal.WriteInt16(fmt, 14, 16);
        Marshal.WriteInt16(fmt, 16, 0);
        uint flags = 0x80000000u | 0x08000000u | (sistema ? 0x00020000u : 0); // converte formato | loopback
        try { cliente.Initialize(0, flags, 20000000, 0, fmt, IntPtr.Zero); }
        finally { Marshal.FreeHGlobal(fmt); }

        var iidCaptura = typeof(IAudioCaptureClient).GUID;
        cliente.GetService(ref iidCaptura, out o);
        var captura = (IAudioCaptureClient)o;
        cliente.Start();
        Erro = null;
        var buffer = new byte[BytesPorSeg * 2];
        int voltas = 0;
        while (!parar)
        {
            Thread.Sleep(50);
            ultimoPasso = Environment.TickCount;
            if (++voltas % 60 == 0 && alvoAtual != "" && alvoAtual != alvo) break; // o padrão do Windows mudou (ex.: plugou o fone): reabre no novo
            uint pacote;
            captura.GetNextPacketSize(out pacote);
            while (pacote > 0)
            {
                IntPtr dados;
                uint quadros, f;
                long pos, qpc;
                captura.GetBuffer(out dados, out quadros, out f, out pos, out qpc);
                int n = (int)quadros * 2;
                if (n > buffer.Length) buffer = new byte[n];
                if ((f & 2) != 0 || Mudo) Array.Clear(buffer, 0, n);
                else Marshal.Copy(dados, buffer, 0, n);
                captura.ReleaseBuffer(quadros);
                for (int i = 1; i < n; i += 2)
                    if (buffer[i] != 0 && buffer[i] != 0xFF) { OuviuAlgo = true; ultimoSom = Environment.TickCount; break; }
                saida.Write(buffer, 0, n);
                escritos += n;
                captura.GetNextPacketSize(out pacote);
            }
            Completar(saida, 0.5);
        }
        cliente.Stop();
    }
}

// Grava microfone e som do sistema em dois PCM (16 kHz, 16 bits, mono) presos ao mesmo relógio.
import AVFoundation
import CoreGraphics
import ScreenCaptureKit

func agora() -> Double { Double(DispatchTime.now().uptimeNanoseconds) / 1e9 }

/// Um arquivo PCM que anda pelo relógio: buraco vira zero, sobra é cortada.
final class Trilha {
    private let arq: FileHandle, inicio: Double, fila = DispatchQueue(label: "dito.trilha")
    private var escritas = 0, conversor: AVAudioConverter?
    private var ultimo: Double, ultimoSom: Double, ouviu = false, falhou: String?
    static let formato = AVAudioFormat(commonFormat: .pcmFormatInt16, sampleRate: 16000, channels: 1, interleaved: true)!

    init(_ u: URL, inicio: Double) throws {
        guard FileManager.default.createFile(atPath: u.path, contents: nil, attributes: [.posixPermissions: 0o600]) else { throw Falha("Não consegui criar o arquivo da gravação.") }
        arq = try FileHandle(forWritingTo: u)
        self.inicio = inicio; ultimo = agora(); ultimoSom = ultimo
    }
    var semSinal: Double { fila.sync { agora() - ultimo } }
    var mudo: Double { fila.sync { agora() - ultimoSom } }
    var ouviuAlgo: Bool { fila.sync { ouviu } }
    var erro: String? { fila.sync { falhou } }
    func reabriu() { fila.sync { ultimo = agora() } }

    private func gravar(_ d: Data) {
        do { try arq.write(contentsOf: d); escritas += d.count / 2 } catch { falhou = "não consegui gravar no disco: \(error.localizedDescription)" }
    }
    private func completar(ate alvo: Int) {
        while escritas < alvo && falhou == nil { gravar(Data(count: min(alvo - escritas, 160_000) * 2)) }
    }
    /// Chamado a cada segundo: sem som chegando, o arquivo anda com zeros.
    func andar() { fila.sync { completar(ate: Int((agora() - inicio - 1) * 16000)) } }

    func receber(_ b: AVAudioPCMBuffer) {
        guard b.frameLength > 0, let mono = Trilha.mono(b) else { return }
        fila.sync {
            ultimo = agora()
            if conversor?.inputFormat != mono.format { conversor = AVAudioConverter(from: mono.format, to: Trilha.formato) }
            let cabe = AVAudioFrameCount(Double(mono.frameLength) * 16000 / mono.format.sampleRate) + 64
            guard let c = conversor, let s = AVAudioPCMBuffer(pcmFormat: Trilha.formato, frameCapacity: cabe) else { return }
            var dado = false, e: NSError?
            c.convert(to: s, error: &e) { _, st in
                if dado { st.pointee = .noDataNow; return nil }
                dado = true; st.pointee = .haveData; return mono
            }
            var n = Int(s.frameLength)
            guard n > 0, let p = s.int16ChannelData?[0] else { return }
            if (0..<n).contains(where: { abs(Int32(p[$0])) > 30 }) { ultimoSom = ultimo; ouviu = true }
            let alvo = Int((ultimo - inicio) * 16000)
            if alvo - (escritas + n) > 3200 { completar(ate: alvo - n) }  // buraco de mais de 0,2 s
            n = min(n, max(0, alvo + 3200 - escritas))                     // adiantado demais: corta
            if n > 0 { gravar(Data(bytes: p, count: n * 2)) }
        }
    }
    func fechar(em fim: Double) {
        fila.sync {
            let alvo = Int((fim - inicio) * 16000)
            completar(ate: alvo)
            if escritas > alvo { try? arq.truncate(atOffset: UInt64(alvo * 2)) }
            try? arq.close()
        }
    }
    static func mono(_ b: AVAudioPCMBuffer) -> AVAudioPCMBuffer? {
        guard let f = AVAudioFormat(commonFormat: .pcmFormatFloat32, sampleRate: b.format.sampleRate, channels: 1, interleaved: false),
              let s = AVAudioPCMBuffer(pcmFormat: f, frameCapacity: b.frameLength), let o = s.floatChannelData?[0] else { return nil }
        let n = Int(b.frameLength), k = Int(b.format.channelCount), junto = b.format.isInterleaved
        s.frameLength = b.frameLength
        if let d = b.floatChannelData {
            for i in 0..<n { var x: Float = 0; for c in 0..<k { x += junto ? d[0][i * k + c] : d[c][i] }; o[i] = x / Float(k) }
        } else if let d = b.int16ChannelData {
            for i in 0..<n { var x: Float = 0; for c in 0..<k { x += Float(junto ? d[0][i * k + c] : d[c][i]) / 32768 }; o[i] = x / Float(k) }
        } else { return nil }
        return s
    }
}

/// Som do sistema pelo ScreenCaptureKit. Nenhuma imagem é pedida nem guardada.
final class SomSistema: NSObject, SCStreamOutput, SCStreamDelegate {
    private var stream: SCStream?
    private let trilha: Trilha
    private let fila = DispatchQueue(label: "dito.sistema")
    init(_ t: Trilha) { trilha = t }

    func iniciar() async throws {
        let c = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: false)
        guard let tela = c.displays.first else { throw Falha("Nenhuma tela encontrada para captar o som do sistema.") }
        let cfg = SCStreamConfiguration()
        cfg.capturesAudio = true; cfg.sampleRate = 16000; cfg.channelCount = 1; cfg.excludesCurrentProcessAudio = true
        cfg.width = 2; cfg.height = 2; cfg.minimumFrameInterval = CMTime(value: 60, timescale: 1); cfg.showsCursor = false
        let s = SCStream(filter: SCContentFilter(display: tela, excludingWindows: []), configuration: cfg, delegate: self)
        try s.addStreamOutput(self, type: .audio, sampleHandlerQueue: fila)
        try await s.startCapture()
        stream = s
    }
    func parar() async { let s = stream; stream = nil; try? await s?.stopCapture() }
    func stream(_ s: SCStream, didStopWithError e: Error) {} // o vigia reabre
    func stream(_ s: SCStream, didOutputSampleBuffer sb: CMSampleBuffer, of tipo: SCStreamOutputType) {
        guard tipo == .audio, sb.isValid, let d = sb.formatDescription else { return }
        let f = AVAudioFormat(cmAudioFormatDescription: d)
        try? sb.withAudioBufferList { l, _ in
            if let b = AVAudioPCMBuffer(pcmFormat: f, bufferListNoCopy: l.unsafePointer) { trilha.receber(b) }
        }
    }
}

/// Microfone cru: o processamento de voz do macOS abaixaria o som dos outros, e o eco é tirado no motor.
final class Microfone {
    private var motor: AVAudioEngine?
    private var aviso: NSObjectProtocol?
    private let trilha: Trilha
    init(_ t: Trilha) { trilha = t }
    func iniciar() throws {
        parar()
        let m = AVAudioEngine(), f = m.inputNode.outputFormat(forBus: 0)
        guard f.sampleRate > 0, f.channelCount > 0 else { throw Falha("Nenhum microfone encontrado.") }
        m.inputNode.installTap(onBus: 0, bufferSize: 4096, format: f) { [trilha] b, _ in trilha.receber(b) }
        m.prepare()
        try m.start()
        motor = m
        // trocou o fone: reabre no dispositivo novo e continua no mesmo arquivo
        aviso = NotificationCenter.default.addObserver(forName: .AVAudioEngineConfigurationChange, object: m, queue: .main) { [weak self] _ in
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { if self?.motor === m { try? self?.iniciar() } }
        }
    }
    func parar() {
        if let a = aviso { NotificationCenter.default.removeObserver(a) }
        aviso = nil
        motor?.inputNode.removeTap(onBus: 0); motor?.stop(); motor = nil
    }
}

@MainActor
final class Gravador {
    private(set) var id: String?
    private(set) var inicio = Date()
    private(set) var origem = "manual"
    private var t0 = 0.0, mic: Trilha?, sys: Trilha?, som: SomSistema?, micro: Microfone?
    private var relogio: Timer?, atividade: NSObjectProtocol?, reabrindo = false
    var aoAvisar: (String) -> Void = { _ in }
    private var avisouMudo = false, avisouErro = false
    var gravando: Bool { id != nil }

    static func permissoes() async throws {
        guard await AVCaptureDevice.requestAccess(for: .audio) else {
            throw Falha("Sem acesso ao microfone. Autorize o \(APP) (ou Dito) em Ajustes do Sistema > Privacidade e Segurança > Microfone.")
        }
        if !CGPreflightScreenCaptureAccess() && !CGRequestScreenCaptureAccess() {
            throw Falha("Sem acesso ao som do computador. Autorize o \(APP) (ou Dito) em Ajustes do Sistema > Privacidade e Segurança > Gravação de Tela e Áudio do Sistema; depois feche e abra o app.")
        }
    }

    func iniciar(origem: String) async throws {
        guard id == nil else { return }
        try await Gravador.permissoes()
        try Pastas.criar(Pastas.gravacoes)
        let d = DateFormatter()
        d.locale = Locale(identifier: "en_US_POSIX"); d.dateFormat = "yyyyMMdd-HHmmss"
        func caminho(_ s: String) -> URL { Pastas.gravacoes.appendingPathComponent(s) }
        var novo = d.string(from: Date())
        while FileManager.default.fileExists(atPath: caminho(novo + ".origem").path) {
            try await Task.sleep(nanoseconds: 200_000_000); novo = d.string(from: Date())
        }
        guard id == nil else { return }
        try Data(origem.utf8).write(to: caminho(novo + ".origem"))
        t0 = agora(); inicio = Date()
        let m = try Trilha(caminho(novo + ".mic.pcm"), inicio: t0), s = try Trilha(caminho(novo + ".sys.pcm"), inicio: t0)
        let a = Microfone(m), b = SomSistema(s)
        id = novo; self.origem = origem; mic = m; sys = s; micro = a; som = b
        avisouMudo = false; avisouErro = false
        atividade = ProcessInfo.processInfo.beginActivity(options: [.userInitiated, .idleSystemSleepDisabled], reason: "Gravando a call")
        do { try a.iniciar(); try await b.iniciar() } catch { _ = await parar(); throw error }
        relogio = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in Task { @MainActor in self?.vigiar() } }
    }

    /// Troca a origem da gravação em andamento.
    func trocarOrigem(_ nova: String) {
        guard let id, Gravador.reescrever(Pastas.gravacoes.appendingPathComponent(id + ".origem"), nova) else { return }
        origem = nova
    }
    /// O .origem é o que marca a gravação como pendente: a troca é de uma vez só, e se falhar o antigo continua lá.
    nonisolated static func reescrever(_ u: URL, _ nova: String) -> Bool {
        guard FileManager.default.fileExists(atPath: u.path) else { return false }
        return (try? Data(nova.utf8).write(to: u, options: .atomic)) != nil
    }

    private func vigiar() {
        guard let mic, let sys, let micro, let som else { return }
        mic.andar(); sys.andar()
        if let e = mic.erro ?? sys.erro, !avisouErro { avisouErro = true; aoAvisar("Problema no áudio: \(e)") }
        if mic.semSinal > 15 {
            mic.reabriu()
            do { try micro.iniciar() } catch { aoAvisar("Problema no microfone: \(error.localizedDescription)") }
        }
        if sys.semSinal > 15 && !reabrindo {
            sys.reabriu(); reabrindo = true
            Task {
                await som.parar()
                if self.som === som {
                    do { try await som.iniciar(); if self.som !== som { await som.parar() } }
                    catch { aoAvisar("Problema no som do computador: \(error.localizedDescription)") }
                }
                reabrindo = false
            }
        }
        let limite = sys.ouviuAlgo ? 180.0 : 90.0
        if sys.mudo < 5 { avisouMudo = false }
        if sys.mudo > limite && !avisouMudo {
            avisouMudo = true
            aoAvisar(sys.ouviuAlgo ? "Faz 3 minutos que não ouço os outros." : "Nenhum som da call até agora. Confira a permissão de Gravação de Tela e Áudio do Sistema.")
        }
    }

    /// Fecha os arquivos na hora (serve também para quando o app está saindo).
    func encerrar() {
        let fim = agora()
        relogio?.invalidate(); relogio = nil
        micro?.parar(); micro = nil
        mic?.fechar(em: fim); sys?.fechar(em: fim); mic = nil; sys = nil
        if let a = atividade { ProcessInfo.processInfo.endActivity(a) }
        atividade = nil; id = nil
    }
    func parar() async -> String? {
        let feito = id, s = som
        som = nil
        encerrar()
        await s?.parar()
        return feito
    }
}

// Sessão ao vivo: acompanha os arquivos que estão sendo gravados e manda blocos curtos para transcrever.
import Foundation

final class AoVivo {
    static let bloco = 16000 * 2 * 7, minimo = 16000 * 2 * 4 // cada bloco tem de 4 a 7 s, cortado numa pausa
    private let id: String, base: URL, atrasoMaximo: Int, evento: (Mapa) -> Void
    private let trava = NSLock(), escrita = DispatchQueue(label: "dito.aovivo.escrita")
    private var filho: Filho?, ativo: Bool, parado = false, pendentes = 0, enviado = 0, trechos: [(de: Double, ate: Double)] = []

    init(id: String, base: URL, ativo: Bool, atrasoMaximo: Int = AoVivo.bloco * 6, evento: @escaping (Mapa) -> Void) throws {
        self.id = id; self.base = base; self.ativo = ativo; self.atrasoMaximo = atrasoMaximo; self.evento = evento
        try conectar()
        Thread.detachNewThread { [self] in acompanhar() }
    }
    private func comTrava<T>(_ f: () -> T) -> T { trava.lock(); defer { trava.unlock() }; return f() }
    var emDia: Bool { comTrava { pendentes == 0 } }
    var posicao: Int { comTrava { enviado } }

    func mudarAtivo(_ v: Bool) { comTrava { ativo = v }; mandar("ativo", valor: v ? "1" : "0") }

    private func conectar() throws {
        let f = try Banco.abrir(["aovivo", id])
        let v = comTrava { () -> Bool in filho = f; pendentes = 0; trechos = []; return ativo }
        mandar("ativo", valor: v ? "1" : "0")
        Thread.detachNewThread { [weak self] in
            f.linhas { m in
                guard let self else { return }
                var m = m
                switch m["tipo"] as? String {
                case "claude": // em outra thread: as falas continuam chegando enquanto o Claude pensa
                    let pedido = m
                    DispatchQueue.global().async {
                        guard let r = try? json(Claude.responder(pedido)), self.comTrava({ self.filho === f }) else { return }
                        self.mandar("claude", r)
                    }
                    return
                case "bloco":
                    self.comTrava { self.pendentes = max(0, self.pendentes - 1); if !self.trechos.isEmpty { let x = self.trechos.removeFirst(); m["t"] = x.de; m["ate"] = x.ate } }
                default: break
                }
                self.evento(m)
            }
        }
    }
    private func mandar(_ canal: String, _ d: Data = Data(), valor: String? = nil) {
        guard let f = comTrava({ filho }) else { return }
        escrita.async { try? f.escrever(Data("\(canal) \(valor ?? String(d.count))\n".utf8) + d) }
    }
    private func mandarBloco(_ canal: String, _ d: Data, _ de: Double, _ ate: Double) {
        comTrava { pendentes += 1; trechos.append((de, ate)) }
        mandar(canal, d)
    }

    private static func ler(_ u: URL, _ ini: Int, _ n: Int) -> [Int16] {
        guard let h = try? FileHandle(forReadingFrom: u) else { return [] }
        defer { try? h.close() }
        try? h.seek(toOffset: UInt64(ini))
        let d = (try? h.read(upToCount: n)) ?? Data()
        return d.withUnsafeBytes { Array($0.bindMemory(to: Int16.self)) }
    }
    static func temSom(_ a: ArraySlice<Int16>) -> Bool { a.contains { abs(Int32($0)) > 300 } }
    /// Ponto mais quieto entre o mínimo e o fim, para não cortar palavra ao meio (em amostras).
    static func corte(_ m: [Int16], _ s: [Int16]) -> Int {
        let j = 1600, n = min(m.count, s.count)
        var melhor = n, menor = Int.max
        for p in stride(from: minimo / 2, through: n - j, by: j) {
            var soma = 0
            for i in p..<p + j { soma += Int(abs(Int32(m[i]))) + Int(abs(Int32(s[i]))) }
            if soma < menor { menor = soma; melhor = p + j / 2 }
        }
        return melhor
    }
    private func acompanhar() {
        let mic = URL(fileURLWithPath: base.path + ".mic.pcm"), sys = URL(fileURLWithPath: base.path + ".sys.pcm")
        func tamanho(_ u: URL) -> Int { (try? FileManager.default.attributesOfItem(atPath: u.path)[.size] as? Int) ?? 0 }
        while !comTrava({ parado }) {
            Thread.sleep(forTimeInterval: 0.5)
            guard let f = comTrava({ filho }) else { return }
            if !f.p.isRunning {
                Thread.sleep(forTimeInterval: 10)
                if !comTrava({ parado }) { try? conectar() }
                continue
            }
            let pronto = min(tamanho(mic), tamanho(sys)) / 2 * 2
            if pronto - enviado > atrasoMaximo { comTrava { enviado = (pronto - AoVivo.bloco) / 2 * 2 } } // ficou para trás: pula para o agora
            if pronto - enviado < AoVivo.bloco || comTrava({ pendentes >= 3 }) { continue }
            let m = AoVivo.ler(mic, enviado, AoVivo.bloco), s = AoVivo.ler(sys, enviado, AoVivo.bloco)
            guard min(m.count, s.count) == AoVivo.bloco / 2 else { continue }
            let t = Double(enviado) / 32000, n = AoVivo.corte(m, s)
            comTrava { enviado += n * 2 }
            for (canal, a) in [("mic", m[..<n]), ("sys", s[..<n])] where AoVivo.temSom(a) { // silêncio não vai
                mandarBloco(canal, a.withUnsafeBytes { Data($0) }, t, t + Double(n) / 16000)
            }
        }
    }
    /// Fecha a entrada: o banco encerra a sessão sozinho.
    func parar() {
        guard let f = comTrava({ () -> Filho? in parado = true; return filho }) else { return }
        escrita.async { f.fechar() }
        DispatchQueue.global().asyncAfter(deadline: .now() + 60) { if f.p.isRunning { f.p.terminate() } }
    }
}

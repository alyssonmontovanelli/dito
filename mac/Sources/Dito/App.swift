import AppKit
import SwiftUI

@main
enum Entrada {
    static func main() {
        signal(SIGPIPE, SIG_IGN)
        let a = CommandLine.arguments
        if a.count > 1, Provas.rodar(Array(a.dropFirst())) { return }
        DitoApp.main()
    }
}

struct DitoApp: App {
    @NSApplicationDelegateAdaptor(Delegado.self) var delegado
    @ObservedObject var e = Estado.unico
    var body: some Scene {
        Window(APP, id: "principal") { Janela() }.defaultSize(width: 1080, height: 710)
        MenuBarExtra(APP, systemImage: e.gravando ? "record.circle.fill" : "waveform") { MenuDito() }
    }
}

struct MenuDito: View {
    @ObservedObject var e = Estado.unico
    @Environment(\.openWindow) private var abrir
    var body: some View {
        Button("Abrir o \(APP)") { abrir(id: "principal"); NSApp.activate(ignoringOtherApps: true) }
        Button(e.gravando ? "Parar gravação" : "Gravar call") { e.alternar() }.disabled(e.mudando)
        Divider()
        Button("Sair") { NSApp.terminate(nil) }
    }
}

final class Delegado: NSObject, NSApplicationDelegate {
    @MainActor func applicationDidFinishLaunching(_ n: Notification) {
        if let i = CommandLine.arguments.firstIndex(of: "--gravar-teste"), CommandLine.arguments.count > i + 1, let seg = Double(CommandLine.arguments[i + 1]) {
            Provas.gravar(seg)
        } else { Estado.unico.comecar() }
    }
    func applicationShouldTerminateAfterLastWindowClosed(_ s: NSApplication) -> Bool { false }
    /// Sair no meio da gravação fecha os arquivos; a transcrição sai quando o app abrir de novo.
    @MainActor func applicationWillTerminate(_ n: Notification) { if Estado.unico.gravador.gravando { Estado.unico.gravador.encerrar() } }
}

/// Provas pela linha de comando, usadas durante o desenvolvimento. Use DITO_DADOS para não tocar nas calls de verdade.
enum Provas {
    static func rodar(_ a: [String]) -> Bool {
        func dizer(_ f: () throws -> String) { do { print(try f()) } catch { print("ERRO: \(error.localizedDescription)"); exit(1) } }
        switch a[0] {
        case "--enviar": dizer { try Pendentes.enviar(menos: nil).joined(separator: ",") }
        case "--resumir": dizer { try Banco.resumir(a[1]) }
        case "--perguntar": dizer { try Claude.conversar(conversa: "", pergunta: a[1]) }
        case "--planejar": dizer { let p = try Planejador.planejar(a[1]); try Planejador.guardar(p, a[1]); return String(decoding: try JSONEncoder().encode(p), as: UTF8.self) }
        case "--analisar": dizer { guard let p = Planejador.ler(a[1])?.planos.first else { throw Falha("sem plano") }; try Planejador.analisar(p); return try String(contentsOf: Planejador.tecnico(p), encoding: .utf8) + "\n" + (Planejador.link(p)?.absoluteString ?? "") }
        case "--aovivo": dizer { try aoVivo(a[1]) }
        case "--ler-zoom": dizer { let l = Tela.lerZoom(meu: a.count > 1 ? a[1] : NSFullUserName()); return "permitido=\(Tela.permitido) nomes=\(l.nomes) abertos=\(l.abertos) falando=\(l.falando ?? "-") parcial=\(l.parcial)" }
        case "--linha-zoom": dizer { let l = Tela.lerZoom(meu: NSFullUserName()); return l.nomes.isEmpty ? "" : String(decoding: Tela.linha(Double(a[1]) ?? 0, l) ?? Data(), as: UTF8.self).trimmingCharacters(in: .newlines) }
        case "--provar-nomes": dizer(nomes)
        case "--sons": dizer { Detector.sons().map { "\($0.app) mic=\($0.entrada) saida=\($0.saida)" }.joined(separator: "\n") }
        case "--provar-deteccao": dizer(deteccao)
        case "--icone": dizer { try icone(URL(fileURLWithPath: a[1])); return "icone" }
        default: return false
        }
        return true
    }
    /// Passa uma gravação pronta (caminho sem ".mic.pcm") pela sessão ao vivo.
    static func aoVivo(_ base: String) throws -> String {
        let t0 = Date(), trava = NSLock()
        var saida: [String] = []
        let v = try AoVivo(id: "20260101-000000", base: URL(fileURLWithPath: base), ativo: true, atrasoMaximo: .max) { m in
            trava.lock(); saida.append(String(format: "+%.1fs ", Date().timeIntervalSince(t0)) + "\(s(m, "tipo")) \(s(m, "canal")) t=\(m["t"] ?? "-") ate=\(m["ate"] ?? "-") \(s(m, "texto")) \(m["fontes"] ?? "")"); trava.unlock()
        }
        let total = (try FileManager.default.attributesOfItem(atPath: base + ".sys.pcm")[.size] as? Int) ?? 0
        while Date().timeIntervalSince(t0) < 55, !(v.posicao + AoVivo.bloco > total && v.emDia) { Thread.sleep(forTimeInterval: 0.5) }
        Thread.sleep(forTimeInterval: Double(ProcessInfo.processInfo.environment["DITO_ESPERA"] ?? "0") ?? 0)
        v.parar(); Thread.sleep(forTimeInterval: 2)
        trava.lock(); defer { trava.unlock() }
        return saida.joined(separator: "\n")
    }
    static func nomes() throws -> String {
        var erros: [String] = []
        func ok(_ n: String, _ v: Bool) { if !v { erros.append(n) } }
        let meu = "Caio Prado"
        var l = Tela.interpretar(["Caio Prado, Computer audio unmuted, Video off", "Ana Lima, Computer audio unmuted, Video off"], meu: meu)
        ok("janelinha", l.nomes == ["Ana Lima"] && l.abertos == ["Ana Lima"])
        l = Tela.interpretar(["Ana Lima (Host), Computer audio unmuted, Video on, Active speaker", "Bruno, Computer audio muted, Video off", "Outro Nome (Co-host, me), Computer audio unmuted, Video off",
                              "Davi, No audio connected", "Rita, Telephone unmuted, Video off", "Oi, meu audio ficou ruim", "Read.ai Notetaker, Computer audio unmuted, Video off"], meu: meu)
        ok("lista", l.nomes == ["Ana Lima", "Bruno", "Davi", "Rita"] && l.abertos == ["Ana Lima", "Rita"] && l.falando == "Ana Lima")
        l = Tela.interpretar(["Ána Lima, Áudio do computador ativado, Vídeo desligado", "caio  prado, Áudio do computador ativado", "Bruno, Áudio do computador desativado", "Falando: Ána Lima"], meu: meu)
        ok("português", l.nomes == ["Ána Lima", "Bruno"] && l.abertos == ["Ána Lima"] && l.falando == "Ána Lima")
        ok("falando sou eu", Tela.interpretar(["Talking: Caio Prado"], meu: meu).falando == nil)
        let p = Leitura(nomes: ["Ana"], abertos: ["Ana"], falando: nil, parcial: true)
        ok("parcial com gente escondida", Tela.conferir(p, conhecidos: ["Ana", "Bruno"]).abertos.isEmpty && Tela.conferir(p, conhecidos: ["Ana"]).abertos == ["Ana"])
        ok("quem falou", Tela.quemFalou([(1, p), (3, p), (20, Leitura(nomes: ["Bia"], abertos: ["Bia"]))], de: 0, ate: 9) == "Ana" && Tela.quemFalou([], de: 0, ate: 9) == "Outros")
        func lidas(_ q: [(Double, String?)]) -> [(t: Double, l: Leitura)] { q.map { ($0.0, Leitura(nomes: ["Ana", "Bia"], abertos: ["Ana", "Bia"], falando: $0.1)) } }
        ok("um voto só não dá nome", Tela.quemFalou(lidas([(2, "Ana"), (4, nil), (6, nil)]), de: 0, ate: 9) == "Outros")
        ok("votos divididos não dão nome", Tela.quemFalou(lidas([(2, "Ana"), (4, "Ana"), (6, "Bia"), (8, "Bia")]), de: 0, ate: 9) == "Outros")
        ok("maioria clara dá nome", Tela.quemFalou(lidas([(2, "Ana"), (4, "Ana"), (6, "Bia"), (8, "Ana")]), de: 0, ate: 9) == "Ana")
        // leituras de 7 em 7 s: a hora volta 3,5 s, como no banco, e as de 21 e 28 passam a valer para o trecho de 17 a 26
        ok("hora da leitura", Tela.quemFalou(lidas([(7, "Ana"), (14, "Ana"), (21, "Bia"), (28, "Bia")]), de: 17, ate: 26) == "Bia")
        // a fala da Ana acaba no corte do bloco, aos 105 s; as leituras seguintes já são da Bia
        ok("quem fala depois do bloco não conta", Tela.quemFalou(lidas(stride(from: 2.0, through: 110, by: 2).map { ($0, $0 < 101 ? nil : $0 <= 105 ? "Ana" : "Bia") }), bloco: ["t": 101.0, "ate": 105.0]) == "Ana")
        ok("origem pelos nomes", Tela.origem("manual", tela: #"{"t":2,"nomes":["Ana"]}"#) == "Zoom" && Tela.origem("manual", tela: "") == "manual"
            && Tela.origem("manual", tela: #"{"t":2,"nomes":[]}"#) == "manual" && Tela.origem("Meet", tela: #"{"t":2,"nomes":["Ana"]}"#) == "Meet")
        ok("troca de origem", trocaDeOrigem())
        func fala(_ q: String, _ a: Double, _ b: Double) -> Mapa { ["falante": q, "inicio": a, "fim": b, "texto": "x"] }
        let duas = [fala("Pessoa 1", 1, 3), fala("Você", 5, 20)], uma = #"{"t":60,"nomes":["Ana"],"abertos":["Ana"],"falando":null}"#
        ok("call de duas pessoas", Tela.completar(uma, falas: duas).contains(#""falando":"Ana""#))
        ok("duas vozes não viram uma", Tela.completar(uma, falas: duas + [fala("Pessoa 2", 30, 33)]) == uma)
        ok("dois nomes não escolhem", !Tela.completar(uma + "\n" + uma.replacingOccurrences(of: "Ana", with: "Bia"), falas: duas).contains(#""falando":""#))
        if !erros.isEmpty { throw Falha("nomes errados em: " + erros.joined(separator: "; ")) }
        return "nomes ok (16 casos)"
    }
    /// A troca reescreve a marca de pendente sem deixar resto na pasta, e só acontece se a marca ainda existir.
    static func trocaDeOrigem() -> Bool {
        let fm = FileManager.default, d = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString), u = d.appendingPathComponent("x.origem")
        defer { try? fm.removeItem(at: d) }
        try? fm.createDirectory(at: d, withIntermediateDirectories: true)
        if Gravador.reescrever(u, "Zoom") || fm.fileExists(atPath: u.path) { return false }
        try? Data("manual".utf8).write(to: u)
        return Gravador.reescrever(u, "Zoom") && (try? String(contentsOf: u, encoding: .utf8)) == "Zoom" && (try? fm.contentsOfDirectory(atPath: d.path)) == ["x.origem"]
    }
    static func deteccao() throws -> String {
        func m(_ a: String, _ e: Bool = true) -> Som { Som(app: a, entrada: e, saida: true) }
        let meet = ["Meet - abc-defg-hij - Google Chrome"], outra = ["Meeting notes - Docs"], chrome = "com.google.Chrome.helper"
        let casos: [(String, [Som], [String], Bool, String?)] = [
            ("Zoom com microfone", [m("us.zoom.xos")], [], false, "Zoom"), ("Zoom só tocando som", [m("us.zoom.xos", false)], [], false, nil),
            ("Zoom no mudo, já em call", [m("us.zoom.xos", false)], [], true, "Zoom"), ("Meet no Chrome", [m(chrome)], meet, false, "Meet"),
            ("Meet no Safari", [m("com.apple.WebKit.GPU")], ["Meet – Daily"], false, "Meet"), ("microfone em outro site", [m(chrome)], outra, false, nil),
            ("Meet, trocou de aba", [m(chrome)], outra, true, "Meet"), ("Meet no mudo", [m(chrome, false)], meet, true, "Meet"),
            ("vídeo no Chrome depois da call", [m(chrome, false)], outra, true, nil), ("saiu do Meet, aba aberta", [], meet, true, nil),
            ("outro app no microfone", [m("com.apple.VoiceMemos")], meet, false, nil)]
        // gravação pelo botão: sons, títulos, a janela do Zoom mostra participantes?, esperado
        let botao: [(String, [Som], [String], Bool, String?)] = [
            ("botão com Zoom no mudo", [m("us.zoom.xos", false)], [], false, "Zoom"), ("botão com Zoom falando", [m("us.zoom.xos")], [], false, "Zoom"),
            ("botão com Zoom sem som, com participantes", [], [], true, "Zoom"), ("botão antes de entrar", [], [], false, nil),
            ("botão no Meet", [m(chrome)], meet, false, "Meet"), ("botão no Meet, no mudo", [m(chrome, false)], meet, false, "Meet"),
            ("Meet usando o microfone ganha do som do Zoom", [m("us.zoom.xos", false), m(chrome)], meet, false, "Meet"),
            ("botão com microfone em outro site", [m(chrome)], outra, false, nil), ("botão com vídeo no Chrome", [m(chrome, false)], outra, false, nil),
            ("botão com a aba do Meet parada", [], meet, false, nil)]
        let erros = casos.filter { c in Detector.classificar(c.1, titulos: { c.2 }, jaEmCall: c.3) != c.4 }.map(\.0)
            + botao.filter { c in Detector.classificarBotao(c.1, titulos: { c.2 }, participantes: c.3) != c.4 }.map(\.0)
        if !erros.isEmpty { throw Falha("detecção errada em: " + erros.joined(separator: "; ")) }
        return "detecção ok (\(casos.count + botao.count) casos)"
    }
    /// Grava N segundos e sai; o resultado vai para DITO_DADOS/prova.txt (a permissão é do app, então ele abre pelo open).
    @MainActor static func gravar(_ seg: Double) {
        let g = Estado.unico.gravador
        var notas: [String] = []
        g.aoAvisar = { notas.append($0) }
        Task {
            var r = ""
            do {
                try await g.iniciar(origem: "manual")
                try await Task.sleep(nanoseconds: UInt64(seg * 1e9))
                r = "ok " + (await g.parar() ?? "")
            } catch { r = "ERRO " + error.localizedDescription }
            try? Pastas.criar(Pastas.dados)
            try? (r + "\n" + notas.joined(separator: "\n")).write(to: Pastas.dados.appendingPathComponent("prova.txt"), atomically: true, encoding: .utf8)
            NSApp.terminate(nil)
        }
    }
    static func icone(_ pasta: URL) throws {
        try FileManager.default.createDirectory(at: pasta, withIntermediateDirectories: true)
        for (n, k) in [16, 32, 128, 256, 512].flatMap({ [($0, 1), ($0, 2)] }) {
            let t = n * k, l = CGFloat(t)
            guard let b = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: t, pixelsHigh: t, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true,
                                           isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0) else { throw Falha("ícone") }
            NSGraphicsContext.saveGraphicsState()
            NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: b)
            let q = NSRect(x: l * 0.1, y: l * 0.1, width: l * 0.8, height: l * 0.8)
            NSGradient(starting: NSColor(red: 0.29, green: 0.17, blue: 0.72, alpha: 1), ending: NSColor(red: 0.54, green: 0.41, blue: 1, alpha: 1))!
                .draw(in: NSBezierPath(roundedRect: q, xRadius: l * 0.18, yRadius: l * 0.18), angle: 90)
            for (i, h) in [0.18, 0.36, 0.52, 0.28, 0.42, 0.2].enumerated() {
                (i % 2 == 0 ? NSColor.white : NSColor(red: 1, green: 0.76, blue: 0.37, alpha: 1)).setFill()
                let r = NSRect(x: l * (0.225 + 0.097 * CGFloat(i)), y: l * (0.5 - h / 2), width: l * 0.06, height: l * h)
                NSBezierPath(roundedRect: r, xRadius: l * 0.03, yRadius: l * 0.03).fill()
            }
            NSGraphicsContext.restoreGraphicsState()
            guard let png = b.representation(using: .png, properties: [:]) else { throw Falha("ícone") }
            try png.write(to: pasta.appendingPathComponent("icon_\(n)x\(n)\(k == 2 ? "@2x" : "").png"))
        }
    }
}

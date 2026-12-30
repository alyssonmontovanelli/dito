// Percebe a call por quem está usando o microfone. Só pergunta: gravar depende sempre do clique da pessoa.
import AppKit
import CoreAudio
import SwiftUI

struct Som: Equatable { let app: String; let entrada, saida: Bool }

enum Detector {
    static let navegadores = ["com.google.Chrome", "com.apple.Safari", "com.apple.WebKit", "com.microsoft.edgemac", "com.brave.Browser",
                              "org.mozilla.firefox", "company.thebrowser", "com.operasoftware", "com.vivaldi"]

    /// Processos com som correndo agora (entrada = microfone). A API existe do macOS 14 em diante.
    static func sons() -> [Som] {
        guard #available(macOS 14.0, *) else { return [] }
        var e = AudioObjectPropertyAddress(mSelector: kAudioHardwarePropertyProcessObjectList, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
        let raiz = AudioObjectID(kAudioObjectSystemObject)
        var n: UInt32 = 0
        guard AudioObjectGetPropertyDataSize(raiz, &e, 0, nil, &n) == noErr, n > 0 else { return [] }
        var ids = [AudioObjectID](repeating: 0, count: Int(n) / MemoryLayout<AudioObjectID>.size)
        guard AudioObjectGetPropertyData(raiz, &e, 0, nil, &n, &ids) == noErr else { return [] }
        func ligado(_ o: AudioObjectID, _ s: AudioObjectPropertySelector) -> Bool {
            var a = AudioObjectPropertyAddress(mSelector: s, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
            var v: UInt32 = 0, t = UInt32(MemoryLayout<UInt32>.size)
            return AudioObjectGetPropertyData(o, &a, 0, nil, &t, &v) == noErr && v != 0
        }
        return ids.prefix(Int(n) / MemoryLayout<AudioObjectID>.size).compactMap { o in
            let ent = ligado(o, kAudioProcessPropertyIsRunningInput), sai = ligado(o, kAudioProcessPropertyIsRunningOutput)
            guard ent || sai else { return nil }
            var a = AudioObjectPropertyAddress(mSelector: kAudioProcessPropertyBundleID, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
            var nome: Unmanaged<CFString>?, t = UInt32(MemoryLayout<Unmanaged<CFString>?>.size)
            guard AudioObjectGetPropertyData(o, &a, 0, nil, &t, &nome) == noErr, let nome else { return nil }
            return Som(app: nome.takeRetainedValue() as String, entrada: ent, saida: sai)
        }
    }

    /// Os títulos só vêm com a permissão de Gravação de Tela, que o Dito já usa para o som.
    static func titulos() -> [String] {
        (CGWindowListCopyWindowInfo([.excludeDesktopElements], kCGNullWindowID) as? [Mapa] ?? []).compactMap { $0[kCGWindowName as String] as? String }
    }
    static func ehMeet(_ t: String) -> Bool {
        t.hasPrefix("Meet - ") || t.hasPrefix("Meet – ") || t.contains("Google Meet") || t.contains("meet.google.com")
    }

    /// "Zoom", "Meet" ou nil. Com jaEmCall o título não importa (a pessoa troca de aba), e só o som dos outros
    /// também conta: no mudo, o app da call pode soltar o microfone.
    static func classificar(_ sons: [Som], titulos: () -> [String], jaEmCall: Bool) -> String? {
        if sons.contains(where: { $0.app.hasPrefix("us.zoom.") && ($0.entrada || jaEmCall) }) { return "Zoom" }
        let nav = sons.filter { s in navegadores.contains { s.app.hasPrefix($0) } }
        if nav.contains(where: \.entrada) { return jaEmCall || titulos().contains(where: ehMeet) ? "Meet" : nil }
        return jaEmCall && !nav.isEmpty && titulos().contains(where: ehMeet) ? "Meet" : nil
    }

    /// Para a gravação que a pessoa começou pelo botão: ela já disse que há uma call, só falta saber de onde. Por isso bastam
    /// pistas mais fracas: o Zoom com qualquer som (no mudo ele solta o microfone) ou mostrando participantes, e a aba do Meet com som.
    static func classificarBotao(_ sons: [Som], titulos: () -> [String], participantes: Bool) -> String? {
        if let certa = classificar(sons, titulos: titulos, jaEmCall: false) { return certa }
        if participantes || sons.contains(where: { $0.app.hasPrefix("us.zoom.") }) { return "Zoom" }
        return sons.contains { s in navegadores.contains { s.app.hasPrefix($0) } } && titulos().contains(where: ehMeet) ? "Meet" : nil
    }

    private static func deProva() -> String?? {
        ProcessInfo.processInfo.environment["DITO_CALL_DE_PROVA"].map { try? String(contentsOfFile: $0, encoding: .utf8) }
    }
    static func callAtiva(jaEmCall: Bool) -> String? { deProva() ?? classificar(sons(), titulos: titulos, jaEmCall: jaEmCall) }
    static func origemDoBotao(participantes: Bool) -> String? { deProva() ?? classificarBotao(sons(), titulos: titulos, participantes: participantes) }
}

/// A pergunta fica por cima da call, inclusive em tela cheia, sem tirar o foco dela.
@MainActor
final class Pergunta {
    private var painel: NSPanel?
    var aberta: Bool { painel != nil }

    func mostrar(_ app: String, responder: @escaping (Bool) -> Void) {
        fechar()
        let p = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        p.level = .statusBar
        p.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]
        p.isOpaque = false; p.backgroundColor = .clear; p.hasShadow = true; p.hidesOnDeactivate = false; p.isReleasedWhenClosed = false
        p.title = "\(APP): aprovar gravação"
        let v = NSHostingView(rootView: CartaoPergunta(app: app) { [weak self] sim in self?.fechar(); responder(sim) })
        p.contentView = v
        p.setContentSize(v.fittingSize)
        let mouse = NSEvent.mouseLocation
        if let t = (NSScreen.screens.first { $0.frame.contains(mouse) } ?? NSScreen.main)?.visibleFrame {
            p.setFrameOrigin(NSPoint(x: t.maxX - v.fittingSize.width - 18, y: t.maxY - v.fittingSize.height - 18))
        }
        p.orderFrontRegardless()
        painel = p
    }
    func fechar() { painel?.close(); painel = nil }
}

struct CartaoPergunta: View {
    let app: String
    let responder: (Bool) -> Void
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 12) {
                Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 40, height: 40).accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 3) {
                    Text(verbatim: "Detectei uma call no \(app)").font(.headline).foregroundColor(.white)
                    Text("Posso gravar e analisar?").foregroundColor(Tema.fraco)
                }
            }
            HStack {
                Botao(texto: "Gravar", fundo: Tema.roxo, pequeno: true) { responder(true) }
                Botao(texto: "Agora não", fundo: Tema.cartao, pequeno: true) { responder(false) }
            }
            Text("Nada é gravado sem a sua aprovação.").font(.caption).foregroundColor(Tema.fraco)
        }.padding(16).frame(width: 330, alignment: .leading).background(Tema.painel).clipShape(RoundedRectangle(cornerRadius: 14))
    }
}

// Lê, pela Acessibilidade do macOS, quem aparece nas janelas do Zoom e quem está com o microfone aberto.
// Só guarda nomes de participantes: nenhum outro texto da janela é anotado.
import AppKit
import ApplicationServices

struct Leitura { var nomes: [String] = [], abertos: [String] = [], falando: String?, parcial = false }

enum Tela {
    static var permitido: Bool { AXIsProcessTrusted() }
    /// Abre o pedido do macOS. A pessoa autoriza em Ajustes do Sistema.
    static func pedir() { _ = AXIsProcessTrustedWithOptions([kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary) }

    // Rótulos do Zoom 7 para Mac (en/pt): "Nome (Host), Computer audio unmuted, Video off". O estado do áudio por extenso é
    // obrigatório: mensagem de chat que cite "audio" não vira participante.
    private static let participante = rx(#"^([^,]+?)(?:\s*\(([^)]*)\))?,(?:.*?,)?\s*((?:(?:computer|telephone|phone) (?:audio )?(?:un)?muted|audio (?:un)?muted|no audio connected|(?:áudio(?: d[oe] (?:computador|telefone))?|telefone) (?:des)?ativado|nenhum áudio conectado).*)$"#)
    private static let voz = rx(#"^(?:Talking|Falando|Speaking):\s*(.+?)\s*;?$"#)
    private static let fechado = rx(#"\bmuted|desativado|no audio|nenhum áudio"#)
    private static let ativo = rx(#"active speaker|orador ativo|falante ativo"#)
    private static let eu = rx(#"\b(me|eu|you|você)\b"#)
    private static let lixo = rx(#"^(participants|participantes|chat|bate-papo)$|note ?taker"#)
    private static func rx(_ p: String) -> NSRegularExpression { try! NSRegularExpression(pattern: p, options: .caseInsensitive) }
    private static func achar(_ r: NSRegularExpression, _ t: String) -> [String?]? {
        r.firstMatch(in: t, range: NSRange(t.startIndex..., in: t)).map { m in (0..<m.numberOfRanges).map { Range(m.range(at: $0), in: t).map { String(t[$0]) } } }
    }
    static func igual(_ a: String, _ b: String) -> Bool {
        func n(_ x: String) -> String { x.folding(options: [.diacriticInsensitive, .caseInsensitive], locale: nil).split(separator: " ").joined(separator: " ") }
        return !n(a).isEmpty && n(a) == n(b)
    }
    private static func limpar(_ nome: String, meu: String) -> String? {
        var n = nome
        if let r = n.range(of: #"^video content "#, options: [.regularExpression, .caseInsensitive]) { n.removeSubrange(r) }
        if let r = n.range(of: #"\s*\([^)]*\)\s*$"#, options: .regularExpression) { if achar(eu, String(n[r])) != nil { return nil }; n.removeSubrange(r) }
        n = n.trimmingCharacters(in: .whitespaces)
        return n.isEmpty || achar(lixo, n) != nil || igual(n, meu) ? nil : String(n.prefix(60))
    }

    static func interpretar(_ textos: [String], meu: String) -> Leitura {
        var r = Leitura()
        func somar(_ l: inout [String], _ n: String) { if !l.contains(n) { l.append(n) } }
        for bruto in textos {
            let t = bruto.trimmingCharacters(in: .whitespacesAndNewlines)
            if t.isEmpty || t.count > 160 { continue }
            if let m = achar(voz, t) {
                if let n = limpar(m[1] ?? "", meu: meu) { r.falando = n; somar(&r.nomes, n) }
            } else if let m = achar(participante, t) {
                if let papel = m[2], achar(eu, papel) != nil { continue }
                guard let n = limpar(m[1] ?? "", meu: meu) else { continue }
                somar(&r.nomes, n)
                let resto = m[3] ?? ""
                if achar(fechado, resto) == nil { somar(&r.abertos, n) }
                if achar(ativo, resto) != nil { r.falando = n }
            }
        }
        return r
    }

    /// Compartilhando a tela, o Zoom mostra só uma janelinha com alguns participantes: aí "um microfone aberto" não prova nada
    /// se a call já mostrou mais gente do que se vê agora.
    static func conferir(_ l: Leitura, conhecidos: Set<String>) -> Leitura {
        var l = l
        if l.parcial && !conhecidos.subtracting(l.nomes).isEmpty { l.abertos = [] }
        return l
    }

    static func lerZoom(meu: String) -> Leitura {
        var textos: [String] = [], completa = false
        for app in NSWorkspace.shared.runningApplications where app.bundleIdentifier?.hasPrefix("us.zoom.") == true {
            let raiz = AXUIElementCreateApplication(app.processIdentifier)
            AXUIElementSetMessagingTimeout(raiz, 1)
            for j in valor(raiz, kAXWindowsAttribute) as? [AXUIElement] ?? [] {
                var restam = 4000
                let antes = textos.count
                descer(j, &textos, 0, &restam)
                let titulo = valor(j, kAXTitleAttribute) as? String ?? ""
                if !titulo.hasPrefix("zoom floating"), !interpretar(Array(textos[antes...]), meu: "").nomes.isEmpty { completa = true }
            }
        }
        var l = interpretar(textos, meu: meu)
        l.parcial = !completa
        return l
    }
    private static func valor(_ e: AXUIElement, _ n: String) -> CFTypeRef? { var v: CFTypeRef?; AXUIElementCopyAttributeValue(e, n as CFString, &v); return v }
    private static func descer(_ e: AXUIElement, _ textos: inout [String], _ nivel: Int, _ restam: inout Int) {
        restam -= 1
        if nivel > 40 || restam < 0 { return }
        for k in [kAXDescriptionAttribute, kAXTitleAttribute, kAXValueAttribute] { if let t = valor(e, k) as? String, !t.isEmpty, t.count <= 160 { textos.append(t) } }
        for f in valor(e, kAXChildrenAttribute) as? [AXUIElement] ?? [] { descer(f, &textos, nivel + 1, &restam) }
    }

    /// Uma linha do arquivo .tela, no formato que o banco já entende.
    static func linha(_ t: Double, _ l: Leitura) -> Data? {
        let m: Mapa = ["t": (t * 10).rounded() / 10, "nomes": l.nomes, "abertos": l.abertos, "falando": l.falando as Any? ?? NSNull()]
        return (try? json(m)).map { $0 + Data([10]) }
    }
    /// Call de duas pessoas: se a janela só mostrou um outro participante e só há uma outra voz, a voz é dele, mesmo que
    /// tenha falado pouco. Anota isso no meio das falas dessa voz, que é onde o banco procura.
    static func completar(_ tela: String, falas: [Mapa]) -> String {
        var linhas = tela.split(separator: "\n").compactMap { (try? JSONSerialization.jsonObject(with: Data($0.utf8))) as? Mapa }
        let nomes = Set(linhas.flatMap { $0["nomes"] as? [String] ?? [] }), vozes = Set(falas.map { s($0, "falante") }).subtracting(["Você"])
        guard nomes.count == 1, vozes.count == 1, let nome = nomes.first, let voz = vozes.first else { return tela }
        func n(_ m: Mapa, _ k: String) -> Double { (m[k] as? NSNumber)?.doubleValue ?? 0 }
        let minhas = falas.filter { s($0, "falante") == "Você" }
        for f in falas where s(f, "falante") == voz {
            for q in [0.3, 0.4, 0.5, 0.6, 0.7] { // o banco recua o primeiro ponto do trecho e pede pelo menos 3
                let t = n(f, "inicio") + (n(f, "fim") - n(f, "inicio")) * q
                if !minhas.contains(where: { n($0, "inicio") <= t && t <= n($0, "fim") }) { linhas.append(["t": t, "nomes": [nome], "abertos": [nome], "falando": nome]) }
            }
        }
        return linhas.sorted { n($0, "t") < n($1, "t") }.compactMap { (try? json($0)).map { String(decoding: $0, as: UTF8.self) } }.joined(separator: "\n")
    }
    /// Só o Zoom escreve nomes no .tela: se há nomes, uma gravação que ficou "manual" era do Zoom.
    static func origem(_ marca: String, tela: String) -> String {
        guard marca == "manual" else { return marca }
        let temNomes = tela.split(separator: "\n").contains { l in
            ((try? JSONSerialization.jsonObject(with: Data(l.utf8))) as? Mapa)?["nomes"].flatMap { $0 as? [String] }?.isEmpty == false
        }
        return temNomes ? "Zoom" : marca
    }
    /// A hora anotada é a do fim da leitura: volta para quando a pessoa falava. Mesma conta de acertar_hora, em servidor/escriba.py.
    private static func acertarHora(_ ts: [Double]) -> [Double] {
        let vaos = zip(ts, [0] + ts).map { $0 - $1 }
        guard !vaos.isEmpty else { return [] }
        let teto = 2 * vaos.sorted()[vaos.count / 2]
        return zip(ts, vaos).map { $0 - 0.7 * max(0, min($1, teto) - 2) }
    }
    /// O mesmo para um bloco do Ao vivo, só até onde ele foi cortado: dali em diante já pode ser outra pessoa.
    static func quemFalou(_ leituras: [(t: Double, l: Leitura)], bloco m: Mapa) -> String {
        let t = m["t"] as? Double ?? 0
        return quemFalou(leituras, de: t, ate: m["ate"] as? Double ?? t)
    }
    /// Quem a janela mostrou falando no trecho. Precisa de 2 leituras e 60% dos votos; sem isso, "Outros".
    static func quemFalou(_ leituras: [(t: Double, l: Leitura)], de: Double, ate: Double) -> String {
        var votos: [String: Int] = [:]
        for (t, x) in zip(acertarHora(leituras.map(\.t)), leituras) where t >= de && t <= ate {
            if let q = x.l.falando ?? (x.l.abertos.count == 1 ? x.l.abertos[0] : nil) { votos[q, default: 0] += 1 }
        }
        let total = votos.values.reduce(0, +)
        return votos.first { $0.value >= 2 && Double($0.value) >= 0.6 * Double(total) }?.key ?? "Outros"
    }
}

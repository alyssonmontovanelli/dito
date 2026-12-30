// A janela do Dito. Todo texto de call entra com Text(verbatim:): é de terceiros, nunca vira formatação.
import AppKit
import ServiceManagement
import SwiftUI
@preconcurrency import UserNotifications

func cor(_ h: UInt32) -> Color { Color(.sRGB, red: Double(h >> 16 & 255) / 255, green: Double(h >> 8 & 255) / 255, blue: Double(h & 255) / 255) }

enum Tema {
    static let fundo = cor(0x0B0D1A), painel = cor(0x171B33), cartao = cor(0x262C4F), fraco = cor(0xB9BEDD), roxo = cor(0x6A45FF)
    static let ambar = cor(0xFFC15E), vermelho = cor(0xD92645), verde = cor(0x3DDC97), papel = cor(0xF7F6FD), campo = cor(0xE9E6FA)
    static let tinta = cor(0x191B30), tintaFraca = cor(0x565B7C), destaque = cor(0x5A38E0), alerta = cor(0xC4183A)
    static let vozes = [0x9A5200, 0x04724D, 0x0B63A5, 0xB3196B, 0x7A2FBF, 0xB23B12, 0x4A6B0A].map { cor($0) }
    static func voz(_ r: String) -> Color {
        if r.hasPrefix("Pessoa "), let n = Int(r.dropFirst(7)), n > 0 { return vozes[(n - 1) % vozes.count] }
        return destaque
    }
}

struct Call: Identifiable { let id, status, origem, titulo: String }
struct Fala: Identifiable { let id: Int; let hora, rotulo, texto: String }
struct Pessoa: Identifiable { let id, nome, origem: String; let segundos: Int }
struct Secao: Identifiable { let id: String; let linhas: [String] }
struct Detalhe { let id, status, titulo, resumo, origem: String; let participantes: [String]; let secoes: [Secao]; let pessoas: [Pessoa]; let falas: [Fala] }
struct Vivo: Identifiable { let id = UUID(); let quem, hora, texto: String; var fontes: [String] = []; var sugestao = false }
struct Mensagem: Identifiable { let id = UUID(); let quem, texto: String; var erro = false }
enum Aba: String, CaseIterable { case analise = "Análise", transcricao = "Transcrição", pessoas = "Pessoas", plano = "Plano", aovivo = "Ao vivo", chat = "Chat" }

func s(_ m: Mapa, _ k: String) -> String { m[k] as? String ?? "" }
func quando(_ id: String) -> String {
    let c = Array(id); guard c.count == 15 else { return id }
    return "\(String(c[6...7]))/\(String(c[4...5])) às \(String(c[9...10])):\(String(c[11...12]))"
}

/// Roda fora da tela principal; o resultado ou o erro voltam para quem chamou.
func emSegundoPlano<T>(_ trabalho: @escaping () throws -> T) async throws -> T {
    try await withCheckedThrowingContinuation { c in DispatchQueue.global(qos: .userInitiated).async { c.resume(with: Result { try trabalho() }) } }
}

@MainActor
final class Estado: ObservableObject {
    static let unico = Estado()
    @Published var calls: [Call] = []
    @Published var detalhe: Detalhe?
    @Published var selecionada: String?
    @Published var aba = Aba.analise
    @Published var aviso = "Pronto para ouvir."
    @Published var gravando = false
    @Published var mudando = false
    @Published var nomes: [String: String] = [:]
    @Published var salvando = false
    @Published var chat: [Mensagem] = []
    @Published var pensando = false
    @Published var detectar = UserDefaults.standard.object(forKey: "detectar") as? Bool ?? true { didSet { UserDefaults.standard.set(detectar, forKey: "detectar"); if !detectar { pergunta.fechar() } } }
    @Published var abrirNoLogin = SMAppService.mainApp.status == .enabled
    @Published var vivo: [Vivo] = []
    @Published var vivoPronto = false
    @Published var meuNome = UserDefaults.standard.string(forKey: "meuNome") ?? NSFullUserName() { didSet { UserDefaults.standard.set(meuNome, forKey: "meuNome") } }
    @Published var podeLerNomes = Tela.permitido
    private var leituras: [(t: Double, l: Leitura)] = [], lendoTela = false
    @Published var sugestoes = UserDefaults.standard.bool(forKey: "sugestoes") { didSet { UserDefaults.standard.set(sugestoes, forKey: "sugestoes"); sessao?.mudarAtivo(sugestoes) } }
    @Published var planos: [String: PlanoDaCall] = [:]
    @Published var planejando: String?
    private var sessao: AoVivo?, filaIDE: Task<Void, Never>?
    private let popup = PopupPlano()
    let gravador = Gravador()
    private let pergunta = Pergunta()
    /// respondida: já houve resposta para a call atual; só volta a perguntar depois que ela acabar.
    private var respondida = false, autoIniciada = false, detectando = false, conferindo = false, ticks = 0, semCallDesde: Date?
    private var enviando = false, resumindo = false, tentarEnvio = Date.distantPast, tentarResumo = Date.distantPast
    private var relogio: Timer?

    func comecar() {
        signal(SIGPIPE, SIG_IGN)
        gravador.aoAvisar = { [weak self] in self?.avisar($0) }
        relogio = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in Task { @MainActor in self?.tique() } }
        Task { await carregar() }
        if !Tela.permitido && !UserDefaults.standard.bool(forKey: "pediuAcessibilidade") {
            UserDefaults.standard.set(true, forKey: "pediuAcessibilidade"); Tela.pedir()
        }
    }
    /// De 2 em 2 segundos, anota quem aparece na janela do Zoom. Falha aqui nunca derruba a gravação.
    private func lerNomes() {
        podeLerNomes = Tela.permitido
        guard gravando, podeLerNomes, !lendoTela, let id = gravador.id else { return }
        lendoTela = true
        let meu = meuNome, inicio = gravador.inicio
        Task {
            defer { lendoTela = false }
            guard let crua = try? await emSegundoPlano({ Tela.lerZoom(meu: meu) }), gravador.id == id, !crua.nomes.isEmpty else { return }
            let l = Tela.conferir(crua, conhecidos: Set(leituras.flatMap(\.l.nomes))), t = Date().timeIntervalSince(inicio)
            leituras.append((t, l))
            guard let d = Tela.linha(t, l) else { return }
            let u = Pastas.gravacoes.appendingPathComponent(id + ".tela")
            if let h = try? FileHandle(forWritingTo: u) { defer { try? h.close() }; _ = try? h.seekToEnd(); try? h.write(contentsOf: d) }
            else { FileManager.default.createFile(atPath: u.path, contents: d, attributes: [.posixPermissions: 0o600]) }
        }
    }
    func avisar(_ t: String) { aviso = t; notificar(t) }
    private func notificar(_ t: String) {
        let centro = UNUserNotificationCenter.current()
        centro.requestAuthorization(options: [.alert, .sound]) { ok, _ in
            guard ok else { return }
            let c = UNMutableNotificationContent(); c.title = APP; c.body = t
            centro.add(UNNotificationRequest(identifier: UUID().uuidString, content: c, trigger: nil))
        }
    }
    private func tique() {
        if gravando {
            let n = Int(Date().timeIntervalSince(gravador.inicio))
            aviso = String(format: "● Ouvindo há %02d:%02d:%02d", n / 3600, n / 60 % 60, n % 60)
        }
        if !gravando, let a = Motor.andamento {
            let n = Int(Date().timeIntervalSince(a.desde)), m = max(1, Int((a.segundos / 60).rounded()))
            aviso = String(format: "Transcrevendo há %d:%02d uma call de %d min. O texto aparece todo de uma vez no final.", n / 60, n % 60, m)
        }
        ticks += 1
        if ticks % 2 == 0 { lerNomes() }
        if ticks % 3 == 0 { procurarCall(); conferirOrigem() }
        if Date() >= tentarEnvio { enviar() }
        if !resumindo, Date() >= tentarResumo, let c = calls.first(where: { $0.status == "falta resumo" }) { resumir(c.id) }
    }
    /// Pergunta quando uma call começa. Quem começa a gravar é só o clique em "Gravar".
    private func procurarCall() {
        guard !detectando, !mudando, gravando ? autoIniciada : detectar else { return }
        detectando = true
        let jaEmCall = gravando || respondida || pergunta.aberta
        Task {
            defer { detectando = false }
            let app = try? await emSegundoPlano { Detector.callAtiva(jaEmCall: jaEmCall) }
            guard !mudando else { return }
            if gravando {
                guard autoIniciada else { return }
                if app != nil { semCallDesde = nil }
                else if let d = semCallDesde { if Date().timeIntervalSince(d) > 30 { alternar() } }
                else { semCallDesde = Date() }
                return
            }
            guard let app else { respondida = false; pergunta.fechar(); return }
            guard detectar, !respondida, !pergunta.aberta else { return }
            pergunta.mostrar(app) { [weak self] sim in
                guard let self else { return }
                self.respondida = true
                if sim && !self.gravando { self.comecarGravacao(app, auto: true) }
            }
        }
    }
    /// Gravação começada pelo botão antes de entrar na call: quando a call aparece, "manual" vira Zoom ou Meet.
    /// Só muda o registro: autoIniciada continua falso, então ela nunca para sozinha.
    private func conferirOrigem() {
        guard gravando, !autoIniciada, !mudando, !conferindo, gravador.origem == "manual", let id = gravador.id else { return }
        conferindo = true
        let participantes = !leituras.isEmpty
        Task {
            defer { conferindo = false }
            guard let app = try? await emSegundoPlano({ Detector.origemDoBotao(participantes: participantes) }), gravador.id == id else { return }
            gravador.trocarOrigem(app)
        }
    }
    func mudarLogin(_ ligar: Bool) {
        do { if ligar { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() } }
        catch { avisar("Não consegui mudar a abertura automática: \(error.localizedDescription)") }
        abrirNoLogin = SMAppService.mainApp.status == .enabled
    }
    func alternar() {
        guard !mudando else { return }
        guard gravando else { comecarGravacao("manual", auto: false); return }
        mudando = true
        Task {
            defer { mudando = false }
            sessao?.parar(); sessao = nil
            _ = await gravador.parar()
            gravando = false; autoIniciada = false; respondida = true // parou à mão no meio da call: não pergunta de novo
            avisar("Gravação encerrada. Transcrevendo…")
            tentarEnvio = .distantPast
        }
    }
    private func comecarGravacao(_ origem: String, auto: Bool) {
        guard !mudando else { return }
        mudando = true
        pergunta.fechar()
        Task {
            defer { mudando = false }
            do {
                // pelo botão, com uma call aberta: guarda de onde ela é
                var origem = origem
                if !auto, let app = try? await emSegundoPlano({ Detector.origemDoBotao(participantes: false) }) { origem = app }
                try await gravador.iniciar(origem: origem)
                gravando = true; autoIniciada = auto; semCallDesde = nil
                avisar("Ouvindo a call.")
                abrirVivo()
            } catch { avisar("Não consegui gravar: \(error.localizedDescription)") }
        }
    }
    // ---------- ao vivo ----------

    private func abrirVivo() {
        guard let id = gravador.id else { return }
        vivo = []; vivoPronto = false; leituras = []; aba = .aovivo
        let inicio = gravador.inicio, d = DateFormatter()
        d.dateFormat = "HH:mm:ss"
        do {
            sessao = try AoVivo(id: id, base: Pastas.gravacoes.appendingPathComponent(id), ativo: sugestoes) { m in
                Task { @MainActor [weak self] in
                    guard let self else { return }
                    let texto = s(m, "texto"), hora = d.string(from: (m["t"] as? Double).map { inicio.addingTimeInterval($0) } ?? Date())
                    switch s(m, "tipo") {
                    case "pronto": self.vivoPronto = true
                    case "bloco": if !texto.isEmpty { 
                        let t = m["t"] as? Double ?? 0
                        self.vivo.append(Vivo(quem: s(m, "canal") == "mic" ? "Você" : Tela.quemFalou(self.leituras, de: t, ate: t + 9), hora: hora, texto: texto))
                     }
                    case "sugestao": self.vivo.append(Vivo(quem: "Do seu histórico", hora: hora, texto: texto, fontes: m["fontes"] as? [String] ?? [], sugestao: true)); self.notificar(texto)
                    default: break
                    }
                }
            }
        } catch { avisar("Sem sessão ao vivo (a gravação continua): \(error.localizedDescription)") }
    }

    // ---------- plano de ação ----------

    func planejar(_ call: String) {
        guard planejando == nil else { return }
        planejando = call
        aviso = "Separando o trabalho da call por projeto…"
        Task {
            defer { planejando = nil }
            do {
                let p = try await emSegundoPlano { () -> PlanoDaCall in let p = try Planejador.planejar(call); try Planejador.guardar(p, call); return p }
                planos[call] = p
                if p.planos.isEmpty { aviso = "Análise pronta. Nenhum trabalho concreto para os seus projetos nesta call." }
                else {
                    avisar("Plano de ação pronto para aprovar: " + p.planos.map(\.projeto).joined(separator: ", ") + ".")
                    if !(aba == .plano && selecionada == call && NSApp.isActive) { popup.mostrar(call) }
                }
            } catch { avisar("Não consegui montar o plano: \(error.localizedDescription) Tente pela aba Plano.") }
        }
    }
    func mudarPlano(_ call: String, _ id: String, _ f: (inout Plano) -> Void) {
        guard var d = planos[call], let i = d.planos.firstIndex(where: { $0.id == id }) else { return }
        f(&d.planos[i]); planos[call] = d
        do { try Planejador.guardar(d, call) } catch { aviso = "Não consegui guardar o plano: \(error.localizedDescription)" }
    }
    /// Só daqui sai trabalho para um projeto, e só pelo clique em "Aprovar e iniciar".
    func aprovar(_ call: String, _ id: String) {
        guard let p = planos[call]?.planos.first(where: { $0.id == id }), p.situacao == .proposto || p.situacao == .falhou else { return }
        mudarPlano(call, id) { $0.situacao = .analisando; $0.erro = nil }
        Task {
            do {
                try await emSegundoPlano { try Planejador.analisar(p) }
                mudarPlano(call, id) { $0.situacao = .pronto }
                avisar("\(p.projeto): o plano técnico está pronto. Abrindo no Cursor para você confirmar a execução.")
                abrirNaIDE(call, id)
            } catch { mudarPlano(call, id) { $0.situacao = .falhou; $0.erro = error.localizedDescription } }
        }
    }
    /// Um projeto por vez: o link vai para a janela do Cursor que está na frente.
    func abrirNaIDE(_ call: String, _ id: String) {
        guard let p = planos[call]?.planos.first(where: { $0.id == id }) else { return }
        let anterior = filaIDE
        filaIDE = Task {
            await anterior?.value
            do { try await emSegundoPlano { try Planejador.abrirNaIDE(p) }; try? await Task.sleep(nanoseconds: 3_000_000_000) }
            catch { avisar(error.localizedDescription) }
        }
    }
    private func lerPlano(_ call: String) {
        guard planos[call] == nil, var d = Planejador.ler(call) else { return }
        for i in d.planos.indices where d.planos[i].situacao == .analisando { d.planos[i].situacao = .falhou; d.planos[i].erro = "o app fechou no meio da leitura." }
        planos[call] = d
    }

    private func enviar() {
        guard !enviando else { return }
        enviando = true
        let atual = gravador.id
        Task {
            defer { enviando = false }
            let vigilia = ProcessInfo.processInfo.beginActivity(options: [.userInitiated, .idleSystemSleepDisabled], reason: "Transcrevendo")
            defer { ProcessInfo.processInfo.endActivity(vigilia) }
            do {
                let ids = try await emSegundoPlano { try Pendentes.enviar(menos: atual) }
                tentarEnvio = Date().addingTimeInterval(2)
                if let u = ids.last { aviso = "Transcrição guardada."; await carregar(); await abrir(u) }
            } catch {
                tentarEnvio = Date().addingTimeInterval(300)
                avisar("A transcrição falhou; o áudio continua salvo no Mac e tento de novo em 5 minutos. \(error.localizedDescription)")
            }
        }
    }
    private func resumir(_ id: String) {
        resumindo = true
        aviso = "Transcrição guardada. Fazendo o resumo neste Mac…"
        Task {
            defer { resumindo = false }
            do {
                let r = try await emSegundoPlano { try Banco.resumir(id) }
                if r == "pronta" { avisar("Análise pronta."); lerPlano(id); if planos[id] == nil { planejar(id) } }
                await carregar()
                if selecionada == id { await abrir(id) }
            } catch {
                tentarResumo = Date().addingTimeInterval(600)
                avisar("A transcrição está guardada, mas o resumo não saiu. Tento de novo em 10 minutos. \(error.localizedDescription)")
            }
        }
    }
    func carregar() async {
        do {
            let d = try await emSegundoPlano { try Banco.rodar(["dados"]) }
            let l = try JSONSerialization.jsonObject(with: d) as? [Mapa] ?? []
            calls = l.map { Call(id: s($0, "id"), status: s($0, "status"), origem: s($0, "origem"), titulo: s($0, "titulo")) }
            if selecionada == nil, let p = calls.first { await abrir(p.id) }
        } catch { avisar("Falha ao abrir o banco: \(error.localizedDescription)") }
    }
    func abrir(_ id: String) async {
        selecionada = id
        lerPlano(id)
        do {
            let d = try await emSegundoPlano { try Banco.rodar(["dados", id]) }
            guard selecionada == id, let m = try JSONSerialization.jsonObject(with: d) as? Mapa else { return }
            let falas = (m["falas"] as? [Mapa] ?? []).enumerated().map { Fala(id: $0.offset, hora: s($0.element, "hora"), rotulo: s($0.element, "rotulo"), texto: s($0.element, "texto")) }
            let pessoas = (m["falantes"] as? [Mapa] ?? []).map { Pessoa(id: s($0, "rotulo"), nome: s($0, "nome"), origem: s($0, "origem"), segundos: $0["segundos"] as? Int ?? 0) }
            detalhe = Detalhe(id: id, status: s(m, "status"), titulo: s(m, "titulo"), resumo: s(m, "resumo"), origem: s(m, "origem"),
                              participantes: m["participantes"] as? [String] ?? [],
                              secoes: (m["secoes"] as? [Mapa] ?? []).map { Secao(id: s($0, "titulo"), linhas: $0["linhas"] as? [String] ?? []) },
                              pessoas: pessoas, falas: falas)
            nomes = Dictionary(uniqueKeysWithValues: pessoas.filter { $0.id != "Você" }.map { ($0.id, $0.nome) })
        } catch { avisar("Falha ao abrir a call: \(error.localizedDescription)") }
    }
    func salvarNomes() {
        guard let id = detalhe?.id, !salvando else { return }
        salvando = true; aviso = "Salvando nomes…"
        let mapa = nomes
        Task {
            defer { salvando = false }
            do {
                let corpo = try json(mapa)
                try await emSegundoPlano { _ = try Banco.rodar(["renomear", id], entrada: corpo) }
                tentarResumo = .distantPast; aviso = "Nomes salvos. Refazendo a análise…"
                await carregar(); await abrir(id)
            } catch { avisar("Não salvou os nomes: \(error.localizedDescription)") }
        }
    }
    func perguntar(_ q: String) {
        guard !q.isEmpty, !pensando else { return }
        let conversa = chat.suffix(16).map { "\($0.quem): \($0.texto)\n" }.joined()
        chat.append(Mensagem(quem: "Você", texto: q)); aba = .chat; pensando = true
        Task {
            defer { pensando = false }
            do { chat.append(Mensagem(quem: APP, texto: try await emSegundoPlano { try Claude.conversar(conversa: conversa, pergunta: q) })) }
            catch { chat.append(Mensagem(quem: "Não deu certo", texto: error.localizedDescription, erro: true)) }
        }
    }
}

struct Janela: View {
    @ObservedObject var e = Estado.unico
    @State private var pergunta = ""

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 14) {
                Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 48, height: 48).accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 3) {
                    Text(APP).font(.title2.bold()).foregroundColor(.white)
                    Text(verbatim: e.aviso).foregroundColor(Tema.fraco).lineLimit(2)
                }
                Spacer()
                Botao(texto: e.gravando ? "■  Parar gravação" : "●  Gravar call", fundo: e.gravando ? Tema.vermelho : Tema.roxo) { e.alternar() }
                    .disabled(e.mudando).keyboardShortcut("g", modifiers: [.command])
            }.padding(16).background(Tema.painel)
            HStack(alignment: .top, spacing: 18) { lista.frame(width: 260); conteudo }.padding([.horizontal, .top], 16)
            HStack(spacing: 28) {
                Toggle("Detectar Zoom e Meet", isOn: $e.detectar).help("Pergunta antes de gravar")
                Toggle("Abrir junto com o Mac", isOn: Binding(get: { e.abrirNoLogin }, set: { e.mudarLogin($0) }))
                Toggle("Sugestões ao vivo", isOn: $e.sugestoes).help("Avisa quando o assunto lembra algo de uma call antiga. Usa o seu Claude durante a call.")
                Spacer()
            }.toggleStyle(.switch).controlSize(.small).foregroundColor(Tema.fraco).padding(.horizontal, 16).padding(.vertical, 12)
        }
        .background(Tema.fundo).frame(minWidth: 860, minHeight: 560).preferredColorScheme(.dark)
    }

    var lista: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("Conversas").font(.headline).foregroundColor(.white)
            ScrollView {
                LazyVStack(spacing: 6) {
                    ForEach(e.calls) { c in
                        let sel = c.id == e.selecionada
                        Button { if e.aba == .chat || e.aba == .aovivo { e.aba = .analise }; Task { await e.abrir(c.id) } } label: {
                            HStack(alignment: .top, spacing: 10) {
                                Circle().fill(c.status == "pronta" ? Tema.verde : Tema.ambar).frame(width: 8, height: 8).padding(.top, 5)
                                VStack(alignment: .leading, spacing: 4) {
                                    Text(verbatim: c.titulo.isEmpty ? c.status : c.titulo).lineLimit(1).foregroundColor(sel ? Tema.tinta : .white)
                                    Text(verbatim: "\(quando(c.id))  ·  \(c.origem)").font(.caption).foregroundColor(sel ? Tema.tintaFraca : Tema.fraco)
                                }
                                Spacer(minLength: 0)
                            }.padding(10).background(sel ? Tema.papel : Tema.painel).clipShape(RoundedRectangle(cornerRadius: 10)).contentShape(Rectangle())
                        }.buttonStyle(.plain)
                    }
                }
            }
        }
    }

    var titulo: String {
        if e.aba == .chat { return "Pergunte ao \(APP)" }
        if e.aba == .aovivo { return e.gravando ? "Call em andamento" : "Ao vivo" }
        guard let d = e.detalhe else { return "Nenhuma call ainda" }
        return d.titulo.isEmpty ? "Falta o resumo" : d.titulo
    }
    var sub: String {
        if e.aba == .chat { return "Ele consulta todas as conversas guardadas" }
        if e.aba == .aovivo { return e.gravando ? "As falas aparecem poucos segundos depois de ditas" : "Acompanhe aqui a próxima call" }
        guard let d = e.detalhe else { return "Entre numa call e aperte Gravar." }
        return "\(quando(d.id))  ·  \(d.origem)" + (d.participantes.isEmpty ? "" : "  ·  na call: " + d.participantes.joined(separator: ", "))
    }

    var conteudo: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text(verbatim: titulo).font(.title3.bold()).foregroundColor(.white).lineLimit(1)
            Text(verbatim: sub).font(.callout).foregroundColor(Tema.fraco).lineLimit(1)
            HStack { ForEach(Aba.allCases, id: \.self) { a in Botao(texto: a.rawValue, fundo: e.aba == a ? Tema.roxo : Tema.cartao, pequeno: true) { e.aba = a } } }
            Group {
                switch e.aba {
                case .analise: analise
                case .transcricao: transcricao
                case .pessoas: pessoas
                case .plano: if let id = e.selecionada { ListaDePlanos(call: id) } else { vazio("O plano de ação aparece aqui depois da primeira call.") }
                case .aovivo: aoVivo
                case .chat: conversa
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
            .background(Tema.papel).clipShape(RoundedRectangle(cornerRadius: 12)).foregroundColor(Tema.tinta).environment(\.colorScheme, .light)
            HStack {
                TextField("", text: $pergunta, prompt: Text("Pergunte sobre suas conversas…").foregroundColor(Tema.tintaFraca)).textFieldStyle(.plain)
                    .foregroundColor(Tema.tinta).padding(11).background(Tema.papel).clipShape(RoundedRectangle(cornerRadius: 10))
                    .environment(\.colorScheme, .light).onSubmit(mandar).accessibilityLabel("Pergunta sobre suas calls")
                Botao(texto: "Enviar", fundo: Tema.roxo, acao: mandar).disabled(e.pensando)
            }
        }
    }
    func mandar() {
        let q = pergunta.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !q.isEmpty, !e.pensando else { return }
        pergunta = ""; e.perguntar(q)
    }
    func vazio(_ t: String) -> some View { Text(t).foregroundColor(Tema.tintaFraca).padding(18) }

    @ViewBuilder var analise: some View {
        if let d = e.detalhe {
            if d.status == "falta resumo" { vazio("A transcrição já está guardada (aba Transcrição). O resumo é feito neste Mac e aparece aqui quando terminar.") }
            else {
                ScrollView {
                    VStack(alignment: .leading, spacing: 8) {
                        cabeca("RESUMO"); Text(verbatim: d.resumo)
                        ForEach(d.secoes) { x in
                            cabeca(x.id.uppercased()).padding(.top, 10)
                            ForEach(Array(x.linhas.enumerated()), id: \.offset) { i in
                                HStack(alignment: .top) { Text("•"); Text(verbatim: i.element) }
                            }
                        }
                    }.textSelection(.enabled).lineSpacing(4).frame(maxWidth: .infinity, alignment: .leading).padding(18)
                }
            }
        } else { vazio("A análise aparece aqui depois da primeira call.") }
    }
    func cabeca(_ t: String) -> some View { Text(verbatim: t).font(.callout.bold()).foregroundColor(Tema.destaque) }

    @ViewBuilder var transcricao: some View {
        if let d = e.detalhe {
            let nomes = Dictionary(uniqueKeysWithValues: d.pessoas.map { ($0.id, $0.nome.isEmpty ? $0.id : $0.nome) })
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 12) {
                    ForEach(d.falas) { f in
                        VStack(alignment: .leading, spacing: 2) {
                            HStack {
                                Text(verbatim: nomes[f.rotulo] ?? f.rotulo).bold().foregroundColor(Tema.voz(f.rotulo))
                                Text(verbatim: f.hora).font(.caption).foregroundColor(Tema.tintaFraca)
                            }
                            Text(verbatim: f.texto).textSelection(.enabled)
                        }.frame(maxWidth: .infinity, alignment: .leading)
                    }
                }.padding(18)
            }.id(d.id)
        } else { vazio("A transcrição aparece aqui quando a call terminar.") }
    }

    @ViewBuilder var pessoas: some View {
        if let d = e.detalhe {
            ScrollView {
                VStack(alignment: .leading, spacing: 14) {
                    ForEach(d.pessoas) { p in
                        VStack(alignment: .leading, spacing: 5) {
                            Text(verbatim: "●  \(p.id)").bold().foregroundColor(Tema.voz(p.id))
                            Text(verbatim: "\(p.segundos / 60) min \(p.segundos % 60) s · \(origem(p))").font(.caption).foregroundColor(Tema.tintaFraca)
                            if p.id != "Você" {
                                TextField("Nome", text: Binding(get: { e.nomes[p.id] ?? "" }, set: { e.nomes[p.id] = String($0.prefix(60)) }))
                                    .textFieldStyle(.plain).padding(8).background(Tema.campo).clipShape(RoundedRectangle(cornerRadius: 8)).frame(maxWidth: 360)
                                    .accessibilityLabel("Nome de \(p.id)")
                            }
                        }
                    }
                    VStack(alignment: .leading, spacing: 5) {
                        Text("Seu nome no Zoom").font(.caption.bold()).foregroundColor(Tema.tintaFraca)
                        TextField("Seu nome no Zoom", text: $e.meuNome).textFieldStyle(.plain).padding(8).background(Tema.campo).clipShape(RoundedRectangle(cornerRadius: 8)).frame(maxWidth: 360)
                        Text("Igual ao que aparece na call, para não confundir você com os outros.").font(.caption).foregroundColor(Tema.tintaFraca)
                        if !e.podeLerNomes {
                            Text("Para ler os nomes sozinho, autorize o Makakin em Ajustes do Sistema > Privacidade e Segurança > Acessibilidade.").font(.caption).foregroundColor(Tema.alerta)
                            Botao(texto: "Autorizar leitura de nomes", fundo: Tema.tintaFraca, pequeno: true) { Tela.pedir() }
                        }
                    }
                    Botao(texto: "Salvar nomes e refazer a análise", fundo: Tema.roxo) { e.salvarNomes() }.disabled(e.salvando)
                }.frame(maxWidth: .infinity, alignment: .leading).padding(18)
            }
        } else { vazio("As pessoas da call aparecem aqui.") }
    }
    func origem(_ p: Pessoa) -> String {
        switch p.origem {
        case "tela": return "nome visto na call"
        case "conversa": return "nome dito na conversa"
        case "manual": return "nome dado por você"
        default: return p.id == "Você" ? "seu microfone" : "sem nome confirmado"
        }
    }

    var aoVivo: some View {
        ScrollViewReader { r in
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 12) {
                    if e.vivo.isEmpty {
                        Text(!e.gravando ? "Durante a call, as falas aparecem aqui conforme são transcritas.\nAs sugestões do histórico também, se estiverem ligadas."
                             : e.vivoPronto ? "Ouvindo… as falas aparecem aqui poucos segundos depois de ditas." : "Preparando a transcrição ao vivo…").foregroundColor(Tema.tintaFraca)
                    }
                    ForEach(e.vivo) { v in
                        let sugestao = v.sugestao
                        VStack(alignment: .leading, spacing: 2) {
                            HStack {
                                Text(verbatim: v.quem).bold().foregroundColor(sugestao ? Tema.alerta : v.quem == "Você" ? Tema.destaque : Tema.vozes[1])
                                Text(verbatim: v.hora).font(.caption).foregroundColor(Tema.tintaFraca)
                            }
                            Text(verbatim: v.texto).textSelection(.enabled)
                            if !v.fontes.isEmpty { Text(verbatim: v.fontes.joined(separator: "\n")).font(.caption).foregroundColor(Tema.tintaFraca) }
                        }.frame(maxWidth: .infinity, alignment: .leading).padding(sugestao ? 10 : 0).background(sugestao ? Tema.campo : .clear).clipShape(RoundedRectangle(cornerRadius: 8)).id(v.id)
                    }
                }.padding(18)
            }.onChange(of: e.vivo.count) { _ in if let u = e.vivo.last { r.scrollTo(u.id, anchor: .bottom) } }
        }
    }

    var conversa: some View {
        ScrollViewReader { r in
            ScrollView {
                VStack(alignment: .leading, spacing: 14) {
                    if e.chat.isEmpty { Text("Pergunte ou peça o que quiser na caixa abaixo. Por exemplo:\n\n- O que ficou para eu fazer esta semana?\n- Em qual call falamos de preço, e o que ficou decidido?").foregroundColor(Tema.tintaFraca) }
                    ForEach(e.chat) { m in
                        VStack(alignment: .leading, spacing: 3) {
                            Text(verbatim: m.quem).bold().foregroundColor(m.erro ? Tema.alerta : m.quem == APP ? Tema.vozes[1] : Tema.destaque)
                            Text(verbatim: m.texto).textSelection(.enabled)
                        }.id(m.id)
                    }
                    if e.pensando { Text("Consultando suas calls…").foregroundColor(Tema.tintaFraca) }
                }.frame(maxWidth: .infinity, alignment: .leading).padding(18)
            }.onChange(of: e.chat.count) { _ in if let u = e.chat.last { r.scrollTo(u.id, anchor: .top) } }
        }
    }
}

struct Botao: View {
    let texto: String, fundo: Color
    var pequeno = false
    let acao: () -> Void
    @Environment(\.isEnabled) private var ativo
    var body: some View {
        Button(action: acao) {
            Text(verbatim: texto).fontWeight(.semibold).foregroundColor(.white).padding(.horizontal, pequeno ? 14 : 22).padding(.vertical, pequeno ? 7 : 11)
                .background(fundo).clipShape(RoundedRectangle(cornerRadius: 10)).contentShape(Rectangle())
        }.buttonStyle(.plain).opacity(ativo ? 1 : 0.5)
    }
}

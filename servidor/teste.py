"""python3 teste.py  (roda no servidor, sem tocar no banco real)"""
import io
import json
import os
import sys
import tempfile

os.environ["ESCRIBA_DIR"] = tempfile.mkdtemp()
import escriba as e  # noqa: E402

s = lambda quem, ini, texto: {"falante": quem, "inicio": ini, "fim": ini + 4, "texto": texto}
outro = s("Pessoa 1", 10, "Vamos fechar o orçamento até sexta feira então.")
eco = s("Você", 10.3, "vamos fechar o orçamento até sexta-feira então")
minha = s("Você", 11, "Concordo, eu mando a planilha amanhã.")
depois = s("Você", 60, "Vamos fechar o orçamento até sexta feira então.")
assert e.sem_eco([outro, eco, minha, depois]) == [outro, minha, depois]

assert e.ler_json('```json\n{"titulo": "x"}\n```') == {"titulo": "x"}
assert e.ler_json("sem json") == {"resumo": "sem json"}
# horário do relógio, não o tempo de gravação (inclusive virando a hora numa call longa)
assert e.formatar("20261222-120000", [outro], {"Pessoa 1": "Ana"}).startswith("[12:00:10] Ana: ")
assert e.hora("20261222-233000", 3 * 3600 + 5) == "02:30:05"

for ruim in ("../x", "1; rm", "20261222-1200"):
    try:
        e.validar(ruim)
        raise AssertionError(ruim)
    except SystemExit:
        pass

c = e.db()
with c:
    c.execute("INSERT INTO calls(id, origem, status, titulo, resumo) VALUES('20261222-120000','Zoom','pronta','T','R')")
    c.execute("INSERT INTO insights VALUES('20261222-120000','tarefa','Ana: mandar')")
t = e.texto_resumo(c, e.achar(c))
assert "22/12 às 12:00" in t and "Ana: mandar" in t
# nomes: só com evidência repetida e coerente; o resto continua "Pessoa N"
seg = lambda quem, a, b: {"falante": quem, "inicio": a, "fim": b, "texto": "x"}
segs = [seg("Pessoa 1", 0, 10), seg("Pessoa 2", 10, 20), seg("Pessoa 3", 20, 30), seg("Você", 30, 40)]
telas = [{"t": t, "falando": "Ana"} for t in (1, 3, 5)]
telas += [{"t": t, "abertos": ["Bia"]} for t in (11, 13, 15)]
telas += [{"t": 21, "falando": "Caio"}, {"t": 23, "falando": "Duda"}, {"t": 31, "falando": "Ana"}]
assert e.nomear(segs, telas) == {"Pessoa 1": "Ana", "Pessoa 2": "Bia"}
assert e.nomear(segs, []) == {}
# a mesma pessoa separada em duas vozes: a tela mostra o mesmo nome nas duas, vira uma só
segs = [seg("Pessoa 1", 0, 10), seg("Pessoa 2", 10, 20), seg("Pessoa 3", 20, 30)]
telas = [{"t": t, "falando": "Ana"} for t in (1, 3, 5, 11, 13, 15)]
nomes = e.juntar(segs, e.nomear(segs, telas))
assert nomes == {"Pessoa 1": "Ana"} and [x["falante"] for x in segs] == ["Pessoa 1", "Pessoa 1", "Pessoa 3"]
# a leitura da janela demora: a hora volta para o momento da fala, sem exagerar quando houve um buraco
assert [round(x["t"], 1) for x in e.acertar_hora([{"t": 12}, {"t": 24}, {"t": 36}, {"t": 436}])] == [5, 17, 29, 420.6]
assert e.acertar_hora([]) == []
# leitura real do Zoom: conteúdo de vídeo, botões e robô de notas não são gente
tela = ('{"t":1,"nomes":["participants","chat","Davi","Davi\'s Fathom Notetaker","Video content Davi"],'
        '"abertos":["Davi","Video content Davi"],"falando":"Video content Davi"}')
assert e.ler_tela([tela, '{"t":2']) == [{"t": 1, "nomes": ["Davi"], "abertos": ["Davi"], "falando": "Davi"}]

with c:
    c.executemany("INSERT INTO segmentos VALUES('20261222-120000',?,?,?,'oi')", [(0, 5, "Pessoa 1"), (5, 9, "Você")])
e.renomear(c, "20261222-120000", {"Pessoa 1": "  Ana  Lima ", "Você": "x", "Pessoa 9": "y"})
v = e.ver(c, "20261222-120000")
assert [f["hora"] for f in v["falas"]] == ["12:00:00", "12:00:05"]
assert v["falantes"][0] == {"rotulo": "Pessoa 1", "nome": "Ana Lima", "origem": "manual", "segundos": 5}
assert e.nomes_de(c, "20261222-120000") == {"Pessoa 1": "Ana Lima"}
# busca e origem
t = [{"call": "20261201-100000", "titulo": "Campanha", "n": 1, "quem": ["Ana"], "texto": "Ana: o orçamento dos anúncios ficou em 20 mil"},
     {"call": "20261202-100000", "titulo": "Outra", "n": 1, "quem": [], "texto": "Você: o contrato do aluguel vence em março"}]
assert e.buscar(t, "quanto era o orçamento de anúncio?")[0] is t[0]
assert e.buscar(t, "vamos falar de orçamento", minimo=2) == []
assert e.buscar(t, "então gente vamos fazer isso") == []
assert e.com_fontes("Ficou 20 mil [1]. [7]", t) == ("Ficou 20 mil.", ["01/12 10:00 · Campanha · falas de Ana"])
dois = [t[0], dict(t[0], quem=["Bia"])]
assert e.com_fontes("x [1][2]", dois)[1] == ["01/12 10:00 · Campanha · falas de Ana, Bia"]
assert e.com_fontes("Não encontrei isso no histórico.", t)[1] == []
cid = "20261222-120000"
# a call chega já transcrita: guarda as falas, os nomes vistos na tela e deixa o resumo para o Claude do PC
tela = "\n".join('{"t": %d, "nomes": ["Rui"], "falando": "Rui"}' % t for t in (12, 14, 16))
pacote = json.dumps({"falas": [dict(outro, inicio=0, fim=20), eco, dict(minha, inicio=21, fim=25)], "tela": tela})


def com_entrada(texto, comando):
    padrao, sys.stdin = sys.stdin, io.StringIO(texto)
    try:
        e.main(comando)
    finally:
        sys.stdin = padrao


for _ in range(2):  # reenviar a mesma call não duplica nada
    com_entrada(pacote, ["guardar", "20261222-140000", "Zoom"])
    v = e.ver(c, "20261222-140000")
    assert v["status"] == e.SEM_RESUMO and v["origem"] == "Zoom" and v["participantes"] == ["Rui"]
    assert [(f["rotulo"], f["hora"]) for f in v["falas"]] == [("Pessoa 1", "14:00:00"), ("Você", "14:00:21")]
    assert v["falantes"][0]["nome"] == "Rui"
assert "transcrição está guardada" in e.texto_resumo(c, "20261222-140000")
try:
    com_entrada(pacote[:-30], ["guardar", "20261222-150000", "Zoom"])  # conexão caiu no meio: não guarda pela metade
    raise AssertionError
except ValueError:
    assert not c.execute("SELECT 1 FROM calls WHERE id='20261222-150000'").fetchone()
e.main(["apagar", "20261222-140000"])
with c:
    c.execute("UPDATE calls SET status=? WHERE id=?", (e.SEM_RESUMO, cid))
assert [t["n"] for t in e.passagens(c)] == [0, 2]  # já dá para buscar na transcrição sem resumo


def com_pc(linha, comando):
    """Roda um comando com o PC respondendo 'linha' ao pedido; devolve o que saiu, linha a linha."""
    entrada, saida = sys.stdin, sys.stdout
    sys.stdin, sys.stdout = io.StringIO(linha), io.StringIO()
    try:
        e.main(comando)
        return [json.loads(x) for x in sys.stdout.getvalue().splitlines()]
    finally:
        sys.stdin, sys.stdout = entrada, saida


def do_pc(**r):
    return json.dumps(dict(r, n=0), ensure_ascii=False) + "\n"


for ruim in ("", do_pc(erro="sem login"), do_pc(texto=" ")):  # app fechado ou Claude com problema: nada se perde
    try:
        com_pc(ruim, ["resumir", cid])
        raise AssertionError(ruim)
    except RuntimeError as erro:
        assert "não respondeu" in str(erro)
    assert e.situacao(c, cid) == e.SEM_RESUMO
pedido, fim = com_pc(do_pc(texto='{"titulo": "Novo", "resumo": "Falaram", "tarefas": ["Ana: ligar"]}'), ["resumir", cid])
assert pedido["tipo"] == "claude" and "[12:00:00] Ana Lima: oi" in pedido["entrada"] and "Dito" in pedido["sistema"]
assert fim == {"tipo": "resposta", "texto": "pronta"} and "Ana: ligar" in e.texto_resumo(c, cid)
# trocar um nome não transcreve de novo, só pede outro resumo; e um nome trocado no meio invalida o que estava sendo feito
com_entrada('{"Pessoa 1": "Bia"}', ["renomear", cid])
assert e.situacao(c, cid) == e.SEM_RESUMO
de_verdade = e.claude
e.claude = lambda *a: e.renomear(c, cid, {"Pessoa 1": "Caio"}) or '{"titulo": "Velho"}'
e.resumir(c, cid)
assert e.situacao(c, cid) == e.SEM_RESUMO and "Velho" not in str(e.ver(c, cid))
e.claude = de_verdade
# chat: o Claude do PC consulta o banco por SQL, só leitura
os.makedirs(e.VIVO, exist_ok=True)
with open(e.VIVO + "/20261222-160000.txt", "w", encoding="utf-8") as f:
    f.write("Outros: olá\nVocê: opa\n")
perguntas = ["SELECT data, hora, titulo FROM calls WHERE id='%s'" % cid, "SELECT hora, quem, texto FROM falas WHERE call_id='%s'" % cid,
             "SELECT tarefas FROM calls WHERE sem_acento(analise) LIKE '%novo%'", "SELECT texto FROM ao_vivo", "SELECT 1 WHERE 0",
             "DELETE FROM main.calls", "ATTACH '%s/novo.db' AS x" % e.DADOS, "SELECT * FROM nada", "PRAGMA query_only",
             "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM n) SELECT 'xxxxxxxxxx' FROM n"]
chamadas = [{"method": "initialize", "params": {"protocolVersion": "2025-06-18"}}, {"method": "tools/list"}, {"method": "x"}]
chamadas += [{"method": "tools/call", "params": {"name": "consultar", "arguments": {"sql": q}}} for q in perguntas]
linhas = [json.dumps({"jsonrpc": "2.0", "method": "notifications/initialized"})]
linhas += [json.dumps(dict(m, jsonrpc="2.0", id=i)) for i, m in enumerate(chamadas)]
r = com_pc("\n".join(linhas) + "\n", ["mcp"])
assert [x["id"] for x in r] == list(range(len(chamadas)))
assert r[0]["result"]["protocolVersion"] == "2025-06-18" and r[1]["result"]["tools"][0]["name"] == "consultar" and r[2]["error"]
textos = [(x["result"]["isError"], x["result"]["content"][0]["text"]) for x in r[3:]]
assert textos[0] == (False, "data | hora | titulo\n2026-12-22 | 12:00 | Novo")
assert textos[1] == (False, "hora | quem | texto\n12:00:00 | Caio | oi\n12:00:05 | Você | oi"), textos[1]
assert textos[2] == (False, "tarefas\nAna: ligar") and textos[3] == (False, "texto\nOutros: olá\nVocê: opa")
assert textos[4] == (False, "Nenhuma linha.")
assert all(erro for erro, _ in textos[5:9]) and not os.path.exists(e.DADOS + "/novo.db") and e.achar(c, cid) == cid
assert textos[9][1].endswith("LIMIT e OFFSET)") and len(textos[9][1]) < 2 * e.TETO
# sem fala, fica pronta sem precisar do Claude
com_entrada('{"falas": [], "tela": ""}', ["guardar", "20261222-130000", "Zoom"])
assert e.situacao(c, "20261222-130000") == "pronta"
print("ok")

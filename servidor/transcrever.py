"""Roda dentro do container, sem gravar nada em disco. 'call': recebe a gravação pela entrada e devolve as falas em
JSON pela saída; /audio é memória e some com o container. 'aovivo': blocos curtos durante a call."""
import json
import os
import queue
import sys
import threading
from concurrent.futures import ThreadPoolExecutor

import numpy as np
import onnxruntime
import sherpa_onnx
from faster_whisper import WhisperModel

from eco import sem_eco, tem_voz
from vozes import agrupar

SR = 16000
NUCLEOS = int(os.environ.get("NUCLEOS", 2))


def abrir(canal):
    """Só o pedaço em uso é convertido: call de 3 h gasta o mesmo que uma de 10 min, fora o áudio em si."""
    p = "/audio/%s.pcm" % canal
    if not os.path.exists(p) or os.path.getsize(p) < SR:  # < 0,5 s
        return None
    return np.memmap(p, dtype="<i2", mode="r", shape=(os.path.getsize(p) // 2,))


def onda(pcm):
    return pcm.astype(np.float32) / 32768


# saída do modelo de separação: ninguém, uma das 3 vozes da janela, ou duas ao mesmo tempo
COMBINACOES = np.array([[0, 0, 0], [1, 0, 0], [0, 1, 0], [0, 0, 1], [1, 1, 0], [1, 0, 1], [0, 1, 1]], bool)
JANELA = 10 * SR


def trechos(ativo, passo, pausa=0.5, minimo=0.3):
    """Quadros ligados -> [(início, fim)] em segundos, emendando pausas curtas e largando piscadas."""
    bordas = np.flatnonzero(np.diff(np.r_[0, ativo.astype(np.int8), 0])) * passo
    saida = []
    for ini, fim in zip(bordas[::2], bordas[1::2]):
        if saida and ini - saida[-1][1] < pausa:
            saida[-1][1] = fim
        else:
            saida.append([ini, fim])
    return [(i, f) for i, f in saida if f - i >= minimo]


def diarizar(pcm):
    """[(início, fim, pessoa)] da call inteira. Cada janela de 10 s separa até 3 vozes; a impressão de voz
    diz quais são a mesma pessoa ao longo da call."""
    opcoes = onnxruntime.SessionOptions()
    opcoes.intra_op_num_threads = NUCLEOS
    separador = onnxruntime.InferenceSession("/models/sherpa-onnx-pyannote-segmentation-3-0/model.onnx", opcoes)
    entrada = separador.get_inputs()[0].name
    extrator = sherpa_onnx.SpeakerEmbeddingExtractor(
        sherpa_onnx.SpeakerEmbeddingExtractorConfig(model="/models/embedding.onnx", num_threads=NUCLEOS))
    falas, impressoes, duracoes = [], [], []
    for ini in range(0, len(pcm), JANELA):
        som = onda(pcm[ini:ini + JANELA])
        if not tem_voz(som):
            continue
        som = np.pad(som, (0, JANELA - len(som)))
        ativos = COMBINACOES[separador.run(None, {entrada: som[None, None]})[0][0].argmax(axis=1)]
        passo = JANELA / SR / len(ativos)
        for voz in ativos.T:
            partes = trechos(voz, passo)
            if not partes:
                continue
            sozinho = np.repeat(voz & (ativos.sum(axis=1) == 1), JANELA // len(ativos) + 1)[:JANELA]
            fala = som[:len(sozinho)][sozinho]  # só onde ninguém fala junto
            impressao = [0.0] * extrator.dim
            if len(fala) >= SR // 2:
                s = extrator.create_stream()
                s.accept_waveform(SR, fala)
                s.input_finished()
                impressao = [round(float(v), 5) for v in extrator.compute(s)]
            falas.append([(round(ini / SR + i, 2), round(ini / SR + f, 2)) for i, f in partes])
            impressoes.append(impressao)
            duracoes.append(len(fala) / SR)
    if not falas:
        return []
    return sorted((i, f, int(p)) for partes, p in zip(falas, agrupar(impressoes, duracoes)) for i, f in partes)


def falante(inicio, fim, turnos):
    """Turno com maior sobreposição; sem sobreposição, o mais próximo."""
    if not turnos:
        return 0
    return max(turnos, key=lambda t: min(fim, t[1]) - max(inicio, t[0]))[2]


def blocos(pcm, tamanho=600 * SR, janela=30 * SR):
    """Limites de fatias de até 10 min, cortadas no ponto mais quieto."""
    ini = 0
    while len(pcm) - ini > tamanho:
        fim = ini + tamanho - janela
        quadros = np.abs(onda(pcm[fim:fim + janela // 1600 * 1600])).reshape(-1, 1600).sum(axis=1)
        corte = fim + int(quadros.argmin()) * 1600 + 800
        yield ini, corte
        ini = corte
    yield ini, len(pcm)


def transcrever(modelo, pcm, sistema=None):
    """Com 'sistema' (som dos outros), tira do microfone o que vazou da caixa de som."""
    saida = []
    for ini, fim in blocos(pcm):
        pedaco = onda(pcm[ini:fim])
        if sistema is not None:
            pedaco = sem_eco(pedaco, onda(sistema[ini:fim]))
        segs, _ = modelo.transcribe(pedaco, language=os.environ.get("IDIOMA") or None, vad_filter=True,
                                    word_timestamps=True, beam_size=2, condition_on_previous_text=False)
        t = ini / SR
        for s in segs:
            saida.append({"inicio": s.start + t, "fim": s.end + t, "texto": s.text,
                          "palavras": [(w.start + t, w.end + t, w.word) for w in s.words or []]})
    return saida


def ouvidas(falas, pcm):
    """No silêncio o Whisper inventa frases ("Legendas pela comunidade…"): só vale a fala que tem som
    por perto (1 s de folga: o horário das palavras não é exato)."""
    som = lambda s: np.abs(onda(pcm[max(0, int((s["inicio"] - 1) * SR)):int((s["fim"] + 1) * SR)])).max(initial=0) > 0.003
    return [s for s in falas if som(s) and "amara.org" not in s["texto"].lower()]


def aovivo():
    """Lê blocos 'canal nbytes\n<pcm>' da entrada e responde uma linha JSON por bloco."""
    modelo = WhisperModel("small", device="cpu", compute_type="int8", cpu_threads=NUCLEOS)
    entrada = sys.stdin.buffer
    print(json.dumps({"canal": "pronto"}), flush=True)
    fila = queue.Queue()

    def ler():
        for cabecalho in iter(entrada.readline, b""):
            canal, n = cabecalho.decode().split()
            caixa = queue.Queue()
            fila.put((canal, caixa))  # avisa que vem antes de o som terminar de chegar (internet lenta)
            dados = entrada.read(int(n))
            caixa.put(np.frombuffer(dados[:len(dados) // 2 * 2], dtype="<i2").astype(np.float32) / 32768)
        fila.put(("fim", None))

    threading.Thread(target=ler, daemon=True).start()
    proximo = None
    while True:
        canal, caixa = proximo or fila.get()
        proximo = None
        if canal == "fim":
            break
        audio = caixa.get()
        if canal == "mic":  # o app manda mic e, logo depois, o sistema do mesmo trecho (se teve som)
            try:
                proximo = fila.get(timeout=3)
            except queue.Empty:
                pass
            if proximo and proximo[0] == "sys":
                sistema = proximo[1].get()
                proximo[1].put(sistema)
                audio = sem_eco(audio, sistema)
        texto = ""
        if len(audio) >= SR // 2 and tem_voz(audio):
            segs, _ = modelo.transcribe(audio, language=os.environ.get("IDIOMA") or None, vad_filter=True,
                                        beam_size=1, condition_on_previous_text=False)
            texto = " ".join(s.text.strip() for s in segs)
        print(json.dumps({"canal": canal, "texto": texto}, ensure_ascii=False), flush=True)


def receber(entrada):
    """Lê 'canal nbytes\n<pcm>' até 'fim 0'. Gravação pela metade não é transcrita."""
    for cabecalho in iter(entrada.readline, b""):
        canal, n = cabecalho.decode().split()
        if canal == "fim":
            return
        if canal not in ("mic", "sys"):
            break
        falta = int(n)
        with open("/audio/%s.pcm" % canal, "wb") as f:
            while falta:
                dados = entrada.read(min(falta, 1 << 20))
                if not dados:
                    sys.exit("o áudio chegou incompleto")
                f.write(dados)
                falta -= len(dados)
    sys.exit("o áudio chegou incompleto")


def vigiar():
    """O PC mantém a entrada aberta até receber as falas: se ela fechar antes, ninguém espera mais por isto."""
    os.read(0, 1)
    os._exit(1)


def main():
    if sys.argv[1:] == ["aovivo"]:
        return aovivo()
    receber(sys.stdin.buffer)
    threading.Thread(target=vigiar, daemon=True).start()
    canais = {c: abrir(c) for c in ("mic", "sys")}
    modelo = WhisperModel("small", device="cpu", compute_type="int8", cpu_threads=max(1, NUCLEOS // 2), num_workers=2)
    with ThreadPoolExecutor(2) as dupla:  # microfone e sistema ao mesmo tempo
        brutos = {c: dupla.submit(transcrever, modelo, a, canais["sys"] if c == "mic" else None)
                  for c, a in canais.items() if a is not None}
        brutos = {c: f.result() for c, f in brutos.items()}
    del modelo
    brutos = {c: ouvidas(falas, canais[c]) for c, falas in brutos.items()}

    saida = [{"inicio": s["inicio"], "fim": s["fim"], "falante": "Você", "texto": s["texto"]}
             for s in brutos.get("mic", [])]
    if brutos.get("sys"):
        turnos = diarizar(canais["sys"])
        numeros = {}
        for s in brutos["sys"]:
            atual = None
            for ini, fim, palavra in s["palavras"]:
                quem = falante(ini, fim, turnos)
                nome = "Pessoa %d" % numeros.setdefault(quem, len(numeros) + 1)
                if atual and atual["falante"] == nome:
                    atual["fim"] = fim
                    atual["texto"] += palavra
                else:
                    atual = {"inicio": ini, "fim": fim, "falante": nome, "texto": palavra}
                    saida.append(atual)
    for s in saida:
        s["texto"] = s["texto"].strip()
    saida.sort(key=lambda s: s["inicio"])
    print(json.dumps(saida, ensure_ascii=False), flush=True)


if __name__ == "__main__":
    main()

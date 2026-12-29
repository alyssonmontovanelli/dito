"""Junta os turnos de fala da mesma pessoa, na call inteira, pela impressão de voz de cada turno."""
import numpy as np

# medido em 3 calls reais contra o nome que o Zoom mostrava
CORTE = 0.4        # semelhança média (cosseno) para duas vozes serem a mesma pessoa
CURTO = 1.5        # segundos: turno menor que isso tem impressão de voz ruim e não cria pessoa
MUITO = 0.03       # quem tem essa parte da fala é sempre uma pessoa
POUCO = 10         # segundos: quem fala pouco, mas mais que isso, só vira pessoa se a voz for diferente das outras


def _centros(N, dur, rotulos, quais):
    C = np.stack([(N[rotulos == k] * dur[rotulos == k][:, None]).sum(axis=0) for k in quais])
    return C / np.maximum(np.linalg.norm(C, axis=1, keepdims=True), 1e-9)


def _aglomerar(N, corte):
    """Junta de duas em duas as vozes mais parecidas, pela semelhança média, até nenhuma passar do corte."""
    n = len(N)
    S = N @ N.T
    np.fill_diagonal(S, -9)
    peso, rotulos = np.ones(n), np.arange(n)
    while n > 1:
        i, j = divmod(int(S.argmax()), n)
        if S[i, j] < corte:
            break
        S[i] = (S[i] * peso[i] + S[j] * peso[j]) / (peso[i] + peso[j])
        S[:, i] = S[i]
        S[j], S[:, j], S[i, i] = -9, -9, -9
        peso[i] += peso[j]
        rotulos[rotulos == j] = i
    return rotulos


def agrupar(impressoes, duracoes, corte=CORTE):
    """Uma pessoa (0, 1, 2…) por turno. Impressão zerada = turno curto demais para medir."""
    dur = np.asarray(duracoes, np.float32)
    E = np.asarray(impressoes, np.float32)
    tamanho = np.linalg.norm(E, axis=1, keepdims=True)
    N = E / np.maximum(tamanho, 1e-9)
    bons = np.where((dur >= CURTO) & (tamanho[:, 0] > 0))[0]
    if not len(bons):
        return np.zeros(len(dur), int)
    rotulos = _aglomerar(N[bons], corte)
    total = dur[bons].sum()
    soma = {k: dur[bons][rotulos == k].sum() for k in np.unique(rotulos)}
    ordem = sorted(soma, key=soma.get, reverse=True)
    C = _centros(N[bons], dur[bons], rotulos, ordem[:1])
    for k in ordem[1:]:  # o que não vira pessoa entra na voz mais parecida
        c = _centros(N[bons], dur[bons], rotulos, [k])
        if soma[k] >= MUITO * total or (soma[k] >= POUCO and (C @ c.T).max() < corte):
            C = np.concatenate([C, c])
    for _ in range(3):  # cada turno vai para a voz mais parecida e os centros se ajustam
        quem = (N[bons] @ C.T).argmax(axis=1)
        C = _centros(N[bons], dur[bons], quem, range(len(C)))
    todos = (N @ C.T).argmax(axis=1)
    for i in np.where(tamanho[:, 0] == 0)[0]:  # sem impressão: fica com quem falou logo antes
        todos[i] = todos[i - 1] if i else todos[bons[0]]
    return todos


if __name__ == "__main__":  # python vozes.py: autoteste com vozes sintéticas
    r = np.random.default_rng(1)
    pessoas = r.normal(0, 1, (3, 192))
    certo = r.integers(0, 3, 900)
    ruido = r.normal(0, 1.1, (900, 192))
    d = r.uniform(0.6, 8, 900)
    x = agrupar(pessoas[certo] + ruido, d)
    assert len(set(x)) == 3, "criou %d pessoas em vez de 3" % len(set(x))
    assert len({(a, b) for a, b in zip(x, certo)}) == 3, "misturou pessoas"
    # quem falou só 15 s numa call longa continua sendo outra pessoa, não some na voz de quem fala mais
    quarta = r.normal(0, 1, 192)
    y = agrupar(np.concatenate([pessoas[certo] + ruido, quarta + r.normal(0, 1.1, (5, 192))]), np.r_[d, [3] * 5])
    assert len(set(y)) == 4 and len(set(y[-5:])) == 1 and y[-1] not in y[:-5], "sumiu com quem fala pouco"
    assert (agrupar(np.zeros((4, 192)), [0.3] * 4) == 0).all()
    print("vozes ok")

"""Tira do microfone o som dos outros que vaza da caixa de som (quem não usa fone)."""
import numpy as np

SR = 16000
JAN, PASSO, TAPS = 1024, 256, 8  # filtro cobre ~190 ms de reverberação da sala


def _atraso(mic, sis):
    """Deslocamento (amostras) do som do sistema dentro do microfone, por correlação de fase. None = sem eco."""
    n = 2 * len(mic)
    x = np.fft.rfft(mic, n) * np.conj(np.fft.rfft(sis, n))
    f = np.fft.rfftfreq(n, 1 / SR)
    x[(f < 200) | (f > 4000)] = 0
    c = np.fft.irfft(x / (np.abs(x) + 1e-9), n)
    v = np.abs(np.r_[c[-SR:], c[:SR]])  # -1 s a +1 s
    i = int(v.argmax())
    return i - SR if v[i] > 10 * v.std() else None


def _stft(x):
    q = np.lib.stride_tricks.sliding_window_view(x, JAN)[::PASSO] * np.hanning(JAN + 1)[:-1]
    return np.fft.rfft(q, axis=1)


def _bloco(mic, sis, atraso):
    folga = PASSO * 2  # o filtro só olha para trás: adianta o sistema um pouco
    s = np.zeros_like(mic)
    d = atraso - folga
    a, b = max(0, d), min(len(mic), len(mic) + d)
    s[a:b] = sis[a - d:b - d]
    pad = JAN
    M = _stft(np.pad(mic, (pad, pad + PASSO)).astype(np.float64))
    S = _stft(np.pad(s, (pad, pad + PASSO)).astype(np.float64))
    atrasados = np.stack([np.pad(S, ((k, 0), (0, 0)))[:len(S)] for k in range(TAPS)], axis=2)  # t, f, taps
    X = atrasados.transpose(1, 0, 2)
    Y = M.T[:, :, None]
    peso = np.ones((X.shape[0], X.shape[1], 1))
    for _ in range(3):  # reponderado: onde você fala junto, o trecho pesa menos no ajuste do filtro
        XH = (X * peso).conj().transpose(0, 2, 1)
        R = XH @ X
        reg = 1e-3 * np.trace(R, axis1=1, axis2=2).real[:, None, None] / TAPS + 1e-9
        W = np.linalg.solve(R + reg * np.eye(TAPS), XH @ Y)
        E = Y - X @ W
        peso = 1 / (np.abs(E) ** 2 + 1e-3 * np.mean(np.abs(Y) ** 2, axis=1, keepdims=True) + 1e-9)
    eco, resto = np.abs((X @ W)[:, :, 0].T) ** 2, E[:, :, 0].T
    faixa = slice(int(200 * JAN / SR), int(4000 * JAN / SR))
    pr, pe = (np.convolve(p[:, faixa].sum(axis=1), np.ones(13) / 13, "same") for p in (np.abs(resto) ** 2, eco))
    # onde o sistema ainda não chegou (fim do bloco) vale o eco médio, com folga
    q = np.arange(len(pe)) * PASSO - pad
    pe = np.where((q < a) | (q + JAN > b), np.maximum(pe, 4 * pe.mean()), pe)
    # há voz sua onde sobra energia que o eco e o ruído de fundo não explicam
    fundo = min(np.percentile(pr, 10), 1e-5 * JAN * JAN / 8)
    voz = pr > np.maximum(pe, 8 * fundo)
    voz = np.convolve(voz, np.ones(19), "same") > 9        # tira piscadas
    voz = np.convolve(voz, np.ones(31), "same") > 0        # margem de ~250 ms
    resto = resto * voz[:, None]
    saida = np.zeros(len(mic) + 2 * pad + PASSO)
    for i, q in enumerate(np.fft.irfft(resto, JAN, axis=1)):
        saida[i * PASSO:i * PASSO + JAN] += q
    return (saida[pad:pad + len(mic)] / (JAN / PASSO / 2)).astype(np.float32)


def sem_eco(mic, sis, bloco=15 * SR):
    n = min(len(mic), len(sis))
    saida = mic.copy()
    for i in range(0, n, bloco):
        m, s = mic[i:min(i + bloco, n)], sis[i:min(i + bloco, n)]
        if len(m) < SR or np.abs(s).max() < 0.01:
            continue
        d = _atraso(m, s)
        if d is not None:
            saida[i:i + len(m)] = _bloco(m, s, d)
    return saida


def tem_voz(x):
    return bool(np.abs(x).max(initial=0) > 0.01)


if __name__ == "__main__":  # python eco.py: autoteste com som sintético
    r = np.random.default_rng(1)
    fala = lambda: (r.normal(0, 0.1, 15 * SR) * (np.sin(np.arange(15 * SR) / SR * 9) > 0)).astype(np.float32)
    sis, minha = fala(), fala()
    minha[:8 * SR] = 0
    sala = np.zeros(6400)
    sala[[4000, 4300, 5000]] = 0.1, 0.05, 0.02
    mic = np.convolve(sis, sala)[:len(sis)].astype(np.float32) + r.normal(0, 0.0005, len(sis)).astype(np.float32)
    assert np.abs(sem_eco(mic, sis)).max() < 0.01, "sobrou eco"
    limpo = sem_eco(mic + minha, sis)
    assert np.corrcoef(limpo[8 * SR:], minha[8 * SR:])[0, 1] > 0.95, "estragou a voz"
    assert np.array_equal(sem_eco(minha, np.zeros_like(minha)), minha)
    print("eco ok")
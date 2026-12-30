"""Roda o motor de servidor/ direto no Mac, sem Docker. O código do motor não muda: só os caminhos fixos do
container (/audio e /models) passam a apontar para uma pasta temporária e para a pasta dos modelos."""
import os
import shutil
import signal
import sys
import tempfile

AQUI = os.path.dirname(os.path.abspath(__file__))
SERVIDOR = os.environ.get("DITO_SERVIDOR") or os.path.join(os.path.dirname(AQUI), "servidor")
MODELOS = os.environ["DITO_MODELOS"]
os.environ.update(HF_HOME=MODELOS, HF_HUB_OFFLINE="1")
# O motor trata microfone e sistema em duas threads. No Mac, o OpenBLAS do numpy travava para sempre (exec_blas) quando
# as duas faziam contas juntas; com uma thread só ele não trava e a retirada do eco ainda fica mais rápida.
os.environ["OPENBLAS_NUM_THREADS"] = "1"
os.environ.setdefault("IDIOMA", "pt")
# num M4, 4 núcleos (os rápidos) foi melhor que 6: 9,8 s contra 12,1 s no mesmo áudio
os.environ.setdefault("NUCLEOS", str(min(4, os.cpu_count() or 2)))

audio = tempfile.mkdtemp(prefix="dito-audio-")
sair = os._exit


def limpar_e_sair(codigo):
    """O motor sai com os._exit quando o app fecha a conexão: o áudio temporário some também nesse caso."""
    shutil.rmtree(audio, ignore_errors=True)
    sair(codigo)


os._exit = limpar_e_sair
signal.signal(signal.SIGTERM, lambda *_: limpar_e_sair(1))
sys.path.insert(0, SERVIDOR)
caminho = os.path.join(SERVIDOR, "transcrever.py")
with open(caminho, encoding="utf-8") as f:
    fonte = f.read()
for velho, novo in (('"/audio/', repr(audio + "/")[:-1].replace("'", '"', 1)), ('"/models/', repr(MODELOS + "/")[:-1].replace("'", '"', 1))):
    if velho not in fonte:
        sys.exit("O motor mudou: %s não está mais em transcrever.py. Revise mac/motor_local.py." % velho)
    fonte = fonte.replace(velho, novo)
codigo = 0
try:
    exec(compile(fonte, caminho, "exec"), {"__name__": "__main__", "__file__": caminho})
    sys.stdout.flush()
except SystemExit as e:
    if e.code not in (None, 0):
        codigo = e.code if isinstance(e.code, int) else 1
        if not isinstance(e.code, int):
            print(e.code, file=sys.stderr, flush=True)
except BaseException:
    import traceback
    traceback.print_exc()
    codigo = 1
limpar_e_sair(codigo)

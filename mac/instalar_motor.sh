#!/bin/bash
# Instala o motor de transcrição neste Mac (sem Docker e sem servidor). Pode rodar de novo: só baixa o que falta.
set -euo pipefail
BASE="$HOME/Library/Application Support/Dito"
MODELOS="$BASE/modelos"
PY="$BASE/motor/bin/python"
command -v uv >/dev/null || { echo "Falta o uv: brew install uv"; exit 1; }
mkdir -p "$MODELOS"; chmod 700 "$BASE"
[ -x "$PY" ] || uv venv --python 3.11 "$BASE/motor"
# as mesmas versões de servidor/Dockerfile
uv pip install --python "$PY" faster-whisper==1.1.1 sherpa-onnx==1.12.40 "numpy<2" requests
HF_HOME="$MODELOS" "$PY" -c "from faster_whisper import WhisperModel; WhisperModel('small', device='cpu', compute_type='int8')"
LANCES="https://github.com/k2-fsa/sherpa-onnx/releases/download"
if [ ! -f "$MODELOS/sherpa-onnx-pyannote-segmentation-3-0/model.onnx" ]; then
  T=$(mktemp -d)
  curl -fL --retry 3 -o "$T/seg.tar.bz2" "$LANCES/speaker-segmentation-models/sherpa-onnx-pyannote-segmentation-3-0.tar.bz2"
  tar xjf "$T/seg.tar.bz2" -C "$MODELOS"; rm -r "$T"
fi
if [ ! -f "$MODELOS/embedding.onnx" ]; then
  curl -fL --retry 3 -o "$MODELOS/embedding.part" "$LANCES/speaker-recongition-models/nemo_en_titanet_small.onnx"
  mv "$MODELOS/embedding.part" "$MODELOS/embedding.onnx"
fi
echo "motor pronto"

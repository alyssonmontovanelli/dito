FROM python:3.11-slim
RUN pip install --no-cache-dir faster-whisper==1.1.1 sherpa-onnx==1.12.40 "numpy<2" requests
ENV HF_HOME=/models
RUN python -c "from faster_whisper import WhisperModel; WhisperModel('small', device='cpu', compute_type='int8')"
RUN python - <<'EOF'
import tarfile, urllib.request as u
base = "https://github.com/k2-fsa/sherpa-onnx/releases/download/"
u.urlretrieve(base + "speaker-segmentation-models/sherpa-onnx-pyannote-segmentation-3-0.tar.bz2", "/tmp/seg.tar.bz2")
tarfile.open("/tmp/seg.tar.bz2").extractall("/models")
u.urlretrieve(base + "speaker-recongition-models/nemo_en_titanet_small.onnx", "/models/embedding.onnx")
EOF
ENV HF_HUB_OFFLINE=1
COPY transcrever.py eco.py vozes.py /app/
ENTRYPOINT ["python", "/app/transcrever.py"]
# rótulo para uma limpeza automática de imagens do servidor saber que esta fica
LABEL escriba.manter=sim

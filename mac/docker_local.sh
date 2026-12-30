#!/bin/sh
# O comando "aovivo" do escriba.py chama "docker run … escriba-asr aovivo". Neste Mac o motor roda direto, sem Docker:
# este arquivo entra no PATH só desse comando, com o nome "docker", e traduz a chamada. O servidor não muda.
case "$1" in
  run) exec "$DITO_PYTHON" "$DITO_MOTOR" aovivo ;;
  rm) exit 0 ;;
esac
echo "comando não previsto: $1" >&2
exit 1

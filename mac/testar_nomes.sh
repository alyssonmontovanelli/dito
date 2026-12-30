#!/bin/bash
# Caminho completo dos nomes num banco de prova: leituras da janela -> app -> banco. Uso: mac/testar_nomes.sh [caminho do executável]
set -euo pipefail
cd "$(dirname "$0")"
D="${1:-$HOME/Applications/Dito.app/Contents/MacOS/Dito}"; T=$(mktemp -d); trap 'rm -r "$T"' EXIT
export PYTHONDONTWRITEBYTECODE=1
caso() { # nome, falas, leituras, esperado
  local p="$T/$1"; mkdir -p "$p/gravacoes"; local g="$p/gravacoes/20261216-120000"
  printf Zoom > "$g.origem"; head -c 64000 /dev/zero > "$g.mic.pcm"; cp "$g.mic.pcm" "$g.sys.pcm"; echo "$2" > "$g.falas"; printf '%b' "$3" > "$g.tela"
  DITO_DADOS="$p" "$D" --enviar > /dev/null
  local r; r=$(ESCRIBA_DIR="$p/banco" python3 ../servidor/escriba.py dados 20261216-120000 | python3 -c "import json,sys;print(','.join(f['rotulo']+'='+f['nome'] for f in json.load(sys.stdin)['falantes'] if f['rotulo']!='Você'))")
  [ "$r" = "$4" ] && echo "ok: $1" || { echo "ERRO em $1: $r (esperado $4)"; exit 1; }
}
EU='{"inicio":0.5,"fim":4,"falante":"Você","texto":"Oi, tudo bem?"}'; P1='{"inicio":5,"fim":7,"falante":"Pessoa 1","texto":"Tudo certo."}'; P2='{"inicio":9,"fim":12,"falante":"Pessoa 2","texto":"Por aqui também."}'
L=""; for t in 60 62 64 66; do L+="{\"t\":$t,\"nomes\":[\"Ana\"],\"abertos\":[\"Ana\"],\"falando\":null}\n"; done
M=""; for t in 60 62 64 66; do M+="{\"t\":$t,\"nomes\":[\"Ana\",\"Bia\"],\"abertos\":[\"Ana\",\"Bia\"],\"falando\":null}\n"; done
caso duas-pessoas "[$EU,$P1]" "$L" "Pessoa 1=Ana"
caso uma-janela-duas-vozes "[$EU,$P1,$P2]" "$L" "Pessoa 1=,Pessoa 2="
caso duas-pessoas-abertas "[$EU,$P1]" "$M" "Pessoa 1="

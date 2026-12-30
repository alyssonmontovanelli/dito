# Dito

App que grava calls, transcreve num servidor próprio e analisa com o Claude do computador. Windows em `app/` (C#), servidor em `servidor/` (Python).

- **Num Mac, ou em qualquer trabalho na versão de Mac:** leia `MAC.md` inteiro antes de escrever código e siga as etapas de lá.
- **Repositório compartilhado:** cada pessoa tem o próprio servidor e banco. No código, os servidores aparecem só pelos apelidos `dito-banco` e `dito-motor`, e nomes e calls de exemplo são inventados.
- **Depois de mudar `app/`:** `pwsh app\compilar.ps1`, com o Dito fechado. Compila e testa.
- **Depois de mudar `servidor/`:** publique com o comando do passo 4 do `README.md`, que só instala se os testes passarem.

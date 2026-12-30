# Dito

App que grava calls, transcreve num servidor próprio e analisa com o Claude do computador. Windows em `app/` (C#), servidor em `servidor/` (Python).

- **Na versão de Mac (`mac/`, Swift):** ela já existe e roda sem servidor. Leia `mac/README.md` e, em `MAC.md`, os contratos e as armadilhas antes de escrever código.
- **Da call ao plano de ação:** o método e as regras estão em `METODO.md`.
- **Repositório público:** cada pessoa tem o próprio servidor e banco. No código, os servidores aparecem só pelos apelidos `dito-banco` e `dito-motor`, e nomes e calls de exemplo são inventados.
- **Depois de mudar `app/`:** `pwsh app\compilar.ps1`, com o Dito fechado. Compila e testa.
- **Depois de mudar `mac/`:** `mac/compilar.sh`, com o Dito fechado. Depois rode `--provar-nomes` e `--provar-deteccao` no executável do app e `mac/testar_nomes.sh`.
- **Depois de mudar `servidor/`:** publique com o comando do passo 4 do `README.md`, que só instala se os testes passarem.

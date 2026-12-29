# Dito

App de Windows que grava as calls do Zoom e do Meet, transcreve separando quem falou, faz o resumo e responde perguntas sobre tudo o que já foi conversado. Só ouve: não entra na call e não fala.

Cada pessoa usa o próprio servidor, o próprio banco e a própria conta do Claude. Nada é compartilhado entre quem usa o Dito.

Este é o resumo, com a instalação. O manual de uso, com dicas e problemas comuns, está no [LEIA-ME.md](LEIA-ME.md).

## Onde roda cada parte

| Onde | O que faz | O que guarda |
|---|---|---|
| **PC** (app) | Grava a call. Faz o resumo, as sugestões e o chat com o Claude Code logado nele | O áudio, só até o banco confirmar que guardou o texto |
| **dito-motor** | Transcreve e separa as vozes | Nada: o áudio fica só na memória e some no fim |
| **dito-banco** | Guarda o banco e transcreve as falas ao vivo | Só texto: falas, horários, nomes, resumo e análise |

`dito-motor` e `dito-banco` são apelidos de SSH que você define no seu PC. Podem apontar para o mesmo servidor ou para dois.

Tudo se comunica por SSH. Nenhuma porta nova fica aberta na internet e nenhum servidor usa conta do Claude.

## Instalar do zero

Rode os comandos no **PowerShell 7**.

### 1. O que precisa ter

- **PC com Windows 11.** O app não roda em Mac nem em Linux.
- PowerShell 7 e Git: `winget install Microsoft.PowerShell Git.Git`. O compilador C# já vem no Windows.
- [Claude Code](https://claude.com/claude-code) instalado e logado na sua conta.
- **Um servidor Linux seu**, com Docker, Python 3 e acesso root por SSH. O motor usa até 6 GB de memória e 6 núcleos enquanto transcreve.

### 2. Ligar o PC ao servidor

Crie uma chave, se ainda não tiver. Deixe a senha da chave em branco, porque o app conecta sozinho.

```powershell
ssh-keygen -t ed25519
```

Autorize a chave no servidor, trocando `IP-DO-SERVIDOR`:

```powershell
Get-Content $HOME\.ssh\id_ed25519.pub | ssh root@IP-DO-SERVIDOR "mkdir -p ~/.ssh && cat >> ~/.ssh/authorized_keys"
```

Crie os apelidos, também trocando `IP-DO-SERVIDOR`:

```powershell
Add-Content $HOME\.ssh\config "`nHost dito-banco dito-motor`n  HostName IP-DO-SERVIDOR`n  User root"
```

Confira. Tem que responder com as duas versões, sem pedir senha:

```powershell
ssh dito-banco "docker --version && python3 --version"
```

Com dois servidores, faça um bloco `Host` para cada apelido e conecte uma vez em cada um.

### 3. Baixar o projeto

Escolha uma pasta fixa: o app roda dela e guarda ali as gravações que ainda não foram transcritas.

```powershell
git clone https://github.com/alyssonmontovanelli/dito.git $HOME\Dito
```

```powershell
cd $HOME\Dito
```

### 4. Preparar o servidor

**Banco e comandos.** Só instala se os testes passarem. O banco é criado vazio no primeiro uso.

```powershell
tar cf - -C servidor escriba.py teste.py transcrever.py vozes.py eco.py | ssh dito-banco 'd=$(mktemp -d) && tar xf - --no-same-owner -C $d && cd $d && python3 teste.py && install -m 755 escriba.py /usr/local/bin/escriba && echo publicado; rm -r $d'
```

**Motor de transcrição.** Baixa os modelos de voz e demora alguns minutos.

```powershell
tar cf - -C servidor Dockerfile transcrever.py vozes.py eco.py | ssh dito-motor docker build -t escriba-asr -
```

Com dois servidores, rode este último também em `dito-banco`, que usa a mesma imagem no ao vivo.

### 5. Compilar e abrir

```powershell
pwsh app\compilar.ps1
```

Isso cria o `Dito.exe` e o atalho **Dito** na área de trabalho.

## O caminho de uma call

1. O app percebe a call e pergunta se deve ouvir. Também dá para começar com **Gravar call** ou `Ctrl+Alt+G`.
2. Durante a call, as falas aparecem na aba **Ao vivo**.
3. No fim, o áudio vai para o `dito-motor` e a transcrição volta para o PC.
4. O PC manda o texto para o `dito-banco`. Depois da confirmação, apaga o áudio.
5. O PC faz o resumo e o guarda no `dito-banco`. Um balão avisa **"Análise pronta"**.

Se algo falhar no meio, o áudio continua no PC e o app tenta de novo.

## As abas

- **Análise:** resumo, decisões, tarefas, pontos importantes e insights.
- **Transcrição:** quem falou, o horário e a fala.
- **Pessoas:** troca "Pessoa 1" pelo nome certo e refaz a análise.
- **Ao vivo:** falas e sugestões da call em andamento.
- **Chat:** perguntas à IA, por texto ou por voz, sobre todas as calls. Ela só lê o banco, não altera nada.

## Atualizar

```powershell
git pull
```

Depois repita o passo 5 e, se algo em `servidor/` mudou, o passo 4. Antes de compilar, feche o Dito pelo ícone perto do relógio (**Sair**).

## Pastas

| Caminho | Conteúdo |
|---|---|
| `app/Janela.cs` | Janela, abas e controles visuais |
| `app/Dito.cs` | Claude, envio aos servidores, gravação e detecção da call |
| `app/AoVivo.cs`, `Audio.cs`, `Tela.cs` | Sessão ao vivo, captura de som e leitura dos nomes na janela da call |
| `servidor/escriba.py` | Banco, comandos e consulta do chat (roda no `dito-banco`) |
| `servidor/transcrever.py`, `vozes.py`, `eco.py` | Motor de transcrição (imagem Docker `escriba-asr`) |
| `servidor/teste.py` | Testes do servidor |

O projeto se chamava Escriba. No servidor, o comando, a pasta e a imagem ainda usam esse nome.

## O que não entra neste repositório

Gravações, transcrições, o banco, capturas de tela, endereços de servidor e a configuração do PC ficam fora. O `.gitignore` bloqueia os arquivos, e os endereços ficam só no `~/.ssh/config` de cada um.

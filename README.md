# Dito

App que grava suas calls do Zoom e do Meet, transcreve separando quem falou, faz o resumo e responde perguntas sobre tudo o que já foi conversado. Ele só ouve: não entra na call e não fala.

**Windows 11:** pronto para usar. **Mac:** ainda não tem app pronto; o Claude Code monta um seguindo um guia. Veja [No Mac](#no-mac).

![Janela do Dito com a análise de uma call: resumo, decisões e tarefas](docs/analise.png)

*As calls das fotos são inventadas.*

- [O que ele faz](#o-que-ele-faz)
- [Como funciona](#como-funciona)
- [Instalar do zero](#instalar-do-zero)
- [No Mac](#no-mac)
- [A primeira call](#a-primeira-call)
- [Se a instalação travar](#se-a-instalação-travar)
- [Privacidade](#privacidade)
- [Atualizar](#atualizar)
- [Para mexer no código](#para-mexer-no-código)

Dicas de uso e problemas do dia a dia estão no [manual (LEIA-ME.md)](LEIA-ME.md).

## O que ele faz

- **Percebe a call sozinho** e pergunta se deve ouvir. Também dá para começar com **Gravar call** ou `Ctrl+Alt+G`.
- **Análise:** resumo, decisões, tarefas com responsável, pontos importantes e insights.
- **Transcrição:** quem falou, o horário e a fala.
- **Pessoas:** troca "Pessoa 1" pelo nome certo e refaz a análise.
- **Ao vivo:** mostra o que está sendo dito durante a call. Com o **Modo ativo** ligado, avisa quando o assunto lembra algo de uma call antiga.
- **Chat:** responde perguntas sobre todas as calls, por texto ou por voz.

![Aba Chat respondendo quais decisões foram tomadas e o que ficou para o usuário](docs/chat.png)

## Como funciona

O trabalho se divide entre o seu PC e o seu servidor:

| Onde | O que faz | O que guarda |
|---|---|---|
| **PC** (app) | Grava a call. Faz o resumo, as sugestões e o chat com o Claude Code | O áudio, só até o banco confirmar que guardou o texto |
| **dito-motor** (servidor) | Transcreve e separa as vozes | Nada: o áudio fica só na memória e some no fim |
| **dito-banco** (servidor) | Guarda o banco e transcreve as falas ao vivo | Só texto: falas, horários, nomes, resumo e análise |

`dito-motor` e `dito-banco` são apelidos que você cria no passo 2. Os dois podem ser o mesmo servidor.

O caminho de uma call:

1. O PC grava o seu microfone e o som do computador.
2. No fim da call, o áudio vai para o `dito-motor` e a transcrição volta para o PC.
3. O PC manda o texto para o `dito-banco`. Depois da confirmação, apaga o áudio.
4. O Claude do PC faz o resumo, que também vai para o `dito-banco`. Um balão avisa **"Análise pronta"**.

Se algo falhar no meio, o áudio continua no PC e o app tenta de novo.

**Cada pessoa tem o seu.** Servidor, banco e conta do Claude são de quem instala. Uma instalação não enxerga as calls da outra.

## Instalar do zero

Rode todos os comandos no **PowerShell 7** do PC, um de cada vez.

### 1. O que precisa ter

**No PC**

- **Windows 11.** Se for um Mac, vá para [No Mac](#no-mac).
- **PowerShell 7.4 ou mais novo.** Abra o "PowerShell 7" pelo menu Iniciar, não o "Windows PowerShell".

  ```powershell
  winget install --id Microsoft.PowerShell -e
  ```

- **Git.** Depois de instalar, feche e abra o PowerShell.

  ```powershell
  winget install --id Git.Git -e
  ```

- **[Claude Code](https://claude.com/claude-code)**, com uma conta de plano pago.

  ```powershell
  irm https://claude.ai/install.ps1 | iex
  ```

  Feche e abra o PowerShell, rode `claude` uma vez e faça o login.

**No servidor**

- Um servidor Linux seu, com acesso root por SSH. Testado em Ubuntu 22.04, em processador Intel/AMD de 64 bits.
- 8 GB de memória ou mais. Ao transcrever, o motor usa até 6 GB e até 6 núcleos.
- Uns 5 GB de disco livre.
- Python 3 (já vem no Ubuntu) e Docker, que você confere no passo 2.

### 2. Ligar o PC ao servidor

Crie uma chave de acesso. Se já tiver o arquivo `id_ed25519` na pasta `.ssh`, pule. Quando pedir uma senha para a chave (*passphrase*), deixe em branco, porque o app conecta sozinho.

```powershell
ssh-keygen -t ed25519
```

Autorize a chave no servidor. Troque `IP-DO-SERVIDOR` pelo endereço dele. A senha do servidor é pedida só desta vez.

```powershell
Get-Content $HOME\.ssh\id_ed25519.pub | ssh root@IP-DO-SERVIDOR "mkdir -p ~/.ssh && cat >> ~/.ssh/authorized_keys"
```

Crie os apelidos, trocando de novo `IP-DO-SERVIDOR`:

```powershell
Add-Content $HOME\.ssh\config "`nHost dito-banco dito-motor`n  HostName IP-DO-SERVIDOR`n  User root"
```

Confira. Tem que mostrar a versão do Python e a do Docker, sem pedir senha:

```powershell
ssh dito-banco "python3 --version; docker --version"
```

Se faltar o Docker, instale e confira de novo:

```powershell
ssh dito-banco "curl -fsSL https://get.docker.com | sh"
```

<details>
<summary>Usando dois servidores</summary>

Vale a pena se o servidor do banco for pequeno. Autorize a chave nos dois e, no arquivo `.ssh\config`, deixe um bloco para cada apelido:

```
Host dito-banco
  HostName IP-DO-PRIMEIRO
  User root

Host dito-motor
  HostName IP-DO-SEGUNDO
  User root
```

Conecte uma vez em cada um (`ssh dito-banco` e `ssh dito-motor`) para o PC reconhecer os dois. No passo 4, monte o motor nos dois, porque o ao vivo roda no `dito-banco`.

</details>

### 3. Baixar o projeto

O repositório é privado: aceite antes o convite que chega por e-mail. O Git abre o navegador para você entrar no GitHub.

```powershell
git clone https://github.com/alyssonmontovanelli/dito.git $HOME\Dito
```

```powershell
cd $HOME\Dito
```

Não mude a pasta de lugar depois. O app roda dela e guarda ali as gravações que ainda não foram transcritas.

### 4. Preparar o servidor

**Banco e comandos.** Roda os testes no servidor e só instala se passarem. No fim aparece `publicado`. O banco começa vazio.

```powershell
tar cf - -C servidor escriba.py teste.py transcrever.py vozes.py eco.py | ssh dito-banco 'd=$(mktemp -d) && tar xf - --no-same-owner -C $d && cd $d && python3 teste.py && install -m 755 escriba.py /usr/local/bin/escriba && echo publicado; rm -r $d'
```

**Motor de transcrição.** Baixa os modelos de voz, então demora alguns minutos.

```powershell
tar cf - -C servidor Dockerfile transcrever.py vozes.py eco.py | ssh dito-motor docker build -t escriba-asr -
```

### 5. Compilar e abrir

O compilador já vem no Windows. No fim aparece `ok:` com o caminho do `Dito.exe`, e o atalho **Dito** surge na área de trabalho.

```powershell
pwsh app\compilar.ps1
```

Abra pelo atalho. Se aparecer **"Nenhuma call ainda"**, está tudo ligado. O app já vem ajustado para abrir junto com o Windows; para mudar, use a chave no rodapé da janela.

## No Mac

O app deste repositório é de Windows e não abre no Mac. A versão de Mac ainda precisa ser criada, e quem faz isso é o Claude Code, no seu próprio Mac, seguindo o guia [MAC.md](MAC.md). O servidor é o mesmo e não muda.

**Conte com alguns ajustes.** Esta versão ainda não foi testada em nenhum Mac. A gravação do som é a parte mais delicada, por isso o guia começa por ela.

**O que precisa ter**

- macOS 13 ou mais novo.
- Um servidor Linux seu, com os [requisitos do passo 1](#1-o-que-precisa-ter).
- Uma conta do Claude de plano pago.

**Como fazer.** Rode os comandos no Terminal, um de cada vez.

1. Instale as ferramentas da Apple e espere a janela de instalação terminar:

   ```bash
   xcode-select --install
   ```

2. Instale o Claude Code. Depois feche e abra o Terminal, rode `claude` e faça o login.

   ```bash
   curl -fsSL https://claude.ai/install.sh | bash
   ```

3. Crie uma chave de acesso, se ainda não tiver. Quando pedir uma senha para ela (*passphrase*), deixe em branco.

   ```bash
   ssh-keygen -t ed25519
   ```

4. Copie a chave e cole no GitHub, em [Settings → SSH and GPG keys](https://github.com/settings/keys) → **New SSH key**. Antes, aceite o convite do repositório.

   ```bash
   pbcopy < ~/.ssh/id_ed25519.pub
   ```

5. Baixe o projeto e abra o Claude Code dentro dele:

   ```bash
   git clone git@github.com:alyssonmontovanelli/dito.git ~/Dito
   ```

   ```bash
   cd ~/Dito && claude
   ```

6. Cole este pedido:

   ```text
   Leia o MAC.md inteiro e crie a versão de Mac do Dito. Faça uma etapa por vez, mostre o resultado do teste de cada uma antes de avançar e me peça logo no começo tudo o que só eu posso fazer.
   ```

Ele vai pedir o endereço do seu servidor, a permissão para gravar o som e uma call curta de teste no final.

## A primeira call

1. Abra o Dito e entre numa call curta de teste. Use fone de ouvido.
2. Responda **Sim** em "Ouvir e analisar?".
3. Confira se as falas aparecem na aba **Ao vivo**.
4. Saia da call e deixe o app aberto até o balão **"Análise pronta"**. Uma call de 46 minutos leva uns 12.
5. Na aba **Pessoas**, troque "Pessoa 1" pelo nome certo.
6. No **Chat**, pergunte: "o que ficou combinado na última call?".

## Se a instalação travar

| O que aparece | O que fazer |
|---|---|
| `Repository not found` no `git clone` | Aceite o convite do repositório e entre no GitHub com a conta que foi convidada |
| `Permission denied (publickey)` | A chave não foi autorizada, ou tem senha. Refaça o passo 2 |
| `Could not resolve hostname dito-banco` | Faltam os apelidos no arquivo `.ssh\config` (passo 2) |
| `Host key verification failed` | Rode `ssh dito-banco` uma vez e responda `yes` |
| `docker: command not found` | Instale o Docker (fim do passo 2) |
| `This does not look like a tar archive` | O PowerShell é antigo. Confira com `$PSVersionTable.PSVersion`: precisa ser 7.4 ou mais novo |
| `Unable to find image 'escriba-asr'` | Faltou montar o motor (passo 4) |
| "O Claude Code não foi encontrado neste PC" ou `Not logged in` | Instale o Claude Code (passo 1), rode `claude` e faça o login |

Problemas durante o uso estão no [manual](LEIA-ME.md#problemas-comuns).

## Privacidade

- **Áudio:** nunca é guardado em servidor. Sai do PC só para a memória do motor e é apagado do PC depois que o texto está salvo.
- **Texto:** fica no seu servidor, em `/opt/escriba/data/escriba.db`, que só o root lê.
- **Claude:** o texto das calls vai para a Anthropic, pela sua conta, para gerar o resumo e as respostas. O Chat só lê o banco: não altera nem apaga nada.
- **Rede:** tudo passa por SSH. O Dito não abre nenhuma porta no servidor.
- **Neste repositório:** não entram gravações, transcrições, banco, endereços nem configurações.

Avise as pessoas da call de que ela está sendo gravada.

## Atualizar

Feche o Dito pelo ícone perto do relógio (**Sair**) e, na pasta do projeto, baixe a versão nova:

```powershell
git pull
```

Depois repita o passo 4 e o passo 5. Suas calls continuam no banco.

## Para mexer no código

| Caminho | Conteúdo |
|---|---|
| `app/Janela.cs` | Janela, abas, controles visuais e testes do app |
| `app/Dito.cs` | Claude, envio aos servidores, gravação e detecção da call |
| `app/AoVivo.cs`, `Audio.cs`, `Tela.cs` | Sessão ao vivo, captura de som e leitura dos nomes na janela da call |
| `app/compilar.ps1` | Compila, testa e cria o atalho |
| `servidor/escriba.py` | Banco, comandos e consulta do chat (roda no `dito-banco`) |
| `servidor/transcrever.py`, `vozes.py`, `eco.py` | Motor de transcrição (imagem Docker `escriba-asr`) |
| `servidor/teste.py` | Testes do servidor, que rodam antes de cada publicação |
| `MAC.md` | Guia para a IA criar a versão de Mac: etapas, contratos com o servidor e armadilhas |
| `CLAUDE.md` | Instruções que o Claude Code lê sozinho ao abrir a pasta |

O projeto se chamava Escriba. No servidor, o comando, a pasta e a imagem ainda usam esse nome:

```powershell
ssh dito-banco escriba lista
```

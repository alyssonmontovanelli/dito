# Dito — manual de uso

Para instalar, veja o [README.md](README.md).

Só ouve e analisa (não fala e não entra na call). Grava o seu microfone e o áudio do computador e divide o trabalho:

- **dito-motor** (servidor) transcreve e separa as vozes. Não guarda nada: o áudio fica só na memória durante a transcrição.
- **dito-banco** (servidor) guarda o texto no banco (quem falou, horário, resumo) e transcreve as falas ao vivo durante a call.
- **este PC** faz o resumo, as respostas e as sugestões com o Claude logado aqui. O Dito não usa conta do Claude nos servidores.

## Como usar

1. Dê dois cliques em **Dito** na área de trabalho. Ele fica no ícone perto do relógio.
2. Entre na call. Aparece a pergunta "Ouvir e analisar?" — responda **Sim**. Sem detecção: **Gravar call** ou `Ctrl+Alt+G`.
3. Quando a call acaba, ele transcreve, guarda e faz o resumo. Um balão avisa **"Análise pronta"**.
   Deixe o app aberto até lá. Se fechar no meio, nada se perde: ele recomeça quando você abrir o Dito de novo.
4. `Ctrl+Alt+R` abre a última análise. Abas:
   - **Análise**: resumo, decisões, tarefas e responsáveis, pontos importantes, quem falou o quê, insights.
   - **Transcrição**: quem falou, o horário do relógio (ex.: 09:14:32) e a fala, com cor por pessoa.
   - **Pessoas**: troque "Pessoa 1" pelo nome certo e salve; a análise é refeita com o nome.
   - **Chat**: converse com a IA, que consulta o banco com todas as calls.
5. No **Chat**, escreva ou clique no microfone. Pergunte ou peça: "o que ficou para eu fazer esta semana?", "monte uma mensagem com as decisões da daily".
   Dá para continuar o assunto ("e só as da daily?"), e funciona durante a call. A resposta costuma levar de 10 a 30 s.
   A conversa some ao fechar o app. O chat só lê: não apaga nem altera nenhuma call.

## Durante a call

- **Modo ativo (sugestões)**: quando o assunto tem relação com algo que você já conversou, aparece um aviso no
  canto da tela com o resumo e a call de origem. No máximo um a cada 45 s; leva uns 30 s depois da fala.
- **Pergunta por voz**: clique no microfone, fale e clique em **Enviar** (`Esc` cancela). O trecho fica fora da
  transcrição, mas o Dito não silencia o Zoom/Meet: **fique no mudo lá**, senão os outros ouvem.
- A aba **Ao vivo** mostra quem está na call e o que é dito, em blocos de uns 15 s, junto com as sugestões, até você fechar o app. As respostas ficam na aba **Chat**, que também enxerga a call em andamento.
- O aviso do canto não aparece no compartilhamento de tela. A janela principal aparece.
- As sugestões buscam por palavras: se o assunto antigo foi dito com palavras totalmente diferentes, podem não achar.

Só o áudio é gravado, nunca vídeo ou imagem da tela.

## Para ele acertar os nomes

- **Zoom**: deixe a janela da reunião aberta (de preferência com o painel de participantes, `Alt+U`). No vídeo
  flutuante minimizado os nomes podem não aparecer.
- **Meet**: deixe a aba do Meet como aba ativa da janela dela.
- Ele só dá nome a uma voz quando há evidência repetida na tela ou quando o nome é dito na conversa. Na dúvida
  fica "Pessoa 1", "Pessoa 2"…

Outras dicas: use **fone de ouvido**; deixe o Zoom/Meet na saída de áudio padrão do Windows; **não deixe música
ou vídeo tocando**, porque entra como se fosse alguém da call.

## O que acontece com os dados

- O áudio sai do PC só para a memória do `dito-motor` (sem disco, sem log, sem rede no container) e some assim que a
  transcrição termina ou se a conexão cair. Lá ficam só o programa e o registro normal de acesso SSH, sem nada da call.
- O áudio só é apagado do PC depois que o `dito-banco` confirma que guardou o texto.
- Durante a call, trechos de poucos segundos vão para o `dito-banco` para aparecer no **Ao vivo**; também não são guardados.
- Da janela da call ele lê só nomes, quem está com o microfone aberto e quem está falando.
- Banco: `/opt/escriba/data/escriba.db` (só root lê). Nada fica exposto na internet: a comunicação é por SSH.
- O **texto** vai para a Anthropic para gerar a análise e responder no Chat, pelo Claude Code logado
  neste PC (consome o limite da sua assinatura).

## Pelo terminal

```
ssh dito-banco escriba lista
ssh dito-banco escriba resumo
ssh dito-banco escriba transcricao 20261222-000001
ssh dito-banco escriba apagar 20261222-000001
```

O número é a data e a hora em que a gravação começou (`AAAAMMDD-HHMMSS`). Sem ele, `resumo` e `transcricao` usam a última call.

## Problemas comuns

- **"O resumo não saiu"** (call em `falta resumo`): a transcrição está guardada e ele tenta de novo a cada 10 minutos com o
  app aberto. Se o motivo for `Not logged in`, abra um terminal **neste PC**, rode `claude` e depois `/login`.
- **"A transcrição falhou"**: o áudio continua em `gravacoes\` e ele tenta de novo a cada 5 minutos com o app aberto.
- **Demora**: uma call de 46 minutos leva uns 2 minutos para subir e uns 10 para transcrever.
- **As falas do Ao vivo atrasam**: depende da CPU que o provedor libera para o `dito-banco` (veja `st` alto no `top`). Não
  afeta a transcrição guardada.
- **"Faz 3 minutos que não ouço os outros"**: o Zoom/Meet saiu da saída de áudio padrão do Windows. O que for dito
  enquanto isso não é transcrito e não dá para recuperar depois.
- **"Unable to find image 'escriba-asr'"**: a imagem foi apagada no servidor. Refaça o motor de transcrição (passo 4 do
  [README.md](README.md)). Se o servidor tem uma limpeza automática de imagens do Docker, faça ela pular o rótulo `escriba.manter`.
- **"Could not resolve hostname dito-banco"** (ou `dito-motor`): faltam os apelidos no `~/.ssh/config` (passo 2 do README).
- **Nomes não aparecem**: com a call aberta, rode `.\Dito.exe --ler-call Zoom` (ou `Meet`) nesta pasta e veja
  `leitura-da-call.txt`: é o que ele enxerga. Apague o arquivo depois.
- **Recompilar o app**: `pwsh app\compilar.ps1`.

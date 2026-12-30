# Dito no Mac (Makakin)

Na tela o app se chama **Makakin**. O arquivo, a pasta de dados e o identificador continuam `Dito`, para o macOS não pedir as permissões de novo.

Versão de Mac que roda inteira neste computador: gravação, transcrição e banco. Não precisa de servidor nem de Docker. O texto das calls vai para a Anthropic pelo seu Claude Code, para o resumo e o chat.

Precisa de macOS 13 ou mais novo com Apple Silicon (testado num M4 com macOS 27), `xcode-select --install`, [uv](https://docs.astral.sh/uv/) e Claude Code com login feito.

## Instalar ou atualizar

```bash
mac/instalar_motor.sh   # uma vez; ocupa uns 800 MB
mac/compilar.sh         # cria ~/Applications/Dito.app (feche o Dito antes)
```

Na primeira gravação, autorize **Microfone** e **Gravação de Tela e Áudio do Sistema**. Depois feche e abra o app.

## Usar

Com o Dito aberto, ele percebe calls do Zoom e do Meet e pergunta se pode gravar. Nada é gravado sem o clique em **Gravar**. A gravação aprovada para sozinha uns 30 s depois do fim da call. Se responder **Agora não**, ele só volta a perguntar na próxima call. A detecção precisa do macOS 14 ou mais novo.

Também dá para usar **Gravar call** (`Cmd+G`) e **Parar gravação**, mesmo com a detecção ligada. A gravação começada pelo botão nunca para sozinha: serve de segurança se a detecção falhar. Ela é registrada como Zoom ou Meet mesmo que você esteja no mudo ou só entre na call depois. Fica "manual" quando nenhuma call aparece.

Deixe o app aberto até aparecer **Análise pronta**. Fechar a janela não encerra o app: ele fica na barra de menus.

**Ao vivo:** durante a gravação, as falas aparecem poucos segundos depois de ditas, como "Você" e "Outros", ou com o nome da pessoa quando o Zoom deixa claro quem fala (pelo menos 2 leituras da janela e 60% delas com o mesmo nome). **Sugestões ao vivo** avisa quando o assunto lembra uma call antiga e usa o seu Claude durante a call.

## Nomes no Zoom

Durante a gravação, o app lê na janela do Zoom os nomes dos participantes e quem está com o microfone aberto, e usa isso para trocar "Pessoa 1" pelo nome. Precisa da permissão de **Acessibilidade**. Na aba **Pessoas**, confira se **Seu nome no Zoom** está igual ao da call.

Com evidência fraca, a pessoa continua "Pessoa N". Isso é mais comum com várias pessoas de microfone aberto enquanto você compartilha a tela, porque aí o Zoom não mostra quem está falando. Testado com o Zoom 7.2 em inglês; os rótulos em português vieram dos textos do próprio Zoom.

O app não usa as notas nem a transcrição do Zoom. O que daria para fazer com elas está em [ZOOM-NOTAS.md](ZOOM-NOTAS.md).

## Plano de ação

Depois da análise, o app separa o trabalho combinado por projeto (pastas ou atalhos em `~/Developer` com `.git`, `AGENTS.md` ou `CLAUDE.md`; veja [como preparar](../METODO.md#preparar-os-projetos)) e abre um popup. Dá para editar e desmarcar tarefas. O mesmo plano fica na aba **Plano**.

1. **Aprovar e iniciar** roda o Claude Code dentro do repositório, só com ferramentas de leitura, e guarda o plano técnico. Dá para ler na aba **Plano**.
2. O Cursor abre no projeto com uma conversa nova e o pedido de execução pronto na caixa de mensagem. Escreva ali as suas respostas às perguntas do plano e envie. Precisa da extensão do Claude Code. Na primeira vez, o Cursor pergunta se a extensão pode abrir o link.
3. Nada é alterado no repositório antes de você enviar essa mensagem.

O projeto recebe só as tarefas aprovadas e as dúvidas do plano, nunca a transcrição.

Avise as pessoas da call de que ela está sendo gravada.

## Onde ficam os dados

Em `~/Library/Application Support/Dito`: `banco` (texto das calls), `planos`, `gravacoes` (áudio, só até o texto estar guardado), `motor`, `modelos` e `assinatura` (certificado local que mantém as permissões entre compilações).

## Ainda não tem

Pergunta por voz e leitura dos nomes no Meet.

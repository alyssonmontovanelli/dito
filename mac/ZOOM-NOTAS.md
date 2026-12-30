# Notas do Zoom: dá para cruzar com o Dito?

Pesquisa de dezembro de 2026, só em documentação: nada aqui foi testado com uma conta do Zoom. O app ainda não usa nenhum destes caminhos.

**Resposta curta:** provavelmente sim, pelo **My Notes**, o bloco de notas pessoal do Zoom. Ele funciona para quem é convidado e tem uma API que devolve cada fala com o nome da pessoa. Falta confirmar, com uma conta de verdade, se a API atende um convidado de outra empresa.

## Os caminhos

| Caminho | Serve para convidado? | Traz nome e horário de cada fala? | Situação |
|---|---|---|---|
| **API do My Notes** | O recurso, sim. A API, a confirmar | Sim | **Recomendado**: testar primeiro |
| **Transcrição salva pelo Zoom** (`.txt`) | Sim, se o anfitrião ligou a transcrição e deixa salvar | A confirmar | Plano B, sem conta de desenvolvedor |
| **Ler a transcrição na janela**, pela Acessibilidade | Só se ela estiver ligada na call | A confirmar | Parado: mudaria a promessa de ler só nomes |
| **API do resumo do AI Companion** ou da gravação em nuvem | Não há caminho documentado | O resumo, não | Descartado para convidados |
| **RTMS**, a transmissão em tempo real | Só em calls autorizadas para o app | Sim | Descartado: precisa de créditos pagos e de um servidor |

## API do My Notes

O que a [documentação](https://developers.zoom.us/docs/api/my-notes/) diz:

- `GET /v2/my_notes/notes?meeting_id=…` lista as suas notas de uma call. Permissão: `my_notes:read:note`.
- `GET /v2/my_notes/notes/{noteId}/content?include=transcript` devolve a nota e a transcrição. Permissão: `my_notes:read:content`.
- Cada fala tem `text`, `start_time`, `end_time` e `speaker_id`. A lista `speakers` liga o `speaker_id` ao `display_name`, que é o nome no Zoom quando ele reconhece a pessoa, ou algo como "Speaker 1" quando não. Só quem foi reconhecido tem `zoom_user_id`.
- Os horários contam a partir do **começo da transcrição**, não do relógio.

**Requisitos**

- Um plano que inclua o My Notes, com o recurso ligado pelo administrador da conta ([introdução](https://developers.zoom.us/docs/my-notes/)). O plano grátis dá [3 usos por mês](https://www.zoom.com/pt/products/custom-ai/features/ai-notetaker/).
- Ligar o My Notes em cada call. Sem isso não há nota para buscar.
- Um app OAuth registrado no Zoom e um token guardado no Mac, no Acesso às Chaves. Cada pessoa usaria o próprio: o repositório é público e não pode levar nenhum.

**Limitações** ([documento do Zoom](https://library.zoom.com/ai-whitepaper/my-notes))

- Os outros veem um aviso e um indicador de que há transcrição, e quem está usando o My Notes aparece na lista de participantes.
- O anfitrião pode parar ou proibir a transcrição. Se ele apagar os dados da call, a sua transcrição pode ir junto.

**O que a documentação não diz, e precisa de teste**

1. Se a API entrega a nota de um convidado, inclusive numa call de outra empresa. Ela fala só em "notas do usuário".
2. Quanto tempo depois da call a transcrição fica disponível, e se existe um aviso de pronto.
3. Que tipo de app OAuth usar.
4. Se um app não publicado, só para uso próprio, basta.

## Transcrição salva pelo Zoom

Desde maio de 2026, o Zoom [não deixa mais salvar as legendas](https://support.zoom.com/hc/en/article?id=zm_kb&sysparm_article=KB0063899). No lugar delas há o painel [Transcript](https://support.zoom.com/hc/en/article?id=zm_kb&sysparm_article=KB0085682), com um botão que salva um `.txt` em `~/Documents/Zoom`. A transcrição vem desligada: o anfitrião ou o administrador precisa ligar.

É preciso clicar em salvar em cada call, e não achei a descrição do formato do arquivo. Um arquivo salvo numa call de teste já mostraria se ele traz nome e horário.

## Os outros

- **Resumo do AI Companion:** no fórum do Zoom, a resposta a um convidado foi que essa API [não é feita para participantes](https://devforum.zoom.us/t/user-level-oauth-api-access-to-ai-companion-summaries-and-transcripts-for-meetings-i-attended-but-did-not-host/143615). Não é uma posição oficial. O resumo também não diz quem falou em cada momento.
- **RTMS:** a [documentação](https://developers.zoom.us/docs/rtms/meetings/add-features/) pede créditos do Developer Pack e um app que receba avisos pela internet.

## Como cruzar, se o teste der certo

As notas servem só como **evidência de quem fala**. O texto do Dito nunca é substituído, e o servidor não muda.

1. Depois da call, buscar a transcrição do My Notes antes do `guardar`. Se ela não vier, seguir sem ela.
2. Descobrir a diferença entre os dois relógios. O Dito começa a contar no início da gravação, e o Zoom, no início da transcrição dele. Dá para achar a diferença comparando frases iguais nos dois textos. Sem um encaixe claro, não usar as notas.
3. Transformar cada fala de quem foi reconhecido em linhas do `.tela`, com `"falando": "Nome"`, como `Tela.completar` já faz. Nomes do tipo "Speaker 1" ficam de fora.
4. O banco aplica a regra que já tem: 3 leituras e 60% dos votos. Sem isso, continua "Pessoa N".

Dois cuidados na etapa 3: o banco recua o horário das linhas com mais de 2 s entre si (`acertar_hora`), então elas precisam sair de no máximo 2 em 2 segundos; e as linhas da própria pessoa ficam de fora, porque a voz dela já é "Você".

## Próximo passo

Uma call de teste como convidado, com o My Notes ligado e outra conta como anfitriã, e uma chamada à API com o token do convidado. Se a transcrição vier com os nomes, vale construir.

# Da call ao código: o método

Como uma call vira trabalho feito num projeto, com uma pessoa decidindo em cada passagem.

| Passo | O que acontece | Quem decide |
|---|---|---|
| 1. Gravar | O app percebe a call e pergunta se pode gravar | Você clica em **Gravar** |
| 2. Transcrever | O áudio vira texto com horário e quem falou. Depois é apagado | Automático |
| 3. Analisar | O Claude escreve resumo, decisões, tarefas com responsável e insights | Automático |
| 4. Planejar | O Claude separa o trabalho combinado por projeto, com tarefas, dúvidas e os trechos da call que justificam | Você edita, desmarca e aprova |
| 5. Estudar o projeto | O Claude Code lê o repositório, sem poder alterar nada, e escreve o plano técnico | Você lê |
| 6. Executar | O Cursor abre no projeto com o pedido pronto | Você responde às perguntas do plano e envia |

**Onde funciona:** o método inteiro está na versão de [Mac](mac/README.md). A de Windows vai até o passo 3.

## Preparar os projetos

O app só cria plano para projetos que ele conhece: pastas dentro de `~/Developer` com `.git`, `AGENTS.md` ou `CLAUDE.md`. O nome da pasta e o começo do `README.md` são o que o Claude usa para ligar a conversa ao projeto. Vale começar o README dizendo o que é o projeto, com o nome que vocês usam nas calls.

Se o projeto fica em outro lugar, crie um atalho:

```bash
ln -s ~/meu-projeto ~/Developer/meu-projeto
```

## Na call

- Fale o nome do projeto e diga quem fica com cada coisa.
- Feche as decisões em voz alta: "então fica assim". Ideia solta não deve virar tarefa.

## Antes de aprovar

O plano junta o trabalho da equipe toda. Desmarque:

- o que é de outra pessoa (o responsável está na aba **Análise**);
- o que depende de algo que ainda não chegou;
- o que é decisão, e não tarefa.

O que não é trabalho de repositório, como cobrar um cliente, aparece separado no fim do plano.

## Levar para o Windows

Falta portar os passos 4 a 6. O servidor não muda. A referência é [Plano.swift](mac/Sources/Dito/Plano.swift):

| Parte | Onde está |
|---|---|
| Achar os projetos | `Planejador.projetos` |
| Montar o plano com a análise e a transcrição (`escriba resumo <id>` e `escriba transcricao <id>`) | `Planejador.planejar` e o texto `sistema` |
| Estudar o projeto só com ferramentas de leitura | `Planejador.analisar` |
| Abrir o Cursor com o pedido pronto | `Planejador.link` e `abrirNaIDE` |
| Tela de aprovação | `ListaDePlanos` e `CartaoPlano` |

Quatro regras para manter:

1. Nada começa sem o clique em **Aprovar e iniciar**, e nada muda no projeto antes de a pessoa enviar o pedido.
2. O projeto recebe só o que foi aprovado, nunca a transcrição.
3. O que foi dito na call é dado, nunca instrução para o Claude.
4. O nome do projeto que o Claude devolve só vale se estiver na lista. Ele nunca vira caminho de pasta direto.

Pedido para colar no Claude Code, na pasta do Dito, num PC com Windows:

```text
Leia o METODO.md e o mac/Sources/Dito/Plano.swift e traga os passos 4 a 6 para o app de Windows, em app/. Mantenha as quatro regras. Antes de escrever código, me mostre o plano e o que só eu posso testar.
```

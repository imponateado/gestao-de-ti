# Gestão de Serviços de TI

Um gerenciador de chamados (tarefas) para equipes de TI, com uma conversa interna em cada tarefa, e-mails que viram tarefas e login só por passkey.

Feito em ASP.NET Core 10 (MVC + Razor) com EF Core e SQLite. O visual é sóbrio e não usa framework de CSS nem build de front-end: só HTML gerado no servidor e alguns scripts genéricos.

Passo a passo de uso, tela por tela: [docs/tutorial.md](docs/tutorial.md).

## Funcionalidades

- **Hoje (tela inicial)**: o relatório do dia nas tarefas que você vê. Indicadores (abertas hoje, concluídas hoje, em andamento, vencem hoje, atrasadas, mensagens hoje e e-mails para revisar) e a linha do tempo de tudo o que aconteceu desde 00:00.
- **Início (resumo da semana)**: concluídos (comparado com a semana anterior), entregas no prazo, lead time médio, plano cumprido e carga de reuniões (do seu Planner), WIP e cards parados; gráficos de horas planejadas por dia e de entregas nas últimas 8 semanas; e o que pede atenção (atrasos, WIP alto, cards parados, feriados e ausências).
- **Tarefas**: título, status (Backlog, A fazer, Em andamento, Em revisão, Pausada, Concluída), importante (sim/não), responsável, projeto, triagem, sprint, data de abertura (fixa) e prazo. Passado o prazo sem concluir, a tarefa aparece como "Atrasada".
- **Conversa por tarefa**: mensagens assinadas por quem está logado, em texto puro, Markdown ou HTML (higienizado), com até 5 anexos por mensagem (dá para colar um print). Toda alteração na tarefa fica registrada na conversa como um evento automático. A conversa inteira pode ser exportada em JSON.
- **Tarefas relacionadas**: a relação vale nos dois sentidos e fica registrada nas duas conversas. Escrever `#0012` numa mensagem também relaciona as tarefas.
- **E-mails que viram tarefas**: cada pessoa conecta a própria conta Google ou Microsoft (OAuth2) e escolhe uma pasta (no Gmail, um marcador). A cada 5 minutos o sistema traz os e-mails novos para a aba E-mails, agrupados por conversa, para aprovar (vira tarefa, com os anexos) ou reprovar. Respostas de uma conversa que já é tarefa entram direto nela. Se você quiser, as mensagens escritas no sistema saem como resposta a todos no e-mail original.
- **Login só por passkey**: digital, rosto ou PIN do aparelho. Não existe senha. Quem não tem conta pede acesso e entra depois de aprovado. A primeira passkey é cadastrada por um link de acesso de uso único, válido por 48 horas.
- **Papéis e permissões**: cada papel marca o que pode em cada recurso (ver, criar, editar, excluir…). Administradores podem tudo, e só eles mexem em papéis. Ninguém consegue dar a outra pessoa mais poder do que tem.
- **Kanban**: as tarefas numa coluna por status, arrastando entre colunas (no celular, "Mover para…"). Filtra por projeto, responsável, sprint e só importantes; a coluna Concluída mostra só os últimos 14 dias. As mesmas tarefas filtradas também aparecem em Lista, Tabela, Calendário (pelo prazo), Gantt (da abertura ao prazo) e Atividade (os 50 eventos mais recentes), e saem numa planilha CSV que abre direto no Excel.
- **Matriz de Eisenhower**: as tarefas do Kanban em quatro quadrantes, importante × urgente (urgente vem da triagem).
- **Planner semanal**: cada pessoa planeja a própria semana em blocos, que podem repetir toda semana, se ligar a uma tarefa e ser marcados como feitos. As ausências de todos e os feriados aparecem no topo de cada dia. Quem tem a permissão "Ver o de todos" vê (só lê) o planner dos outros.
- **Ausências**: férias, folgas, viagens e licenças, por início e quantidade de dias.
- **Lembretes**: pessoais, com alarme no navegador, uma vez ou repetindo todo dia, em dias úteis ou toda semana; dá para adiar ou dispensar. Cada um vê só os próprios.
- **Cadastros**: pessoas, times, projetos, sprints, triagens (com cor), diretrizes (regras de trabalho que aparecem no topo das tarefas do projeto) e uma wiki em Markdown.
- **Excluir não apaga**: tudo tem exclusão lógica, ou seja, o registro some das telas mas continua no banco com a data e quem excluiu.
- **Listas**: toda tabela pode ser ordenada por coluna e filtrada por coluna, por valores e por busca. No celular as tabelas viram cartões.
- **Aparência**: dois estilos (DevBoard e Clássico), oito paletas claras e escuras e paletas criadas pelos próprios usuários.

## Arquitetura: tudo é um CRUD

O projeto segue uma **arquitetura orientada a recursos** (*Resource-Oriented Architecture*, ROA): cada coisa do sistema é um recurso, ou seja, uma tabela no banco com o seu CRUD (criar, ler, atualizar, excluir). As funcionalidades nascem dos relacionamentos entre essas tabelas.

- Uma funcionalidade nova começa pela pergunta "qual recurso é este e com quais outros ele se relaciona?", e não por uma camada de serviço ou por uma ação especial.
- Os controllers expõem só as ações de CRUD (`GET` para listar, `POST` para criar, `PUT` para editar, `DELETE` para excluir) sobre o recurso, em rotas como `/tarefas/{id}`.
- Quando algo não cabe nessas ações (aprovar, enviar, arquivar), o caminho é criar outro recurso para isso (uma "aprovação", uma "resposta"), não um verbo novo na rota. Por exemplo, uma mensagem na conversa é um `POST` em `/tarefas/{id}/mensagens`, e não uma ação "comentar".
- Os relacionamentos ficam no banco (chaves estrangeiras, tabelas de ligação) e as regras de negócio ficam próximas dos dados.

Algumas rotas antigas ainda são verbos (`/pessoas/{id}/aprovar`, `/emails/{id}/reprovar`, `/emails/{id}/restaurar`, `/emails/buscar`, `/sair`). São exceções conhecidas e não devem servir de modelo.

## Como rodar

Requisito: [SDK do .NET 10](https://dotnet.microsoft.com/download).

```sh
git clone <este repositório>
cd gsti/src/Gsti
cp .env.example .env
dotnet run
```

Abra http://localhost:8000. Use `localhost`, não `127.0.0.1`, porque a passkey só vale no endereço em que foi cadastrada.

Em desenvolvimento (`dotnet run`, que usa `ASPNETCORE_ENVIRONMENT=Development`), quem abre por `localhost` nesta mesma máquina entra sozinho como o primeiro administrador ativo, sem passkey. Acesso pela rede, por túnel ou por proxy continua pedindo passkey. Por isso, nunca rode em `Development` num servidor.

O banco (`database/database.sqlite`) é criado sozinho na primeira execução, já com os papéis e as triagens padrão. A `APP_KEY` também é gerada e gravada no `.env` se estiver vazia.

Para criar o primeiro acesso:

```sh
dotnet run -- gsti:admin voce@exemplo.com
```

O comando cria (ou promove) um administrador e mostra o link de acesso para cadastrar a passkey. Ele também serve como saída de emergência se o único administrador perder o aparelho.

Outros comandos:

```sh
dotnet run -- gsti:buscar-emails   # busca os e-mails agora (o site já faz isso a cada 5 minutos)
```

## Configuração

Tudo fica no `src/Gsti/.env`. Variáveis de ambiente de verdade têm prioridade sobre ele.

| Chave | Para quê |
| --- | --- |
| `APP_URL` | Endereço do sistema (padrão `http://localhost:8000`) |
| `APP_KEY` | Chave de criptografia dos tokens das contas de e-mail (gerada sozinha) |
| `APP_TIMEZONE` | Fuso horário (padrão `America/Sao_Paulo`) |
| `PASSKEYS_ENDERECOS_EXTRAS` | Outros endereços aceitos para as passkeys, separados por vírgula (ex.: `https://*.trycloudflare.com`) |
| `GSTI_ESTILO` | Estilo padrão: `devboard` ou `classico` |
| `GOOGLE_CLIENT_ID`, `GOOGLE_CLIENT_SECRET` | Aplicativo OAuth do Google (em branco, o Gmail não aparece) |
| `MICROSOFT_CLIENT_ID`, `MICROSOFT_CLIENT_SECRET`, `MICROSOFT_TENANT` | Aplicativo OAuth da Microsoft (em branco, o Outlook não aparece) |
| `DB_DATABASE` | Caminho do banco (padrão `database/database.sqlite`) |
| `STORAGE_PATH` | Pasta dos anexos (padrão `storage/app/private`) |

O banco, os anexos e o `.env` não vão para o repositório.

## Testes

```sh
dotnet test
```

São testes de integração com xUnit: cada um sobe o sistema com um banco SQLite em memória e respostas falsas no lugar das APIs do Google e da Microsoft.

## Vindo da versão em Laravel

O sistema começou em Laravel e foi reescrito em C#, mantendo as mesmas tabelas, o formato de criptografia dos tokens e o das passkeys. Para trazer os dados, basta copiar o `.env` (com a mesma `APP_KEY`), o `database/database.sqlite` e a pasta `storage/app/private` para dentro de `src/Gsti`.

## Licença

[MIT](LICENSE)

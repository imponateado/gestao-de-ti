# Gestão de Serviços de TI

Um gerenciador de chamados (tarefas) para equipes de TI, com uma conversa interna em cada tarefa, e-mails que viram tarefas e login por passkey (ou e-mail e senha).

Feito em ASP.NET Core 10 (MVC + Razor) com EF Core e SQLite. O visual é sóbrio e não usa framework de CSS nem build de front-end: só HTML gerado no servidor e alguns scripts genéricos.

Passo a passo de uso, tela por tela: [docs/tutorial.md](docs/tutorial.md).

## Funcionalidades

- **Início (tela inicial)**: no topo, o card **Hoje**, com os indicadores do dia que pedem ação (abertas hoje, concluídas hoje, vencem hoje, atrasadas e e-mails para revisar) e uma linha por tarefa com o saldo do dia (status de → para, aberta hoje, quantas mensagens). Abaixo, o resumo da semana: concluídos (comparado com a semana anterior), entregas no prazo, lead time médio, plano cumprido (do seu Planner), WIP e cards parados; gráficos de horas planejadas por dia e de entregas nas últimas 8 semanas; e o que pede atenção (atrasos, WIP alto, cards parados e feriados).
- **Kanban (as tarefas)**: título, status (Backlog, A fazer, Em andamento, Em revisão, Pausada, Concluída), importante, responsável, projeto, triagem, sprint, abertura (fixa), prazo, **tags** livres (separadas por vírgula) e **checklist** (itens marcados como feitos; o card mostra o progresso, como 2/5). As tarefas ficam numa coluna por status, arrastando entre colunas (no celular, "Mover para…"). Filtra por projeto, responsável, sprint, tag e só importantes; a coluna Concluída mostra só os últimos 14 dias. As mesmas tarefas aparecem em Lista, **Tabela** (a lista completa, com as concluídas antigas e filtro por coluna), Calendário (pelo prazo), Gantt (da abertura ao prazo, sempre mostrando o dia de hoje, com fins de semana sombreados) e Atividade (os 50 eventos mais recentes). A janela da tarefa tem **Cancelar**, exportar a conversa e **excluir** (para quem tem a permissão). Cada card tem **Enviar por e-mail**: manda os dados da tarefa (status, responsável, prazo, tags, checklist) e todo o histórico (mensagens e mudanças) para os endereços que você escrever, pela sua conta conectada em Configurações → Conexões; o envio fica registrado na conversa. Num card que veio de e-mail, ao mover (arrastando ou por "Mover para…") dá para marcar **Avisar por e-mail**: o sistema responde na conversa do e-mail de origem, para as pessoas dela, com o status novo, os dados e todas as mensagens. Passado o prazo sem concluir, a tarefa aparece como "Atrasada".
- **Relatórios**: no menu lateral, uma tela só para exportar: **CSV** e **PDF** do quadro Kanban e da sprint atual (qualquer outra sprint exporta pela página dela). O PDF abre a tela já com a impressão do navegador ("Salvar como PDF"); menu e botões não saem no papel.
- **Conversa por tarefa**: mensagens assinadas por quem está logado, em texto puro, Markdown ou HTML (higienizado), com até 5 anexos por mensagem (dá para colar um print). Toda alteração na tarefa (inclusive tags e checklist) fica registrada na conversa como um evento automático. A conversa inteira pode ser exportada em JSON.
- **Tarefas relacionadas**: a relação vale nos dois sentidos e fica registrada nas duas conversas. Escrever `#0012` numa mensagem também relaciona as tarefas.
- **E-mails que viram tarefas**: cada pessoa conecta a própria conta Google ou Microsoft (OAuth2) e escolhe uma pasta (no Gmail, um marcador). A cada 5 minutos o sistema traz os e-mails novos para a aba **Recebidos** do Kanban, agrupados por conversa, para aprovar (vira tarefa, com os anexos) ou reprovar. Respostas de uma conversa que já é tarefa entram direto nela. Se você quiser, as mensagens escritas no sistema saem como resposta a todos no e-mail original.
- **Login por passkey ou senha**: digital, rosto ou PIN do aparelho; quem não tem passkey entra com e-mail e senha. Quem não tem conta pede acesso e entra depois de aprovado. O primeiro acesso (passkey ou senha) é criado por um link de acesso de uso único, válido por 48 horas; esqueceu a senha, um administrador gera outro link.
- **Sprints**: o cadastro de sprints (nome, objetivo e datas livres), com a situação pelas datas e quantas tarefas estão concluídas; a tarefa entra pelo campo Sprint. Cada sprint tem uma página para apresentar: uma linha por pessoa, com as tarefas dela nesta sprint e na próxima, mais os **itens** da sprint (o que não é tarefa do Kanban, cada um com um status: Parado, Pausado, Em andamento, Feito ou um escrito por você). Os itens aparecem para quem monta a sprint e para quem foi incluído nela. CSV e "Imprimir / salvar PDF" na própria página.
- **Matriz de Eisenhower**: uma aba do Kanban (para gestores) com as tarefas filtradas em quatro quadrantes, importante × urgente. As duas caixas "Importante" e "Urgente" da tarefa decidem o quadrante; arrastar o card para outro quadrante marca ou desmarca as caixas.
- **Planner semanal**: cada pessoa planeja a própria semana em blocos, que podem repetir toda semana, se ligar a uma tarefa e ser marcados como feitos. Os feriados aparecem no topo de cada dia. Quem tem a permissão "Ver o de todos" vê (só lê) o planner dos outros.
- **Lembretes**: pessoais, com alarme no navegador, uma vez ou repetindo todo dia, em dias úteis ou toda semana; dá para adiar ou dispensar. Cada um vê só os próprios.
- **Post-its**: um mural de anotações livres, sem data, em quatro cores. Cada pessoa vê e mexe só nos próprios.
- **Cadastros**: pessoas e times (na mesma aba, em subabas), projetos, diretrizes (regras de trabalho que aparecem no topo das tarefas do projeto) e uma wiki em Markdown.
- **Configurações**: aparência, passkeys, senha, **chaves de acesso para IAs de terceiros**, conexões de e-mail, **perfis** e **triagens** (com cor).
- **Perfis e permissões**: cada perfil marca o que pode em cada recurso (ver, criar, editar, excluir…). Administradores podem tudo, e só eles criam e excluem perfis. Ninguém consegue dar a outra pessoa mais poder do que tem. (No banco e nas rotas o perfil continua se chamando `papel`, por compatibilidade com a versão em Laravel.)
- **Excluir não apaga**: tudo tem exclusão lógica, ou seja, o registro some das telas mas continua no banco com a data e quem excluiu.
- **Listas**: toda tabela pode ser ordenada por coluna e filtrada por coluna, por valores e por busca. No celular as tabelas viram cartões.
- **Aparência**: dois estilos (DevBoard e Clássico), oito paletas claras e escuras e paletas criadas pelos próprios usuários. O menu mostra os grupos (Trabalho, Planejamento, Cadastros, Conta) nos dois estilos.
- **Acessibilidade**: textos com contraste AA também nas cores de status do DevBoard, foco visível em todos os campos, alvos de toque de pelo menos 28px nos controles da sprint e da checklist, e o seletor de status que só salva sozinho com mouse ou toque (pelo teclado aparece um botão Salvar).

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

O banco (`database/database.sqlite`) é criado sozinho na primeira execução, já com os perfis e as triagens padrão. A `APP_KEY` também é gerada e gravada no `.env` se estiver vazia.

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

## Backup

Em **Configurações → Backup** (só administradores), **Exportar backup** baixa um `.tar.zst` com o banco, os anexos e o `.env`, que é tudo o que não está no repositório. **Importar backup** troca os dados atuais pelos do arquivo e, antes, guarda o que havia em `antes-de-importar-<data>.tar.zst`, na pasta do banco (apague os antigos quando não precisar mais deles).

Além disso, o sistema faz um **backup automático por dia, à meia-noite** (no fuso de `APP_TIMEZONE`), em `BkpGTI/gsti-<data>.tar.zst`, na pasta acima da do sistema. Se ele estiver desligado nessa hora, o backup do dia sai quando ele subir. Os antigos não são apagados sozinhos: acompanhe o espaço em disco e copie-os para outra máquina de vez em quando.

- O arquivo contém a `APP_KEY` e os segredos do `.env` sem criptografia: guarde-o em lugar seguro.
- `DB_DATABASE` e `STORAGE_PATH` são de cada máquina: ao importar, valem os que já estão nela.
- Depois de importar, reinicie o sistema para `APP_URL`, `APP_TIMEZONE` e `GSTI_ESTILO` valerem.
- Sem o sistema no ar, dá para restaurar à mão: apague `database/database.sqlite-wal` e `-shm`, se existirem, e rode `tar --zstd -xf gsti-<data>.tar.zst` dentro de `src/Gsti`.

## Testes

```sh
dotnet test
```

São testes de integração com xUnit: cada um sobe o sistema com um banco SQLite em memória e respostas falsas no lugar das APIs do Google e da Microsoft.

## Vindo da versão em Laravel

O sistema começou em Laravel e foi reescrito em C#, mantendo as mesmas tabelas, o formato de criptografia dos tokens e o das passkeys. Para trazer os dados, basta copiar o `.env` (com a mesma `APP_KEY`), o `database/database.sqlite` e a pasta `storage/app/private` para dentro de `src/Gsti`.

## Licença

[AGPLv3](LICENSE)

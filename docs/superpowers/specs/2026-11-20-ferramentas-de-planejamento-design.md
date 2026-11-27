# Ferramentas de planejamento: Kanban, Eisenhower, Planner, Ausências e Lembretes

Data: 2026-11-20 · Branch: `Lucas-Branch`

## Intenção

O gsti hoje tem tarefas numa lista. O dono quer controlar o trabalho visualmente e planejar a semana:

- **Kanban** no estilo do Jira, para ver o andamento das tarefas por coluna e mover arrastando.
- **Matriz Eisenhower**, só para gestores, ligada ao Kanban (as mesmas tarefas), para decidir o que fazer agora, agendar, delegar ou eliminar.
- **Planner semanal**: cada pessoa planeja a própria semana em blocos de horário.
- **Ausências**: períodos longos (férias, viagens, folgas) cadastrados pela quantidade de dias, visíveis no planner de todos.
- **Lembretes**: um alarme (o "sininho") que toca na hora com o conteúdo que a pessoa precisa lembrar.
- **Quem vê o quê**: administradores e gestores escolhem, por papel, o que os outros podem ver e fazer em cada ferramenta.

Referência visual: as capturas enviadas (planner escuro com colunas por dia, quadro com 6 colunas, matriz 2×2, lista de lembretes).

## Objetivos

1. Kanban em `/kanban` com as colunas Backlog, A fazer, Em andamento, Em revisão, Pausada, Concluída; arrastar um card muda o status da tarefa.
2. Eisenhower em `/eisenhower` com os quatro quadrantes; arrastar um card entre quadrantes muda a importância/urgência da tarefa.
3. Planner em `/planner` com a semana (seg–dom), navegação entre semanas, blocos arrastáveis entre dias, ausências no topo de cada dia.
4. Ausências em `/ausencias` (CRUD), por pessoa, com início e quantidade de dias.
5. Lembretes em `/lembretes` (CRUD), com alarme sonoro e notificação do navegador na hora marcada.
6. Permissões de cada ferramenta na matriz de papéis; gestores também podem editar papéis, sem ultrapassar o próprio papel.

## Não objetivos

- Push com o site fechado (service worker, servidor de push). O alarme toca enquanto o gsti estiver aberto numa aba.
- Post-its, Roadmap e a tela Início das capturas: não foram pedidos.
- Kanban por projeto com colunas configuráveis. As colunas são fixas, iguais aos status.
- Gantt, Calendário, Atividade, "Visualização" das abas do Jira.
- Sincronizar o planner com Google/Outlook Calendar.

## Antiobjetivos

- Duas fontes de verdade: o Kanban, a lista e a matriz nunca podem discordar sobre uma tarefa.
- Ninguém vê tarefas que não pode ver hoje: todas as telas novas passam por `TarefasVisiveisPara`.
- Um gestor dar a alguém mais poder do que tem.
- Biblioteca de front-end, npm ou bundler (regra do projeto).

## Restrições

- Arquitetura orientada a recursos: cada coisa é uma tabela com CRUD; rotas são substantivos.
- Sem migrations do EF: tabelas e colunas novas vão também para `AtualizarBancoExistente()` (SQL à mão, idempotente).
- Exclusão lógica (`IExclusaoLogica`) em blocos, ausências e lembretes.
- Toda mudança de campo da tarefa vira evento na conversa (`RegistrarEvento`).
- pt-BR em identificadores, textos e mensagens.
- Os dois estilos visuais (`classico` e `devboard`) precisam funcionar.
- Drag and drop sempre (pedido do dono), com alternativa por teclado/botão para acessibilidade.

## Abordagens consideradas

**A (escolhida pelo dono): o Kanban e a Eisenhower são outras formas de ver as tarefas que já existem.** Os status viram as 6 colunas e a tarefa ganha o campo `importante`. Um dado só; tudo sempre bate. Custo: mudar a lista de status e migrar "Aberta" → "A fazer".

**B: cards separados das tarefas.** Não mexe nas tarefas, mas duplica o conceito e desliga a matriz do resto. Descartada.

## Desenho

### Tarefa

- `Tarefa.StatusPossiveis` = `Backlog, A fazer, Em andamento, Em revisão, Pausada, Concluída`. Padrão de uma tarefa nova: `A fazer`.
- Banco existente: `update tarefas set status = 'A fazer' where status = 'Aberta'`. Tarefas vindas de e-mail e o restante do código que usa "Aberta" passam a usar "A fazer".
- Coluna nova `importante` (inteiro 0/1, padrão 0) em `tarefas`; campo no formulário da tarefa; mudança vira evento.
- **Urgente** (calculado, não guardado): a triagem da tarefa está marcada como urgente. *Decisão minha:* o prazo não entra na conta, para que arrastar na matriz tenha sempre um efeito previsível.
- *Decisão minha:* `triagens` ganha a coluna `urgente` (0/1, caixa no cadastro de Triagem), marcada em Emergência, Muito urgente e Urgente. Assim renomear uma triagem não quebra a matriz.
- *Decisão minha:* `PUT /tarefas/{id}` vindo em JSON aplica só os campos presentes (atualização parcial), para o arrastar mandar só `status` ou `importante`/`triagem_id`. O formulário HTML continua mandando tudo, como hoje.

### Kanban (`GET /kanban`, permissão `kanban.ver`)

- Uma coluna por status, com contador e "Nenhum card" quando vazia; rolagem horizontal como na captura.
- *Decisão minha:* a coluna Concluída mostra só as concluídas nos últimos 14 dias (pela data do último evento de status).
- Card: número, título, cor da triagem, responsável (avatar), prazo (vermelho se atrasada), marca de importante.
- Filtros rápidos: projeto, responsável, sprint (no servidor, via query string).
- Legenda da triagem no topo.
- Arrastar um card para outra coluna faz `PUT /tarefas/{id}` só com `status` (JSON) e exige `tarefas.editar`. Sem a permissão, os cards não são arrastáveis.
- Clicar no card abre a tarefa.
- Acessibilidade: cada card tem um menu "Mover para…" que faz o mesmo PUT.

### Eisenhower (`GET /eisenhower`, permissão `eisenhower.ver`, marcada só no papel Gestor)

- Quadrantes: Q1 Fazer agora (importante + urgente), Q2 Agendar (importante, não urgente), Q3 Delegar (urgente, não importante), Q4 Eliminar (nem um nem outro). Só tarefas não concluídas.
- Arrastar entre quadrantes faz `PUT /tarefas/{id}` com `importante` e, se a urgência mudou, `triagem_id`: entrar em urgente define a triagem "Urgente" (ou, se ela não existir, a primeira marcada como urgente); sair de urgente define "Não urgente" (ou a primeira não urgente). Sem triagem do tipo de destino, a urgência não muda e a tela avisa. Eventos registrados como em qualquer edição.
- Mesma alternativa "Mover para…".

### Planner (`GET /planner?semana=YYYY-MM-DD`, permissão `planner.ver`)

- Recurso **BlocoDoPlanner** (tabela `blocos_planner`): `pessoa_id`, `titulo`, `observacao?`, `data`, `hora?`, `duracao_minutos`, `repetir_semanalmente` (bool), `concluido_em?` (lista de datas concluídas em JSON, para blocos repetidos), `tarefa_id?` (opcional), exclusão lógica.
- *Decisão minha:* bloco repetido é uma série só: `data` é a primeira ocorrência, a série não tem fim, e editar, mover ou excluir vale para a série inteira. Concluir é por ocorrência (`concluido_em`).
- *Decisão minha:* feriados nacionais calculados no código (datas fixas + Carnaval, Sexta-feira Santa e Corpus Christi a partir da Páscoa), sem tabela nem API. Feriado local fica para depois.
- A semana mostra seg–dom; cada dia: dia/mês, total de horas e itens, barra de progresso, feriado/ausência no topo, blocos ordenados por hora.
- Cabeçalho: semana anterior/próxima/atual, "Nova ausência", "Novo bloco", resumo (horas planejadas, blocos concluídos).
- Arrastar um bloco para outro dia faz `PUT /planner/blocos/{id}` com a nova `data` (em bloco repetido, move a série inteira para o novo dia da semana).
- Concluir um bloco: `POST /planner/blocos/{id}/conclusoes` com a data; desmarcar: `DELETE`. (Recurso "conclusão", seguindo a regra de não criar verbos.)
- Cada pessoa vê e edita só os próprios blocos. Com `planner.ver_todos` aparece um seletor de pessoa para ver (só leitura) o planner dos outros.

### Ausências (`/ausencias`, permissões `ausencias.ver`, `ausencias.criar`, `ausencias.editar`, `ausencias.excluir`)

- Recurso **Ausencia** (tabela `ausencias`): `pessoa_id`, `tipo` (Férias, Folga, Viagem, Licença, Outro), `inicio`, `dias`, `observacao?`, exclusão lógica. `Fim` é calculado (`inicio + dias - 1`).
- Formulário com início e quantidade de dias (mostra a data final calculada).
- No planner, cada dia mostra as ausências que o cobrem, agrupadas por tipo ("Férias da equipe: André, Rafael").
- Quem não tem `ausencias.criar` pode cadastrar só as próprias? *Decisão minha:* não; sem a permissão não cadastra nenhuma. Padrão: todos criam/editam; excluir fica com o Gestor.

### Lembretes (`/lembretes`, permissão `lembretes.usar`)

- Recurso **Lembrete** (tabela `lembretes`): `pessoa_id`, `titulo`, `conteudo?`, `quando` (data e hora da primeira vez), `repetir` (nunca, diário, dias úteis, semanal), `tocado_ate?` (a última ocorrência dispensada), `adiado_ate?`, exclusão lógica. Pessoais: cada um vê só os seus.
- *Decisão minha:* a próxima ocorrência é a primeira depois de `tocado_ate`; adiar grava só `adiado_ate` (a série não muda de horário). Dispensar é `PUT /lembretes/{id}` com `tocado_ate`, sem tabela de toques.
- Lista com a próxima ocorrência ("Segunda, 09:05"), título e conteúdo.
- Alarme: `lembretes.js` carrega no layout para quem tem a permissão, busca `GET /lembretes/proximos` (JSON) a cada minuto e, na hora, toca um som curto (Web Audio, sem arquivo) e mostra uma notificação do navegador (pede permissão na primeira vez) e um aviso dentro da página com "Dispensar" e "Adiar 10 min".
- Dispensar e adiar: `PUT /lembretes/{id}` com `tocado_ate` ou `adiado_ate`.
- Ícone de sino no topo com o número de lembretes de hoje.

### Permissões e papéis

- Grupos novos em `Papel.PermissoesExistentes`: Kanban (`ver`), Eisenhower (`ver`), Planner (`ver`, `ver_todos`), Ausências (`ver`, `criar`, `editar`, `excluir`), Lembretes (`usar`).
- `Papel.Padrao` ganha: `kanban.ver`, `planner.ver`, `ausencias.ver`, `ausencias.criar`, `ausencias.editar`, `lembretes.usar`. O Gestor ganha também `eisenhower.ver`, `planner.ver_todos`, `ausencias.excluir`.
- Bancos existentes: backfill em `AtualizarBancoExistente()` (todos os papéis ganham o padrão; quem tem `tarefas.ver_todas` ganha os de gestor).
- **Gestores editam papéis:** permissão nova `papeis.editar` (marcada no Gestor) troca o `Pode("administrar")` de criar/editar papéis. Excluir papel continua só administrador. Ao salvar, quem não é administrador só consegue marcar permissões que o próprio papel tem, e não edita o próprio papel nem papéis mais fortes que o seu (`PodeAtribuir`).

### Menu

- Novo grupo "Planejamento" no menu lateral: Kanban, Eisenhower, Planner, Ausências, Lembretes; cada item aparece só com a permissão.

### Design system e botão dia/noite

- O design system do dono (PDF "Design Sistem": primária `#1B354B`…`#4686BC`, secundária `#5B7088`, status sucesso/erro/aviso, Roboto, botões com estados padrão/hover/pressionado/desabilitado/carregando, ícones Lucide/Heroicons) **já é o estilo DevBoard** (`devboard.css`, mesmas escalas `--p-*`, `--s-*`, `--ok-*`, `--er-*`, `--wa-*`). Ele vira o layout principal: o DevBoard continua o estilo padrão, e todas as telas novas usam só os papéis do DevBoard (`--bg`, `--surface`, `--fg`, `--accent`, `--btn`, `--line`…), nunca cores soltas. Os outros temas ficam (pedido do dono): o estilo Clássico, as oito paletas e as aparências criadas por usuários continuam em Configurações → Aparência, e as telas novas funcionam com todos eles.
- **Botão dia/noite** no topo da página (ícone de sol no escuro, lua no claro, `aria-label` "Mudar para o tema claro/escuro"). Clicar troca `data-tema` no `<html>` na hora e salva a escolha da pessoa.
- *Decisão minha:* coluna nova `tema` em `pessoas` (`claro`, `escuro` ou nulo = segue o sistema). `Pessoa.Tema()` usa ela primeiro e só depois a aparência/paleta. Salvar é um `PUT` em JSON no recurso de preferências da própria pessoa (o mesmo onde hoje se grava estilo e paleta). Nas telas de visitante (entrar, pedir acesso) o botão guarda a escolha no `localStorage`.
- A troca de tema anima só cor de fundo e texto (≈180 ms, `--ease`), e respeita `prefers-reduced-motion`.

### Revisão de layout (impeccable + Emil Kowalski), aplicada aos rascunhos

- Cards e blocos usam a sombra do DevBoard (`--shadow-card`), sem borda lateral colorida (proibida pelo impeccable); ausência e feriado são etiquetas com fundo suave (`--wa-soft`, `--ok-soft`), nunca barra à esquerda.
- Eisenhower com eixos rotulados (Urgente / Não urgente; Importante / Não importante) e uma frase de ação por quadrante, sem cores arbitrárias por quadrante.
- Planner com 7 dias: seg–sex largos, sábado e domingo estreitos; "hoje" marcado por uma linha de 2px no topo da coluna e a cor de destaque; barra fina de progresso por dia.
- Números em `tabular-nums`; foco visível com `--accent`; seleção de texto e barra de rolagem com as cores do tema.
- Estados vazios com convite em vez de "Nenhum card" ("Solte aqui o que estiver travado", "Nada para cortar agora").
- Movimento (Emil): botões com `scale(.97)` no `:active` (160 ms, `cubic-bezier(.23,1,.32,1)`); hover só com `@media (hover:hover) and (pointer:fine)`; ao arrastar, o card "levanta" (sombra maior, leve rotação) e a área de destino ganha contorno de 2px; troca de tema com o ícone saindo com rotação + blur de 2px e o novo entrando (≈200 ms); alarme entra de baixo com opacidade (250 ms, ease-out) e o sino balança duas vezes; nada animado em ações de teclado; com `prefers-reduced-motion`, só cor e opacidade.

### Responsivo

Três faixas, em media queries no CSS (o projeto já usa 720px):

- **Computador (> 1024px):** como nos rascunhos. As 6 colunas do Kanban cabem sem rolar a partir de ~1366px; abaixo disso, rolagem horizontal com `scroll-snap`.
- **Tablet (721–1024px):** menu lateral vira botão de menu; Eisenhower 2×2 sem os rótulos de eixo (o eixo vai no subtítulo de cada quadrante); Planner com os 7 dias em rolagem horizontal.
- **Celular (≤ 720px):** pensado para o polegar, não encolhido:
  - Barra inferior fixa com Kanban, Matriz, Planner e Lembretes (alvos de 48px) e um botão flutuante "+" para a ação principal da tela (nova tarefa, novo bloco, novo lembrete). Os botões do cabeçalho somem.
  - **Kanban:** uma coluna por vez, quase na largura toda, passando com o dedo (`scroll-snap` obrigatório); fileira de chips com o nome e o contador de cada coluna, que acompanha a rolagem e leva direto à coluna.
  - **Arrastar no toque:** cada card ganha o botão "Mover para…" (44px), que abre uma folha de baixo para cima com as colunas/quadrantes (a atual marcada). É a mesma ação do arrastar e também serve de alternativa por teclado no computador. Na folha: entrada 300 ms com a curva de gaveta `cubic-bezier(.32,.72,0,1)`, véu escuro, Esc fecha, foco volta ao botão.
  - **Eisenhower:** os quatro quadrantes empilhados, com o eixo escrito no subtítulo.
  - **Planner:** faixa com os 7 dias (ponto azul nos dias com blocos ou ausências) e a agenda do dia escolhido embaixo; abre no dia de hoje.
  - **Lembretes:** lista igual; o alarme ocupa a largura toda acima da barra inferior.
- Textos de 14px nos cards do celular, títulos de 20px, sem nada dependente de hover.

### Drag and drop

- `wwwroot/js/arrastar.js`, genérico: HTML5 drag and drop com `data-arrastavel` (o item, com `data-url` e `data-campo`) e `data-soltar` (a área, com o valor). Ao soltar, move o elemento na hora (otimista), faz o PUT em JSON e desfaz com aviso se a resposta não for 2xx.
- Toque no celular: Pointer Events no mesmo script (o HTML5 DnD não funciona em toque).

## Testes (TDD)

Testes de integração xUnit no estilo existente (`TesteBase`), um arquivo por ferramenta: `KanbanTest`, `EisenhowerTest`, `PlannerTest`, `AusenciaTest`, `LembreteTest`, mais casos em `PapelTest` para gestores editando papéis. Cada comportamento é escrito primeiro como teste que falha. O JavaScript de arrastar não tem teste automatizado (o projeto não tem runner de JS); é verificado no navegador.

## Revisão de layout

Depois das telas prontas: revisão com as skills do Emil Kowalski (`emil-design-eng`) e do impeccable, nos dois estilos e no celular.

## Deixado para quem construir

- Nomes exatos de classes CSS, ícones do sprite e textos de ajuda.
- O som do alarme (tom e duração).
- Ordem dos cards dentro de uma coluna (proposta: triagem mais grave primeiro, depois prazo).

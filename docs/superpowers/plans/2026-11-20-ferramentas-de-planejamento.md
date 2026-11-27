# Ferramentas de planejamento: plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. TDD obrigatório (pedido do dono): `superpowers:test-driven-development` / `mattpocock-skills:tdd`; nenhum código de produção sem um teste vermelho antes.

**Goal:** Kanban, Matriz Eisenhower (só gestores), Planner semanal com ausências, lembretes com alarme, botão dia/noite e telas responsivas no gsti.

**Architecture:** Tudo é recurso com CRUD (CLAUDE.md). Kanban e Eisenhower são outras vistas das `tarefas` (status com 6 colunas, campo `importante`, urgência vinda de `triagens.urgente`); arrastar = `PUT /tarefas/{id}` em JSON parcial. Planner, ausências e lembretes são tabelas novas por pessoa. Um `arrastar.js` genérico serve as três telas de arrastar.

**Tech Stack:** ASP.NET Core 10 MVC + Razor, EF Core/SQLite sem migrations, xUnit (`tests/Gsti.Testes`), CSS/JS puros em `wwwroot` (sem npm).

**Spec:** `docs/superpowers/specs/2026-11-20-ferramentas-de-planejamento-design.md`

## Global Constraints

- pt-BR em identificadores, textos, mensagens de validação e commits.
- Sem migrations do EF: toda tabela/coluna nova entra em `EnsureCreated` (modelo) **e** em `AtualizarBancoExistente()` com SQL idempotente.
- Exclusão lógica (`IExclusaoLogica` + `Banco.Excluir`) em `blocos_planner`, `ausencias`, `lembretes`.
- Toda consulta de tarefa mostrada a alguém passa por `Banco.TarefasVisiveisPara(Eu)` / `TarefaVisivelPara`.
- Mudança de campo de tarefa grava evento (`Banco.RegistrarEvento`).
- Campo novo validado ganha nome em `Validador.Atributos`.
- Sem npm, bundler, framework de JS ou biblioteca de arrastar; sem tag helpers.
- Cores só pelos papéis do DevBoard (`--bg`, `--surface`, `--surface-2`, `--fg`, `--fg-2`, `--fg-3`, `--line`, `--line-2`, `--accent`, `--accent-soft`, `--accent-fg`, `--btn`, `--ok/-soft`, `--er/-soft`, `--wa/-soft`, `--shadow-card`, `--shadow-2`); no Clássico, as variáveis do `app.css` (`--fundo`, `--texto`, `--borda`…). Nada de borda lateral colorida > 1px.
- Movimento: `cubic-bezier(.23,1,.32,1)` para respostas de UI, `cubic-bezier(.32,.72,0,1)` para a folha de baixo; botões `scale(.97)` no `:active` (160 ms); hover só em `@media (hover:hover) and (pointer:fine)`; `prefers-reduced-motion` deixa só cor e opacidade; nada animado por teclado.
- Responsivo: computador > 1024px, tablet 721–1024px, celular ≤ 720px; alvos de toque ≥ 44px no celular.
- Ícones novos entram no sprite SVG do layout (`#i-<nome>`), desenhados no traço dos existentes.

## Review Focus

1. **Tarefa invisível pelo arrastar:** quem não vê a tarefa recebe 403 ao fazer `PUT` JSON nela (teste na Task 1).
2. **Triagem de destino inexistente na Eisenhower:** arrastar para "urgente" sem nenhuma triagem marcada como urgente responde 422 com mensagem clara e não muda nada (teste na Task 4).
3. **Ausência com dias ≤ 0 ou enorme:** `dias` precisa ser inteiro entre 1 e 366 (teste na Task 5).
4. **Blocos e lembretes de outra pessoa:** editar, mover, concluir ou excluir o de outro dá 403, mesmo com `planner.ver_todos` (teste nas Tasks 6 e 7).
5. **Banco existente com tarefas "Aberta":** abrir o app num banco antigo converte para "A fazer" uma vez e as tarefas aparecem na coluna certa (teste na Task 1).

---

### Task 1: Tarefa com 6 status, `importante`, `triagens.urgente` e PUT parcial em JSON

**Files:**
- Modify: `src/Gsti/Modelos/Tarefa.cs` (status, `Importante`, `Urgente()`), `src/Gsti/Modelos/Cadastros.cs` (`Triagem.Urgente`)
- Modify: `src/Gsti/Controllers/TarefaController.cs` (`ValidarCampos`, `PreencherCampos`, `Atualizar`), `src/Gsti/Controllers/CadastrosController.cs` (Triagem: caixa `urgente`)
- Modify: `src/Gsti/Dados/Banco.cs` (seed das triagens com `Urgente`, `AtualizarBancoExistente`), `src/Gsti/Infra/Validacao.cs` (`Atributos`: `importante`, `urgente`)
- Modify: views `Tarefa/Index.cshtml` (opção de status, caixa "Importante"), `Triagem/Index.cshtml`, `EmailRecebido/Index.cshtml`, `Configuracoes/Aparencia.cshtml`, `wwwroot/js/listas.js` (troca de "Aberta")
- Modify: `tests/Gsti.Testes/Base.cs` (`PutJson`, `CriarTarefa` padrão "A fazer"), testes que usam "Aberta"
- Create: `tests/Gsti.Testes/TarefaPlanejamentoTest.cs`

**Interfaces:**
- Produces: `Tarefa.StatusPossiveis = ["Backlog","A fazer","Em andamento","Em revisão","Pausada","Concluída"]`, `Tarefa.OrdemNaLista = ["Em andamento","Em revisão","A fazer","Backlog","Pausada","Concluída"]`, padrão `"A fazer"`; `bool Tarefa.Importante`; `bool Tarefa.Urgente()` (= `Triagem?.Urgente == true`); `bool Triagem.Urgente`; `Banco.TemColuna(string tabela, string coluna)`, `Banco.TemTabela(string tabela)`; `TesteBase.PutJson(string url, object corpo)`.
- `PUT /tarefas/{id}` com corpo JSON: aplica só as chaves presentes; responde `200` JSON `{ id, status, importante, triagem_id }`. Formulário continua igual (redirect).

- [ ] **Step 1: Write the failing tests** em `TarefaPlanejamentoTest`:
  - `Status_sao_as_seis_colunas_e_a_tarefa_nova_comeca_em_a_fazer`: `Post("/tarefas", new { titulo = "X", status = "Backlog" })` sem erro; `status = "Aberta"` → `AssertSessionHasErrors("status")`; `Banco.Tarefas.Single().Status == "Backlog"`.
  - `Put_json_parcial_muda_so_o_status_e_registra_evento`: tarefa "Trocar toner" "A fazer"; `PutJson($"/tarefas/{id}", new { status = "Em andamento" }).AssertOk().AssertJsonPath("status", "Em andamento")`; título continua; `GetJson(".../mensagens").AssertJsonFragment("texto", "Status: A fazer → Em andamento")`.
  - `Put_json_marca_importante_e_registra_evento`: `PutJson(..., new { importante = true })` → `Banco...Importante == true`; evento `"Importante: não → sim"`.
  - `Put_json_em_tarefa_invisivel_e_proibido` (Review Focus 1): pessoa sem `tarefas.ver_todas` e sem relação → `AssertForbidden()`.
  - `Banco_antigo_troca_aberta_por_a_fazer_e_ganha_colunas_novas` (Review Focus 5): no banco de teste, `ExecuteSqlRaw` para criar uma tarefa com `status='Aberta'`, chamar `Banco.CriarSeNaoExistir()` de novo → status `"A fazer"`; `TemColuna("tarefas","importante")` e `TemColuna("triagens","urgente")` verdadeiros; rodar duas vezes não falha.
  - Em `CrudTest.Triagem_e_um_crud...`: as três primeiras triagens têm `Urgente == true`, "Pouco urgente" e "Não urgente" `false`; `Post("/triagens", new { titulo = "Crítica 2", cor = "#000000", urgente = 1 })` grava `Urgente`.
- [ ] **Step 2: Rodar e ver falhar:** `dotnet test --filter "FullyQualifiedName~TarefaPlanejamentoTest|FullyQualifiedName~CrudTest"` → FAIL (status inválido, `PutJson`/`Importante` inexistentes).
- [ ] **Step 3: Implementar.** `ValidarCampos(Banco, Entrada, bool parcial = false)`: com `parcial`, `titulo`/`status` só `Obrigatorio` se a chave veio; `importante` com `Validador.Booleano` (criar se não houver: aceita `true/false/1/0/on`). `PreencherCampos` só grava `titulo`/`status`/`importante` quando `entrada.Tem(...)`. `Atualizar`: `parcial = Request.HasJsonContentType()`; evento `Importante: {sim/não} → {sim/não}`; com `Request.QuerJson()` devolve `Json(new { id, status, importante, triagem_id }, 200)`. `AtualizarBancoExistente()` vira passos independentes e idempotentes: (a) `paginas_wiki` como hoje, guardado por `TemTabela`; (b) `alter table tarefas add column importante integer not null default 0` se faltar; (c) `alter table triagens add column urgente integer not null default 0` se faltar e então `update triagens set urgente = 1 where titulo in ('Emergência','Muito urgente','Urgente','Urgência')`; (d) `update tarefas set status = 'A fazer' where status = 'Aberta'` sempre. Trocar `"Aberta"` em todo o código listado em Files.
- [ ] **Step 4: Rodar a suíte inteira:** `dotnet test` → todos PASS.
- [ ] **Step 5: Commit:** `git commit -m "Tarefas com seis status, importância e edição parcial em JSON"`

### Task 2: Permissões das ferramentas e gestores editando papéis

**Files:**
- Modify: `src/Gsti/Modelos/Papel.cs`, `src/Gsti/Dados/Banco.cs` (seed do Gestor + backfill), `src/Gsti/Controllers/CadastrosController.cs` (`PapelController`), `src/Gsti/Views/Papel/Index.cshtml`
- Test: `tests/Gsti.Testes/PermissoesTest.cs`

**Interfaces:**
- Produces grupos em `Papel.PermissoesExistentes`: `kanban` (`ver`), `eisenhower` (`ver`), `planner` (`ver`, `ver_todos`), `ausencias` (`ver`,`criar`,`editar`,`excluir`), `lembretes` (`usar`); `papeis` ganha `editar`. `Papel.Padrao` += `kanban.ver, planner.ver, ausencias.ver, ausencias.criar, ausencias.editar, lembretes.usar`. Gestor seed += `eisenhower.ver, planner.ver_todos, ausencias.excluir, papeis.editar`.

- [ ] **Step 1: Failing tests** em `PermissoesTest`:
  - `Analista_tem_as_ferramentas_do_dia_a_dia_e_nao_a_matriz`: `Banco.Papeis.Single(p => p.Nome=="Analista").Permissoes` contém `kanban.ver` e `lembretes.usar`, não contém `eisenhower.ver`; Gestor contém `eisenhower.ver` e `papeis.editar`.
  - `Gestor_edita_papel_so_com_permissoes_que_tem`: gestor não admin; `Put("/papeis/{analista}", new { nome="Analista", _permissoes=1, permissoes=new[]{"kanban.ver","eisenhower.ver"} })` → redirect sem erro; com `"pessoas.aprovar"` (que o Gestor não tem) → `AssertSessionHasErrors("permissoes")`.
  - `Gestor_nao_edita_o_proprio_papel_nem_exclui_papel`: `Put("/papeis/{gestor}")` → `AssertForbidden()`; `Delete("/papeis/{analista}")` → `AssertForbidden()`.
  - `Banco_antigo_ganha_as_permissoes_novas`: papel criado com `["tarefas.ver","tarefas.ver_todas"]`, `CriarSeNaoExistir()` → ganha o padrão novo e, por ter `ver_todas`, `eisenhower.ver`, `planner.ver_todos`, `ausencias.excluir`, `papeis.editar`; rodar duas vezes não duplica.
- [ ] **Step 2:** `dotnet test --filter FullyQualifiedName~PermissoesTest` → FAIL.
- [ ] **Step 3: Implementar.** `Salvar`/`Atualizar` de papel com `[Pode("papeis.editar")]`; `Excluir` continua `Pode("administrar")`. Em `Validar(Papel)`, quem não é admin: 403 se o papel for o seu (`Eu.Papel == papel.Nome`) ou `!Eu.PodeAtribuir(papel)` antes da edição; regra de validação extra em `permissoes`: cada uma tem de estar em `Eu.Permissoes()` (mensagem: "Você só pode marcar permissões que o seu papel tem."). Backfill em `AtualizarBancoExistente()` por união (idempotente). Na view, as caixas que o gestor não pode marcar ficam desabilitadas com `title` explicando.
- [ ] **Step 4:** `dotnet test` → PASS.
- [ ] **Step 5:** `git commit -m "Permissões das ferramentas de planejamento; gestores editam papéis"`

### Task 3: Kanban + `arrastar.js` + folha "Mover para…"

**Files:**
- Create: `src/Gsti/Controllers/KanbanController.cs`, `src/Gsti/Views/Kanban/Index.cshtml`, `src/Gsti/wwwroot/js/arrastar.js`, `src/Gsti/wwwroot/css/planejamento.css`
- Modify: `src/Gsti/Views/Shared/_Layout.cshtml` (grupo "Planejamento", `planejamento.css`, `arrastar.js` quando a página pedir via seção)
- Test: `tests/Gsti.Testes/KanbanTest.cs`

**Interfaces:**
- Consumes: Task 1 (status, `Importante`, PUT JSON), Task 2 (`kanban.ver`).
- Produces: `GET /kanban?projeto_id=&responsavel_id=&sprint_id=&importantes=1`, `[Pode("kanban.ver")]`. Marcação que `arrastar.js` entende: área `data-soltar` com `data-campo` e `data-valor` (`data-campo="status"`), item `data-arrastavel data-url="/tarefas/{id}"`, botão `.mover` que abre `<dialog id="mover">` listando as áreas (`data-nome`). `arrastar.js` faz `fetch(url, {method:"PUT", headers:{"Content-Type":"application/json","Accept":"application/json","X-CSRF-TOKEN":meta}, body: JSON.stringify({[campo]: valor})})`, move o elemento antes da resposta, desfaz e mostra o aviso do JSON `message` se não for 2xx, e atualiza `[data-contador]` das áreas. Itens sem `data-arrastavel` (sem `tarefas.editar`) não arrastam e não mostram "Mover para…".

- [ ] **Step 1: Failing tests** em `KanbanTest`:
  - `Mostra_uma_coluna_por_status_com_contador`: tarefas em "A fazer" (2) e "Em revisão" (1) → `Get("/kanban").AssertOk().AssertSeeInOrder("Backlog","A fazer","Em andamento","Em revisão","Pausada","Concluída")` e `AssertSee("data-contador=\"2\"", false)`.
  - `Concluida_mostra_so_os_ultimos_14_dias`: tarefa concluída com evento de status de 20 dias atrás (ajustar `created_at` do evento via `ExecuteUpdate`) não aparece; uma de ontem aparece.
  - `So_tarefas_visiveis`: analista sem `ver_todas` não vê tarefa de outro (`AssertDontSee`).
  - `Filtra_por_responsavel_e_importantes`: `?responsavel_id=X` e `?importantes=1` reduzem os cards.
  - `Sem_editar_os_cards_nao_sao_arrastaveis`: papel sem `tarefas.editar` → `AssertDontSee("data-arrastavel", false)`.
  - `Sem_permissao_e_proibido`: papel sem `kanban.ver` → `AssertForbidden()`; menu não mostra "Kanban".
- [ ] **Step 2:** `dotnet test --filter FullyQualifiedName~KanbanTest` → FAIL.
- [ ] **Step 3: Implementar** controller (consulta via `TarefasVisiveisPara`, ordem dentro da coluna: triagem urgente primeiro, depois prazo, depois id; "Concluída" pela data do último evento que começa com `"Status:"` e termina em `"→ Concluída"`), view com o card do rascunho aprovado (número, título, cor da triagem, prazo vermelho se `Atrasada()` ou hoje, estrela se importante, contadores de mensagens/anexos, avatar), chips de coluna (celular), botão "+ Criar tarefa" por coluna (abre o modal de tarefa com `data-padrao` do status), `arrastar.js` e CSS (DevBoard e Clássico; celular: uma coluna por vez com `scroll-snap-type: x mandatory`, chips que acompanham a rolagem, `.mover` de 44px; folha `<dialog id="mover">` presa embaixo no celular e centrada no computador).
- [ ] **Step 4:** `dotnet test` → PASS. Abrir `http://localhost:8000/kanban`, arrastar um card e conferir o evento na conversa da tarefa.
- [ ] **Step 5:** `git commit -m "Kanban das tarefas com arrastar e Mover para"`

### Task 4: Matriz Eisenhower

**Files:**
- Create: `src/Gsti/Controllers/EisenhowerController.cs`, `src/Gsti/Views/Eisenhower/Index.cshtml`
- Modify: `src/Gsti/Dados/Regras.cs` (`TriagemPara`), `src/Gsti/Controllers/TarefaController.cs` (campo virtual `urgente`), `wwwroot/css/planejamento.css`
- Test: `tests/Gsti.Testes/EisenhowerTest.cs`

**Interfaces:**
- Consumes: Tasks 1–3 (`arrastar.js`: as áreas usam `data-campos='{"importante":true,"urgente":true}'`, que o script manda inteiro no corpo).
- Produces: `GET /eisenhower`, `[Pode("eisenhower.ver")]`; `Triagem? Banco.TriagemPara(bool urgente, int? atual)` (devolve a atual se já tem a urgência pedida; senão a de título "Urgente"/"Não urgente" com a flag certa; senão a de menor id com a flag; senão `null`). `PUT /tarefas/{id}` aceita `urgente` (bool): resolve por `TriagemPara`; `null` → erro de validação em `urgente`: "Não há nenhuma triagem {urgente|não urgente} cadastrada."

- [ ] **Step 1: Failing tests:**
  - `Quadrantes_pela_importancia_e_pela_triagem`: importante+Emergência → "Fazer agora"; importante+Não urgente → "Agendar"; Urgente sem importante → "Delegar"; sem triagem → "Eliminar"; concluídas ficam de fora (`AssertSeeInOrder` dentro de cada quadrante pelos `data-quadrante`).
  - `Arrastar_para_agendar_muda_importante_e_triagem`: tarefa em Delegar (triagem "Urgente") → `PutJson(..., new { importante = true, urgente = false })` → `Importante`, triagem "Não urgente", dois eventos.
  - `Ja_urgente_mantem_a_triagem`: Emergência + `urgente = true` → triagem continua Emergência.
  - `Sem_triagem_do_tipo_responde_422` (Review Focus 2): excluir todas as triagens urgentes → `PutJson(..., new { urgente = true }).AssertUnprocessable().AssertJsonValidationErrors("urgente")`; tarefa inalterada.
  - `So_gestor_ve`: Analista → `AssertForbidden()`; Gestor → OK.
- [ ] **Step 2:** `dotnet test --filter FullyQualifiedName~EisenhowerTest` → FAIL.
- [ ] **Step 3: Implementar** (eixos rotulados no computador; no tablet sem eixos, com o eixo no subtítulo; no celular os quatro empilhados; frase de ação por quadrante como no rascunho).
- [ ] **Step 4:** `dotnet test` → PASS.
- [ ] **Step 5:** `git commit -m "Matriz Eisenhower para gestores"`

### Task 5: Ausências e feriados

**Files:**
- Create: `src/Gsti/Modelos/Planejamento.cs` (`Ausencia`, depois `BlocoDoPlanner` e `Lembrete`), `src/Gsti/Modelos/Feriados.cs`, `src/Gsti/Controllers/AusenciaController.cs`, `src/Gsti/Views/Ausencia/Index.cshtml`
- Modify: `src/Gsti/Dados/Banco.cs` (`DbSet<Ausencia> Ausencias`, tabela `ausencias`, `AtualizarBancoExistente`), `Infra/Validacao.cs` (`Atributos`)
- Test: `tests/Gsti.Testes/AusenciaTest.cs`, `tests/Gsti.Testes/FeriadosTest.cs`

**Interfaces:**
- Produces: `Ausencia { int PessoaId; Pessoa? Pessoa; string Tipo; DateOnly Inicio; int Dias; string? Observacao; DateOnly Fim() => Inicio.AddDays(Dias - 1); }` + `IExclusaoLogica`; `Ausencia.Tipos = ["Férias","Folga","Viagem","Licença","Outro"]`; `List<Ausencia> Banco.AusenciasEntre(DateOnly de, DateOnly ate)` (com `Pessoa`); `static string? Feriados.Em(DateOnly dia)`, `static IReadOnlyList<(DateOnly Dia, string Nome)> Feriados.DoAno(int ano)`. Rotas `GET/POST /ausencias`, `PUT/DELETE /ausencias/{id}` com `ausencias.ver/criar/editar/excluir`.

- [ ] **Step 1: Failing tests:**
  - `FeriadosTest.Feriados_de_2026`: `Em(new(2026,11,20)) == "Dia Nacional de Zumbi e da Consciência Negra"`, `Em(new(2026,2,17)) == "Carnaval"`, `Em(new(2026,4,3)) == "Sexta-feira Santa"`, `Em(new(2026,6,4)) == "Corpus Christi"`, `Em(new(2026,11,19)) == null`; `DoAno(2026).Count == 12`.
  - `AusenciaTest.Cadastra_por_quantidade_de_dias`: `Post("/ausencias", new { pessoa_id, tipo="Férias", inicio="16/11/2026", dias=15 })` → `Fim() == 2026-11-30`; lista mostra "16/11/2026 a 30/11/2026".
  - `Dias_entre_1_e_366` (Review Focus 3): `dias=0`, `dias=367`, `dias="x"` → `AssertSessionHasErrors("dias")`.
  - `Ausencias_entre_pega_as_que_cobrem_a_semana`: ausência de 10/11 com 10 dias aparece em `AusenciasEntre(16/11, 22/11)`; uma de 01/11 com 5 dias não.
  - `Excluir_e_logico_e_so_com_permissao`: Analista → 403; Gestor → some da lista e fica com `deleted_at`.
- [ ] **Step 2:** `dotnet test --filter "FullyQualifiedName~AusenciaTest|FullyQualifiedName~FeriadosTest"` → FAIL.
- [ ] **Step 3: Implementar.** Páscoa pelo algoritmo de Meeus/Jones/Butcher (o único corpo que o plano fixa):
  ```csharp
  static DateOnly Pascoa(int y){int a=y%19,b=y/100,c=y%100,d=b/4,e=b%4,f=(b+8)/25,g=(b-f+1)/3,h=(19*a+b-d-g+15)%30,i=c/4,k=c%4,l=(32+2*e+2*i-h-k)%7,m=(a+11*h+22*l)/451,mes=(h+l-7*m+114)/31,dia=(h+l-7*m+114)%31+1;return new(y,mes,dia);}
  ```
  Fixos: 01/01 "Confraternização Universal", 21/04 "Tiradentes", 01/05 "Dia do Trabalho", 07/09 "Independência do Brasil", 12/10 "Nossa Senhora Aparecida", 02/11 "Finados", 15/11 "Proclamação da República", 20/11 "Dia Nacional de Zumbi e da Consciência Negra", 25/12 "Natal"; móveis: Páscoa−47 "Carnaval", Páscoa−2 "Sexta-feira Santa", Páscoa+60 "Corpus Christi". Formulário mostra "Volta em …" calculado no cliente.
- [ ] **Step 4:** `dotnet test` → PASS.
- [ ] **Step 5:** `git commit -m "Ausências por quantidade de dias e feriados nacionais"`

### Task 6: Planner semanal

**Files:**
- Create: `src/Gsti/Controllers/PlannerController.cs`, `src/Gsti/Views/Planner/Index.cshtml`
- Modify: `src/Gsti/Modelos/Planejamento.cs` (`BlocoDoPlanner`), `src/Gsti/Dados/Banco.cs` (tabela `blocos_planner`), `wwwroot/css/planejamento.css`
- Test: `tests/Gsti.Testes/PlannerTest.cs`

**Interfaces:**
- Consumes: Task 5 (`AusenciasEntre`, `Feriados.Em`), Task 3 (`arrastar.js`, com `data-campos` incluindo `ocorrencia`).
- Produces: `BlocoDoPlanner { int PessoaId; string Titulo; string? Observacao; DateOnly Data; TimeOnly? Hora; int DuracaoMinutos; bool RepetirSemanalmente; List<string> ConcluidoEm; int? TarefaId; bool OcorreEm(DateOnly dia); bool ConcluidoNo(DateOnly dia); }` + `IExclusaoLogica` (`concluido_em` com `ConversorLista`). Rotas: `GET /planner?semana=yyyy-MM-dd&pessoa_id=` (`planner.ver`; `pessoa_id` de outro exige `planner.ver_todos` e deixa só leitura), `POST /planner/blocos`, `PUT /planner/blocos/{id}` (aceita `data` + `ocorrencia`: `Data = Data.AddDays(data - ocorrencia)`), `DELETE /planner/blocos/{id}`, `POST /planner/blocos/{id}/conclusoes` (`data`), `DELETE /planner/blocos/{id}/conclusoes/{data:yyyy-MM-dd}`.

- [ ] **Step 1: Failing tests:**
  - `Semana_comeca_na_segunda_e_mostra_os_sete_dias`: `?semana=2026-11-18` → `AssertSeeInOrder("Segunda","16","Terça",…,"Domingo","22")`; feriado "Consciência Negra" na sexta; ausência "Férias" com os nomes na segunda.
  - `Bloco_repetido_aparece_toda_semana_a_partir_da_data`: repetido criado em 16/11 → `OcorreEm(23/11)` sim, `OcorreEm(09/11)` não, `OcorreEm(17/11)` não.
  - `Mover_bloco_repetido_desloca_a_serie`: data 16/11, `PutJson(..., new { data="2026-11-25", ocorrencia="2026-11-23" })` → `Data == 18/11`.
  - `Concluir_vale_so_para_a_ocorrencia`: `PostJson(".../conclusoes", new { data="2026-11-16" })` → `ConcluidoNo(16/11)` e não `23/11`; `Delete(".../conclusoes/2026-11-16")` desfaz.
  - `Resumo_soma_horas_e_concluidos`: 2 blocos (10 e 60 min), 1 concluído → `AssertSee("1,2 h planejadas")` e `AssertSee("1 de 2 blocos feitos")`.
  - `Bloco_de_outra_pessoa_e_proibido` (Review Focus 4): mesmo com `planner.ver_todos`, `PutJson`/`Delete`/conclusões em bloco alheio → 403; `?pessoa_id=` de outro sem `ver_todos` → 403; com `ver_todos` → OK e sem `data-arrastavel`.
- [ ] **Step 2:** `dotnet test --filter FullyQualifiedName~PlannerTest` → FAIL.
- [ ] **Step 3: Implementar** (navegação de semana, "Novo bloco"/"Nova ausência" no mesmo `<dialog id="modal">`, progresso por dia, "hoje" com linha de 2px no topo, sábado/domingo estreitos; celular: faixa dos 7 dias com ponto e agenda do dia, abrindo em hoje).
- [ ] **Step 4:** `dotnet test` → PASS.
- [ ] **Step 5:** `git commit -m "Planner semanal com blocos repetidos e ausências"`

### Task 7: Lembretes com alarme

**Files:**
- Create: `src/Gsti/Controllers/LembreteController.cs`, `src/Gsti/Views/Lembrete/Index.cshtml`, `src/Gsti/wwwroot/js/lembretes.js`
- Modify: `src/Gsti/Modelos/Planejamento.cs` (`Lembrete`), `src/Gsti/Dados/Banco.cs` (tabela `lembretes`), `_Layout.cshtml` (sino com contador + `lembretes.js` para quem tem `lembretes.usar`)
- Test: `tests/Gsti.Testes/LembreteTest.cs`

**Interfaces:**
- Produces: `Lembrete { int PessoaId; string Titulo; string? Conteudo; DateTime Quando; string Repetir; DateTime? TocadoAte; DateTime? AdiadoAte; DateTime? Proxima(); DateTime? TocaEm(); }` + `IExclusaoLogica`; `Lembrete.Repeticoes = { ["nunca"]="Não repete", ["diario"]="Todo dia", ["dias_uteis"]="Dias úteis", ["semanal"]="Toda semana" }`. `Proxima()`: primeira ocorrência a partir de `Quando` que seja > `TocadoAte` (nunca: `Quando` ou `null` se já tocou; diário +1 dia; dias úteis pula sábado/domingo; semanal +7). `TocaEm() => AdiadoAte ?? Proxima()`. Rotas: `GET/POST /lembretes`, `PUT/DELETE /lembretes/{id}` (`tocado_ate`, `adiado_ate` aceitos em JSON), `GET /lembretes/proximos` → JSON `[{ id, titulo, conteudo, toca_em, ocorrencia }]` dos lembretes da pessoa com `TocaEm() <= Agora + 24h`. Tudo `[Pode("lembretes.usar")]`.

- [ ] **Step 1: Failing tests:**
  - `Proxima_ocorrencia_por_repeticao`: `Quando = sexta 20/11 09:05`, `dias_uteis`, `TocadoAte = 20/11 09:05` → `Proxima() == segunda 23/11 09:05`; `nunca` com `TocadoAte` → `null`; `semanal` → 27/11.
  - `Adiar_nao_muda_a_serie`: `PutJson(..., new { adiado_ate = "...+10min" })` → `TocaEm() == adiado`, `Quando` igual.
  - `Dispensar_avanca_para_a_proxima`: `PutJson(..., new { tocado_ate = ocorrencia })` → `AdiadoAte == null` e `Proxima()` seguinte.
  - `Proximos_traz_so_os_meus_das_proximas_24h`: meu daqui a 1 h aparece; meu daqui a 2 dias não; de outra pessoa não (`AssertJsonPath` no array).
  - `Lembrete_de_outra_pessoa_e_proibido` (Review Focus 4): `PutJson`/`Delete` → 403; lista não mostra.
  - `Sino_mostra_quantos_tocam_hoje`: 1 lembrete hoje → layout com `aria-label="Lembretes de hoje: 1"`.
- [ ] **Step 2:** `dotnet test --filter FullyQualifiedName~LembreteTest` → FAIL.
- [ ] **Step 3: Implementar.** `lembretes.js`: busca `/lembretes/proximos` ao carregar e a cada 60 s; agenda `setTimeout` para cada `toca_em`; na hora: bipe com Web Audio (dois tons de 880 Hz, 180 ms), `Notification` (pede permissão no primeiro clique no sino, não ao carregar), e aviso no canto (`role="alert"`, entra de baixo 250 ms ease-out, sino balança duas vezes) com "Dispensar" (`PUT tocado_ate=ocorrencia`) e "Adiar 10 min" (`PUT adiado_ate`); com a aba escondida o aviso espera `visibilitychange` mas a notificação sai na hora. Celular: aviso na largura toda acima da barra inferior.
- [ ] **Step 4:** `dotnet test` → PASS. Criar um lembrete para daqui a 2 min e ouvir o alarme.
- [ ] **Step 5:** `git commit -m "Lembretes com alarme no navegador"`

### Task 8: Botão dia/noite

**Files:**
- Modify: `src/Gsti/Modelos/Pessoa.cs` (`string? TemaEscolhido`, `Tema()`), `src/Gsti/Dados/Banco.cs` (coluna `pessoas.tema`), `src/Gsti/Controllers/ConfiguracoesController.cs` (`AparenciaController.Atualizar` aceita `tema`), `_Layout.cshtml` (botão), `wwwroot/js/app.js` (troca), `devboard.css`/`app.css` (transição do ícone)
- Test: `tests/Gsti.Testes/TemaTest.cs`

**Interfaces:**
- Produces: `Pessoa.Temas = ["claro","escuro"]`; `Tema()` = `TemaEscolhido` se houver, senão a regra atual. `PUT /configuracoes/aparencia` JSON `{ tema: "claro"|"escuro"|null }` → 200 JSON quando `QuerJson()`, sem mexer nas outras escolhas. Botão `#tema` com `aria-label` "Mudar para o tema claro"/"Mudar para o tema escuro".

- [ ] **Step 1: Failing tests:** `Tema_escolhido_vence_a_paleta` (paleta "preto-branco" + `tema="escuro"` → `<html` com `data-tema="escuro"`); `Trocar_tema_nao_apaga_outras_escolhas` (estilo e paleta continuam); `Tema_invalido_e_erro` (`"azul"` → 422 em `tema`); `Botao_diz_para_onde_vai` (claro → `aria-label="Mudar para o tema escuro"`); `Visitante_ve_o_botao` (`Get("/entrar")` contém `id="tema"`).
- [ ] **Step 2:** `dotnet test --filter FullyQualifiedName~TemaTest` → FAIL.
- [ ] **Step 3: Implementar.** Clique: troca `data-tema` no `<html>` na hora, ícone sai com rotação + blur 2px e entra (≈200 ms), salva com `PUT` (logado) ou `localStorage` (visitante, lido num script inline no `<head>` para não piscar).
- [ ] **Step 4:** `dotnet test` → PASS.
- [ ] **Step 5:** `git commit -m "Botão dia/noite"`

### Task 9: Navegação responsiva e revisão de layout

**Files:**
- Modify: `_Layout.cshtml` (barra inferior de Planejamento no celular, botão flutuante via seção `acao` da página), `wwwroot/css/planejamento.css`, `devboard.css`, `app.css`
- Test: `tests/Gsti.Testes/PlanejamentoMenuTest.cs`

- [ ] **Step 1: Failing tests:** `Menu_planejamento_so_com_permissao` (Analista vê Kanban, Planner, Ausências, Lembretes e não vê Eisenhower; Gestor vê os cinco); `Barra_inferior_lista_as_ferramentas_permitidas` (`nav` com `aria-label="Planejamento"` e os mesmos itens).
- [ ] **Step 2:** `dotnet test --filter FullyQualifiedName~PlanejamentoMenuTest` → FAIL.
- [ ] **Step 3: Implementar** a barra inferior (≤ 720px, alvos de 48px, item atual com `aria-current`), o botão "+" flutuante, foco visível, `::selection`, barras de rolagem e `tabular-nums` nas telas novas.
- [ ] **Step 4: Verificar no navegador** em 375, 834 e 1366px, claro e escuro, DevBoard e Clássico, com teclado e com "reduzir movimento": Kanban, Eisenhower, Planner, Ausências, Lembretes. Rodar `impeccable detect --json --changed` e corrigir o que for das telas novas; revisão com `emil-design-eng` em tabela Antes/Depois/Por quê.
- [ ] **Step 5:** `dotnet test` → PASS; `git commit -m "Navegação responsiva e revisão de layout do planejamento"`

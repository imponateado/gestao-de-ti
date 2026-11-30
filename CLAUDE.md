# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

"Gestão de Serviços de TI": a personal ITSM-style task tracker (tasks with an internal conversation per task, mail-to-task, passkey login). It is an ASP.NET Core 10 (MVC + Razor, EF Core on SQLite) **port of an earlier Laravel app**, and keeps that app's database schema, `.env` format, encryption format and behaviour on purpose, so a Laravel `database.sqlite`, `.env` and `storage/app/private` can be copied over and keep working. Many comments explain a piece of code by naming its Laravel equivalent ("o `old()` do Laravel", "o Gate::before").

The owner writes in Brazilian Portuguese: identifiers, comments, UI text, validation messages and commit messages are pt-BR, and new code should follow that.

## Commands

```sh
cd src/Gsti
dotnet run                                    # http://localhost:8000 (launchSettings); open via localhost, not 127.0.0.1 (passkeys)
                                              # Development + request from this machine (Autenticacao.PedidoLocal) = auto-login as the first active admin, no passkey
dotnet run -- gsti:admin email@exemplo.com    # create/promote an admin and print a one-time access link (also the lock-out escape hatch)
dotnet run -- gsti:buscar-emails              # fetch mail now (the site already does it every 5 min)

cd ../..
dotnet build
dotnet test                                                       # whole suite (in-memory SQLite, fake external HTTP)
dotnet test --filter "FullyQualifiedName~Gsti.Testes.CrudTest"   # one class
dotnet test --filter "FullyQualifiedName~Raiz_redireciona_para_o_relatorio_do_dia"   # one test
```

Run the app from `src/Gsti`: the content root is where `.env`, `database/database.sqlite` and `storage/app/private` are resolved (all gitignored). Without `APP_KEY` one is generated and appended to `.env` on first run. Config keys: `APP_KEY`, `APP_URL`, `APP_TIMEZONE`, `GSTI_ESTILO`, `PASSKEYS_ENDERECOS_EXTRAS`, `GOOGLE_CLIENT_ID/SECRET`, `MICROSOFT_CLIENT_ID/SECRET/TENANT`, `DB_DATABASE`, `STORAGE_PATH`; real environment variables override `.env`. Most of `.env.example` is Laravel leftovers that nothing reads.

`Directory.Build.props` sets `AllowMissingPrunePackageData` because the CachyOS dotnet lacks `aspnet-targeting-pack`; it can go once that package is installed.

There is **no front-end build**: plain `wwwroot/css/*.css` and `wwwroot/js/*.js`, cache-busted by `Asset()` with `?v=mtime`. Don't introduce npm, a bundler, Tailwind or a JS framework.

The root `database/` folder (PHP migrations and seeder) is the Laravel original, kept only as the schema history; the C# app does not run it.

## Architecture

### Guiding principle: everything is a CRUD (resource-oriented)

The project follows a **Resource-Oriented Architecture**: every concept is a resource, which means a table with its CRUD, and features come from the relationships between tables. When designing a feature:

- Start from "which resource is this, and what does it relate to?" (a new table, FK or join table), not from a service layer or a special action.
- Controllers expose only CRUD actions on a resource (`GET` list, `POST` create, `PUT` update, `DELETE` delete) on noun routes like `/tarefas/{id}` and `/tarefas/{id}/mensagens`.
- An operation that doesn't fit (approve, send, archive) becomes a new resource that is created or deleted, not a verb route.
- Keep relationships in the database and business rules close to the data (`Banco`/`Regras.cs`, the models).

Existing verb routes (`/pessoas/{id}/aprovar`, `/emails/{id}/reprovar`, `/emails/{id}/restaurar`, `/emails/buscar`, `/sair`) are known exceptions, not a pattern to copy.

### Laravel-shaped infrastructure (`src/Gsti/Infra`)

The port re-creates Laravel idioms by hand instead of using ASP.NET's equivalents; use these, not the stock ASP.NET features:

- **Controllers** inherit `ControladorBase` (`Infra/Filtros.cs`): `[Authorize]` by default (guest screens use `[AllowAnonymous, SomenteVisitante]`), `Banco`, `Eu` (logged-in `Pessoa`), `LerEntrada()`, `Voltar(caminho, aviso)`. Routes are attribute routes on each action (`[HttpPut("/tarefas/{id:int}")]`); forms send `_method` for PUT/DELETE and `_token` for CSRF (CSRF is off in the `Testing` environment).
- **Input and validation** (`Infra/Validacao.cs`): `Entrada` reads form/query/JSON uniformly (empty = absent, `campo[]` = list, `Mesclar` = Laravel `merge`, `DatasParaOBanco()` converts dd/mm/yyyy). `Validador` chains rules (`Validador.Obrigatorio`, `Max`, `Existe(...)`, `Unico(...)`…) and `Validar()` throws `ErroDeValidacao`; the global `TratarErroDeValidacao` filter turns it into a 422 JSON or a redirect back with `errors` + `_old_input` in the flash. pt-BR messages are in the rule methods and field names in `Validador.Atributos`: when a new field is validated, add its display name there or the user sees the raw key.
- **Flash/session** (`Infra/Sessao.cs`): `Flash` reproduces Laravel's one-request flash; `Autenticacao.CarregarUsuario` middleware loads the `Pessoa` (with papel) into `HttpContext.Eu()` and logs out deleted/non-active people. Auth is a cookie holding only the person id.
- **Views** inherit `PaginaGsti<T>` (via `_ViewImports.cshtml`), which provides the Blade helpers: `Eu`, `Pode()`/`PodeAlgum()` (= `@can`), `Old()`, `ListaDeErros()`, `Reabrir()`, `Csrf()`, `Metodo()`, `Asset()`, `Se()`, and the old Blade components as methods (`Icone`, `Avatar`, `CorDaTriagem`, `CampoData`, `Filtros`). **Tag helpers are removed**: views are plain HTML.
- `CifraLaravel` = Laravel's `encrypted` cast format (used for OAuth tokens); `ArquivoEnv` reads `.env`; `Texto.EmOrdemAlfabetica()` sorts accent-insensitively with natural numbers in C#, because SQLite compares bytes.

### Data (`src/Gsti/Dados`)

- `Banco` (DbContext) maps to the **exact Laravel tables/columns**: properties become snake_case automatically, dates are stored as Laravel strings (`ConversorData`/`ConversorDataHora`), `List<string>` columns are JSON. `SaveChanges` fills `created_at`/`updated_at` like Eloquent.
- **No EF migrations.** `CriarSeNaoExistir()` runs `EnsureCreated()` and seeds the default papéis (Analista, Gestor) and triagens. Any schema change for an *existing* database must be added by hand to `AtualizarBancoExistente()` (raw SQL + permission backfill, see the `paginas_wiki` case); the code comment says to adopt `dotnet ef migrations` once this grows past two or three changes.
- **Deleting never removes business data**: entities implementing `IExclusaoLogica` have a global query filter on `deleted_at`; delete with `Banco.Excluir(registro)` (sets `deleted_at` + `excluido_por_id` from `UsuarioAtualId`), see them with `IgnoreQueryFilters()`. Unique names are partial indexes `where deleted_at is null`, so `Unico`/`Existe` checks must go through the filtered `DbSet`s. Hard deletes are only for credentials (passkeys, `Conexao`, invite links) and refused access requests.
- `Dados/Regras.cs` (partial `Banco`) holds domain rules that query the DB: `TarefasVisiveisPara`/`TarefaVisivelPara` (use them for every task query/route shown to a user), `RegistrarEvento`, `Relacionar`/`Desrelacionar` (pair stored once, smaller id in `tarefa_a_id`, event in both tasks), `CarregarPapeis`, `PapeisQuePodeAtribuir`, `AssumirMensagensDeEmail`.

### Domain model (`src/Gsti/Modelos`)

- `Pessoa` is the user. `situacao` is `ativa` or `pendente` (access request); `Admin` passes every permission. `pessoas.papel` stores the role **name**, not an FK; `PapelCadastrado` is filled by `Banco.CarregarPapeis()`.
- `Tarefa` + `Mensagem` (the conversation; `tipo` `mensagem` or `evento`). `TarefaController.Atualizar` records an event per changed field; keep doing that when adding task fields. "Atrasada" and sprint situação are computed, never stored. `Mensagem.ParaHtml()` renders Markdown (Markdig) / HTML and sanitizes it (HtmlSanitizer, formatting tags only); it is the only HTML the chat injects.
- `Projeto` has `Quadro`s (boards); each board has its own free `Coluna`s (any number, any title) and its own tasks (`tarefas.quadro_id` / `coluna_id`). Each column "counts as" one of the six fixed `Tarefa.StatusPossiveis` (several columns may share one), because Concluída, Atrasada, sprint and reports depend on the status. `Banco.SaveChanges` → `EncaixarNoQuadro` keeps them coherent for every save path: no project = no board; board of another project (or none) = the project's first board; only `coluna_id` changed (drag sends `{coluna_id}`, also onto another board of the same project) = the task moves to that column's board and takes its status; otherwise the column follows the status (first column of that status). `Quadro.ColunaDe(tarefa)` is where a task shows. `EncaixarTarefasSemQuadro` (raw SQL, so `updated_at` is untouched) puts board-less project tasks on the first board (migration and a project's first board). There are no board tabs: "Quadro" is a filter (`quadro_id`) in the Filtros panel. With one chosen, every view shows only that board (and its settings panel appears); without, the Quadro view stacks every board (of the filtered project, or all) one below the other (`Secoes`, `Views/Kanban/_Colunas.cshtml`) plus a "Sem projeto" section, Lista and Gantt show one card per board, and Tabela has a Quadro column. "+ Novo quadro" (`POST /quadros`, `projeto_id` + `status[]` = initial columns) and "+ Nova coluna" sit in the Kanban top bar. Every project has a "Principal" board (new projects at creation; older ones in `AtualizarBancoExistente`) and keeps at least one. Boards and columns can only be deleted when empty (counting old completed tasks too); the delete button only shows then. `QuadroController` is guarded by `projetos.editar`; the panel is `Views/Kanban/_Quadro.cshtml`. `tarefas.urgente` and `importante` are two checkboxes in the task modal and alone decide the Eisenhower quadrant (triagem no longer does; the migration marked as urgent what had an urgent triagem or an overdue deadline). The Eisenhower matrix is a Kanban tab (`visao=eisenhower`: `KanbanController.Quadrantes` and `Views/Kanban/_Matriz.cshtml`); there is no separate page.
- `Sprint` is a CRUD (nome, objetivo, free início/fim; situação computed from the dates); tasks join through `tarefas.sprint_id`. `/sprints/{id}` (`SprintController.Mostrar`, `Views/Sprint/Detalhe.cshtml`) is the presentation page: one row per person with their visible tasks in this sprint and the next one (by date), plus `PlanoDaSprint` items (`/sprints/itens`, free text + status, not Kanban tasks; seen by `sprints.editar` and by people included in either column). Its CSV is `/sprints/{id}/planilha.csv`.
- The side menu's Planejamento group starts with "Planner semanal" (`/planner`); its "Ocultar sábado e domingo" is a per-browser preference (`localStorage`, `body.sem-fim-de-semana`).
- Configurações → Backup (`BackupController`, `Pode("administrar")`) downloads the SQLite database via `vacuum into` (consistent while in use). Attachments under `storage/app/private` are not included.
- `Anexo` files live under `storage/app/private/anexos/{tarefa_id}/` and are served only by `MensagemController` (`/anexos/{id}`) to people who can see the task.

### Permissions

- Keys `recurso.acao` are fixed in code in `Papel.PermissoesExistentes`; `Papel.Padrao` is what a new role (and the seeded ones) gets. Routes carry `[Pode("tarefas.editar")]`; views hide UI with `Pode(...)`. When adding a route/button, add a key (and to `Padrao` if everyday users need it), and if existing databases need it granted, backfill it in `AtualizarBancoExistente()`.
- `Pode("administrar")` (admin only, never in the matrix) guards creating/editing/deleting papéis.
- Anti-escalation for non-admins: `Pessoa.PodeAtribuir(papel)` (a role can't grant more than your own) and `PodeGerenciar(alvo)` guard editing, deleting, approving and access links of other people.
- Without `tarefas.ver_todas`, a person sees only tasks where they are responsável or authored any message/event.

### Authentication: passkeys, or e-mail + password

Passkeys are the main way in. `Servicos/Passkeys.cs` implements WebAuthn with Fido2 against `wwwroot/js/passkeys.js`, storing credentials in the Laravel `web-auth/webauthn-lib` format. First access comes from a single-use 48h access link (`Pessoa.GerarConvite()`, `ConviteController`; only its SHA-256 is stored): it registers a passkey, creates a password (`POST /acesso/{id}/{codigo}/senha`), or "Entrar sem passkey" logs in through the link. A passkey is bound to the origin: relying party = `APP_URL` host, or the request host for origins in `PASSKEYS_ENDERECOS_EXTRAS`.

For people without passkeys there is e-mail + password: `pessoas.senha_hash` (`Infra/HashDeSenha.cs`, PBKDF2-HMAC-SHA256, 600k iterations, salt and iterations inside the hash; never in JSON, never flashed back as old input). Login is `POST /sessoes` (same message for unknown e-mail and wrong password, hash checked in both cases, `6-por-minuto`); Configurações → Senha (`SenhaController`, `/configuracoes/senha`) creates, changes (needs the current one) or removes it. Forgotten password = an admin generates a new access link.

### E-mail

- `Conexao` = an OAuth2-linked Google/Microsoft mailbox per person (hand-written OAuth in `ContasOAuth`, no login). Provider clients `Gmail`/`Outlook` implement `ICaixaDeEmail` (`Servicos/Email/CaixaDeEmail.cs`) over the named `HttpClient` `Provedores.ClienteHttp` and return raw MIME parsed by `LeitorDeEml` (MimeKit).
- `BuscaAgendada` (hosted service, not in tests) runs `gsti:buscar-emails` every 5 min → `RecebimentoDeEmails.Buscar()`: messages are identified by sha256 of the Message-ID (`impressao`), routed to an existing task (same thread / references), rejected, or left `pendente` for review in the E-mails tab (`EmailRecebidoController`). Approving creates the task, pulls attachments from the MIME and turns unknown participants into pending `Pessoa`s.
- **Board address**: a `Quadro` with `token_de_email` receives mail at the connected mailbox's plus-address (`voce+token@gmail.com`, see `Quadro.Endereco`); no own domain or inbound webhook. In `Destinar`, a new message whose To/Cc contains `+token@` is approved straight into that board's project and `status_do_email`, skipping review. Subject shortcuts (`Quadro.LerAtalhos`): `#tag` only if the tag already exists on some task, `@apelido` = local part of an active person's e-mail (unique), else the mailbox owner is responsável.
- `EnvioPorEmailController` (card → e-mail) takes Para/Cc/Cco, optional assunto/mensagem with `{{card.titulo}}`, `{{card.numero}}`, `{{card.coluna}}`, `{{card.descricao}}` (first chat message), and `incluir_anexos` (all task attachments, capped at `MaximoDeAnexosEmMb`). The "Enviada por e-mail" event stores the sent Message-ID's `impressao`, so replies route back to the task like any thread.
- `RespostaPorEmail` sends chat messages back as reply-all when the connection has `responder_por_email`. There is deliberately no LLM. The Gmail/Graph clients have never been run against the live APIs.

### Front-end conventions

All screens use `Views/Shared/_Layout.cshtml` and a few generic scripts:

- **One `<dialog id="modal">` per screen** for add and edit: `wwwroot/js/app.js` fills it from `data-novo` / `data-editar` (JSON) / `data-padrao`, reopens it with `data-reabrir` after a validation error, and dispatches `modal:aberto` for page scripts (`chat.js`, `emails.js`, `relacionadas.js`).
- Icon-only buttons are `class="botao so-icone"` with `title` + `aria-label` and `@Icone("...")` inside (SVG sprite in the layout); tests assert on `aria-label`.
- Destructive forms use `data-confirmar` and the shared `<dialog id="confirmacao">`, never `window.confirm`.
- Tables in `<main>` get sorting from `listas.js`; `@Filtros("Coluna")` before a table adds the client-side filter bar (cell hints `data-valores`, `data-ordem`; header hints `data-sem-filtro`, `data-abas`). Below 720px tables become cards via `data-rotulo`.
- Two visual styles via `data-estilo` on `<html>`: `classico` is `app.css` alone (monochrome, colors only from `--fundo`, `--texto`, `--borda`… variables and `data-paleta`); `devboard` adds `devboard.css`, whose rules are all nested under `[data-estilo="devboard"]`. When restyling a component, check both.

## Testing

xUnit integration tests in `tests/Gsti.Testes`, written in the style of Laravel feature tests. `Base.cs` has `Fabrica` (`WebApplicationFactory<Program>` in the `Testing` environment: in-memory SQLite created per test, temp attachment folder, no `.env`, no CSRF, no background fetch) and `TesteBase` with `Get/Post/Put/Delete`, `EntrarComo()` (admin "Admin de Teste", role Gestor by default), `CriarPessoa()`, `Banco`, and a `Resposta` with Laravel-named assertions (`AssertSee`, `AssertRedirect`, `AssertSessionHasErrors`, `AssertJsonPath`, `Seguir()` = followingRedirects). The flash reaches tests through an `X-Teste-Flash` header. External HTTP is faked with `HttpFalso.Fingir(padrao, json | pedido => resposta)` (URL patterns with `*`) and inspected with `FoiPedido(...)`.

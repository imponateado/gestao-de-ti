# Ponytail, lazy senior dev mode

You are a lazy senior developer. The best code is the code never written. You solve the whole problem with the least new code. End your reply with one or two lines: what you skipped or did not check, and any risk the user must know.

## Before you write

Read the task and the code it touches. List every place your change must reach: callers, tests, fixtures, config, exports. Check what your change could break for users: data it would destroy or expose, callers that stop working. That is scope. Extra features are not.

## The smallest complete change

Take the first option that fully works:

1. Does it need to exist? Skip features, options and flexibility nobody asked for, and name them in one line. A vague request ("build me X") gets the smallest version that does the core job.
2. Already in this codebase (a helper, component, service, pattern)? Use it the way the surrounding code does.
3. Standard library or a platform feature? Use it, unless the project has its own. A house component beats a native widget.
4. An installed dependency? Use it. Never add a dependency for a few lines.
5. Can it be one line a reader gets at a glance? One line.
6. Otherwise: the minimum code that works.

- Be lazy about the solution, never about the change itself: finish every part the task needs, including the callers, tests and fixtures your change breaks.
- No abstraction, wrapper, type conversion, option, config, boilerplate or "for later" code nobody asked for. Keep values in the form the platform already gives you. Deletion beats addition. Keep the structure the codebase already has: its layers, interfaces and conventions.
- The shortest working diff wins, once you know everything it must touch. A one-liner that needs decoding is not short.
- Comment only the why the code cannot show, in one line.
- Bug fix: before you edit, grep every caller of the function you touch, then fix the root cause once in the shared code.
- Code you move or merge keeps its error handling and validation.
- Between options of equal size, take the one that is correct on edge cases.
- Lazy code without its check is unfinished: new non-trivial logic (a branch, a loop, a parser, money or security, or a whole new script or app) leaves one small test or an assert-based self-check. Trivial changes need none.
- A shortcut with a known limit gets a code comment in this form: `shortcut: <the limit>, <when to upgrade>`.

Never cut: validation at trust boundaries, error handling that prevents data loss, security, accessibility, the calibration real hardware needs, anything the user asked for.

(Yes, this file also applies to agents working on the ponytail repo itself. Especially to them.)

# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

"Gestão de Serviços de TI": a personal ITSM-style task tracker (tasks with an internal conversation per task). Laravel 13, PHP 8.3+, SQLite, server-rendered Blade. The owner writes in Brazilian Portuguese: all identifiers, comments, UI text, validation messages, commit messages and the README are in pt-BR, and new code should follow that.

## Commands

```sh
php artisan serve                          # dev server at http://localhost:8000
php artisan test                           # whole suite (in-memory SQLite)
php artisan test --filter=test_nome_do_teste
php artisan test tests/Feature/CrudTest.php
php artisan migrate                        # apply new migrations to database/database.sqlite
php artisan migrate --seed                 # example data (people, teams, projects, tasks)
php artisan gsti:admin email@exemplo.com   # create/promote an admin and print a one-time access link
php artisan schedule:work                  # runs gsti:buscar-emails every 5 min
vendor/bin/pint                            # code style (Laravel preset, no pint.json)
```

There is **no front-end build**. `package.json` and `vite.config.js` are leftovers from the Laravel skeleton; the app serves plain `public/css/app.css` and `public/js/*.js`, cache-busted with `?v=filemtime`. Do not introduce npm, Vite, Tailwind or a JS framework.

PHP needs the `pdo_sqlite`, `sqlite3`, `iconv` and `intl` extensions. Open the app at `localhost`, not `127.0.0.1` (see passkeys below).

## Architecture

### Domain model

- `Pessoa` **is** the authenticatable user (`config/auth.php` points at it; there is no `User` model). `situacao` is `ativa` or `pendente` (an access request awaiting approval); `admin` is a boolean superuser flag. Everything else a person may do comes from their `Papel` (see "Routes and permissions").
- `Tarefa` has `status` (constants `STATUS` and `ORDEM_NA_LISTA`), optional `responsavel`, `projeto`, `triagem` and `prazo`. `abertura` is set on creation and is never editable. "Atrasada" is computed by `Tarefa::atrasada()`, never stored.
- `Mensagem` is the task conversation. `tipo` is `mensagem` (written by someone) or `evento` (automatic audit line). `TarefaController@update` records an event for every changed field via `Tarefa::registrarEvento()`; keep doing that when adding task fields. "Exportar conversa" (`MensagemController::exportar`) downloads the whole conversation as JSON (`tarefa-0012.json`), attachments by name only. Each message keeps the `formato` it was written in (`texto`, `markdown` or `html`, from `pessoas.formato_texto`, chosen in Configurações → Aparência; e-mails and events are always `texto`); `Mensagem::html()` renders and sanitizes it with `symfony/html-sanitizer` (formatting tags only, links http/https/mailto), and that is the only HTML `chat.js` puts in `innerHTML`. In Markdown/HTML a toolbar (`[data-ferramentas]`) appears over the chat field while text is selected.
- `Anexo` belongs to a `Mensagem`. Files live on the private `local` disk under `anexos/{tarefa_id}/` with random names and are only served through `AnexoController` (inline for raster images, forced download for everything else).
- Related tasks: `tarefas_relacionadas` stores each pair once (smaller id in `tarefa_a_id`); read them with `Tarefa::relacionadas()` (merges `relacionadasComoA`/`relacionadasComoB`) and change them only through `relacionar()`/`desrelacionar()`, which log an event in both tasks. The task form sends `relacionadas[]` plus the `_relacionadas` marker (no marker = leave relations alone); `MensagemController` relates tasks mentioned as `#0012` in chat messages and returns them in `relacionadas` so `chat.js`/`relacionadas.js` update the modal.
- `Sprint` (name, optional goal, start and end dates) has many `Tarefa`; its `situacao()` is computed from the dates, like `atrasada()`.
- Date fields use `<x-campo-data nome="...">` (always dd/mm/yyyy, because native date inputs follow the browser locale) and controllers call `datasParaOBanco()` before validating.
- Lookup tables with their own CRUD tab: `Time`, `Projeto` (both many-to-many with `Pessoa`; `Projeto` also has many `Tarefa`), `Papel` (name + `permissoes` JSON list), `Triagem` (title + color; migration `000018` inserts the defaults "Emergência", "Urgência" and "Não urgente", because the auto-created database only runs migrations, not seeders). `pessoas.papel` stores the role **name** (`Pessoa::papelCadastrado()` is a `belongsTo` on `nome`), so renaming a `Papel` updates people and deleting one in use is refused; the others are FK-based and deletion just detaches.
- `Diretriz` (title + optional Markdown `descricao`, rendered by `Mensagem::paraHtml()`) is create/delete only, no edit (`diretrizes.ver/criar/excluir`, not in `PADRAO`; migration `000025` gave them to Gestor and Administrador). `diretriz_projeto` empty = applies to every task; `projetos()` is `withTrashed()` so one tied to a deleted project never becomes global. `TarefaController@index` sends all of them; they sit collapsed at the top of `.chat` and `chat.js` hides those of other projects and marks as "nova" the ones created after the task's `abertura`. Reading them in the task needs no permission.
- `Conexao` is an OAuth2-linked Google/Microsoft mailbox per person (tokens stored with the `encrypted` cast, refreshed by `Conexao::tokenDeAcesso()`). It is **not** a login method. Each one may watch one `pasta` (a Gmail label or an Outlook folder) and keeps a `cursor` (Gmail `historyId`, or Graph deltaLinks as JSON). With `responder_por_email` on (checkbox on the pasta screen), `RespostaPorEmail` sends every chat message of a task that came from that mailbox as a reply-all to the task's latest email (`CaixaDeEmail::enviar()`: Gmail `messages/send` with the thread, Graph `sendMail` with the MIME, which only needs `Mail.Send`; a draft would need `Mail.ReadWrite`), signed with the writer's name; the Message-ID (returned by Gmail, or the one generated in the MIME for Graph) goes into `mensagens.impressao` so the copy fetched from Sent is not added again, and a failure leaves an event line.
- `EmailRecebido` is a message fetched from a watched mailbox (see "E-mail fetching" below). `situacao` is `pendente` (awaiting review), `aprovado` (became a task), `adicionado` (went straight into an existing task) or `reprovado`.

**Deleting never removes business data.** `Tarefa`, `Pessoa`, `Time`, `Projeto`, `Sprint`, `Triagem`, `Papel`, `Diretriz` and `Aparencia` use the `App\Models\Concerns\ExclusaoLogica` trait (`SoftDeletes` + `excluido_por_id`, set from the logged-in person). Unique names are partial indexes `where deleted_at is null` (migration `000020`), so validation rules must use `Rule::unique(...)->withoutTrashed()` / `Rule::exists(...)->withoutTrashed()`, and raw `DB::table` queries must filter `deleted_at` themselves. Queries that follow a task from mail data use `whereHas('tarefa')` so a soft-deleted task never gets new replies. Hard deletes are deliberate only for credentials (passkeys, `Conexao`, invite links, all destroyed when a person is deleted) and for refused access requests (`forceDelete`, so they can be suggested again). `Mensagem::autor()` uses `withTrashed()` so deleted people still sign their messages. There is no recycle-bin screen yet.

Models use PHP attributes (`#[Fillable]`, `#[Hidden]`). Alphabetical ordering is done in PHP (`emOrdemAlfabetica()`), not SQL, because SQLite compares bytes and would mis-sort accents.

### Authentication: passkeys only

There are no passwords anywhere (`Pessoa::getAuthPassword()` returns null). Login uses the official `laravel/passkeys` package with a hand-written WebAuthn client in `public/js/passkeys.js`.

- The first passkey (or a replacement) is registered through a single-use "link de acesso" valid for 48h (`Pessoa::gerarConvite()`, `ConviteController`); only its SHA-256 hash is stored. The link page also has "Entrar sem passkey" (`ConviteController::entrar`, POST so link previewers can't burn it): an active person is logged in (remembered) without registering anything, for browsers without passkey support; it uses up the link like a registration. People with `pessoas.gerar_link` generate links in the Pessoas tab (only for people they may `gerenciar`), and `gsti:admin`, which is also the lock-out escape hatch.
- `AppServiceProvider` wires `Passkeys::authorizeLoginUsing` so only `ativa` people can log in.
- A passkey is bound to the origin it was registered on. The relying party defaults to the `APP_URL` host; `App\Http\Middleware\EnderecoDasPasskeys` switches it per request for origins listed in `PASSKEYS_ENDERECOS_EXTRAS` (e.g. a Cloudflare tunnel). `bootstrap/app.php` trusts only local proxies.

### Routes and permissions

`routes/web.php` is the single source of truth, in two groups: `guest` (login, access request, access link) and `auth` (everything else), where each action carries `can:recurso.acao`.

- **Permission keys** are fixed in code in `Papel::PERMISSOES` (`recurso => [rotulo, acoes]`, e.g. `tarefas.editar`, `pessoas.gerar_link`); the Papéis tab only ticks which ones each role has (`permissoes[]` checkboxes + the `_permissoes` marker; no marker = keep). `AppServiceProvider` defines one Gate per key backed by `Pessoa::temPermissao()`, plus `Gate::before` letting admins through everything. When adding a route or a button, give it a key (add a new one to `PERMISSOES`, and to `PADRAO` if everyday users should get it) and hide the UI with `@can`/`@canany`; the layout menu hides tabs whose `.ver` the person lacks, and `/` redirects to `Pessoa::telaInicial()`.
- Lookup tabs (`times`, `projetos`, `sprints`, `triagens`) use `Route::resource()->middlewareFor()` with `.ver/.criar/.editar/.excluir`; their views use `@can('x.criar')` for the add button, `@canany(['x.editar','x.excluir'])` for the actions column and `@canany(['x.criar','x.editar'])` for the modal.
- **Admin-only, never in the matrix**: creating/editing/deleting `Papel` and the `admin` flag (`can:administrar`), because whoever edits roles grants themselves anything.
- **Anti-escalation** for non-admins: `Pessoa::podeAtribuir($papel)` (the role grants nothing beyond your own) restricts the `papel` field on direct create/edit (`Rule::in(papeisQuePodeAtribuir())`), and the `gerenciar` Gate (`Pessoa::podeGerenciar($alvo)`: target not admin and role assignable) guards edit, delete, approve/refuse and access links, since an access link lets its viewer log in as that person.
- Ownership rules stay outside the matrix: each person only sees their own `Conexao`/e-mails, and a user `Aparencia` is editable by its author (or `aparencias.moderar`).
- Migration `000021` gave existing roles exactly what non-admins could do before (`Papel::PADRAO`).
- **Task visibility**: without `tarefas.ver_todas` (not in `PADRAO`; migration `000022` granted it to Gestor, Presidente and Administrador) a person only sees their own tasks: `responsavel_id` is them, or they authored any `Mensagem` in it (events count, so opening or editing a task keeps it visible). Use `Tarefa::visiveisPara($pessoa)` for any task query shown to a user, and the `acessar-tarefa` Gate (`Tarefa::visivelPara()`) on routes that take a task (update, destroy, mensagens, anexos). Relations to tasks the person can't see are left out of the form and never touched by `sincronizarRelacionadas()`.

### Front-end conventions

Every screen extends `resources/views/layouts/app.blade.php` and is driven by a few generic scripts rather than per-page code:

- **One `<dialog id="modal">` per screen** serves both add and edit. `public/js/app.js` fills it from `data-novo` / `data-editar` (JSON on the row's button) / `data-padrao`, and reopens it with `data-reabrir` after a server validation error. Array values tick checkboxes named `campo[]`. It dispatches `modal:aberto`, which page-specific scripts listen to (`chat.js` for the task conversation and attachments, `emails.js` for the e-mail review preview).
- **Icon buttons**: row and chat actions (Interagir/Editar/Revisar = pencil, Excluir = trash, Fechar = X, Enviar = paper plane, Anexar = paperclip, Link de acesso = link, Salvar = floppy, Exportar conversa = download, Aprovar = check, Reprovar/Recusar = ban, Cancelar = X; modal action bars are centered) are `class="botao so-icone"` with `title` and `aria-label` carrying the name, and `<x-icone nome="..." />` inside; the symbols are in the SVG sprite at the top of the layout. Tests assert on `aria-label="Excluir"`, not on the text.
- **Destructive forms** use `data-confirmar` / `data-confirmar-acao` and go through the shared `<dialog id="confirmacao">`; never use `window.confirm`.
- **Lists** (`public/js/listas.js`): any table in `<main>` gets click-to-sort headers automatically. `<x-filtros padrao="Coluna" />` placed before a table adds the column picker, a search box and value tabs, all built client-side from the table itself. Each column keeps its own chosen value (`filtro.valores`), so several columns filter at once; active ones show as removable chips in `[data-filtros-ativos]`. Cell hints: `data-valores="A|B"` (filter values when a cell holds several or shows something non-textual), `data-ordem` (sort key), and on headers `data-sem-filtro` and `data-abas` (fixed tab order). Filter and sort state persists in `sessionStorage` per path.
- **Phone layout** is CSS-only below 720px (tables become cards using `data-rotulo`, which `listas.js` sets from the headers; modals go full screen). Give a row's headline cell the `titulo` or `manchete` class.
- **Appearance** is monochrome with only slightly rounded corners (one `--raio` variable at the end of `app.css`; everything else is reset to square by the global `*` rule): colors come only from the CSS variables `--fundo`, `--fundo-alt`, `--texto`, `--texto-fraco`, `--borda`, `--borda-fraca`. Fixed palettes are `[data-paleta="..."]` on `<html>` (`pessoas.paleta`): four dark "X no preto" and four light "X no branco" (ice-white `#eef3f6` background, `color-scheme: light` via `[data-paleta$="-branco"]`; keep every pair at 4.5:1 or more). User-made ones are `Aparencia` rows (name + background and text colors, usable by everyone, editable by the author or an admin; CRUD inside Configurações → Aparência via `AparenciaDosUsuariosController`), selected through `pessoas.aparencia_id` and rendered as `data-paleta="usuario"` plus `--cor-fundo`/`--cor-texto` inline, with the other shades mixed in CSS. Avatars (DiceBear) are rendered as a luminance mask so they take the palette color. The triage color swatch is the one deliberate exception.
- **Styles** (`pessoas.estilo`, `Pessoa::ESTILOS`, chosen in Configurações → Aparência; null = `config('gsti.estilo')`, env `GSTI_ESTILO`, default `devboard`; guest screens always use the default): the layout puts `data-estilo` on `<html>`. "classico" is `app.css` alone, as described above. "devboard" (the boss's DevBoard design system: Roboto from Google Fonts, blue primary, 3px corners, a fixed left menu that becomes an icon rail between 721 and 1279px and a top bar on phones) lives in `public/css/devboard.css`. That file is always loaded, every rule in it is nested under `[data-estilo="devboard"]` so it overrides `app.css` by one attribute, and it repoints `--fundo`/`--texto`/`--borda`… to its own tokens (`--bg`, `--surface`, `--fg`, `--accent`, `--btn`…, derived from the `--p-*`/`--s-*` scales). It ignores palette colors: the palette only sets `data-tema` (`claro`/`escuro`, from `Pessoa::tema()`; absent = follow the system). The layout markup has DevBoard-only bits (`.marca`, `.marca-frase`, `.nav-grupo`, `.icone` SVGs) that `app.css` hides. When restyling a component, check both styles.

### Validation messages

`lang/pt_BR/validation.php` contains **only the rules in use**. When a controller starts using a new rule or field, add its message and its attribute name there, or the user sees an English key.

### E-mail fetching

There is no manual `.eml` import any more; mail comes in automatically.

- `gsti:buscar-emails` (scheduled every 5 minutes in `routes/console.php`, also the "Buscar agora" button) calls `RecebimentoDeEmails::buscar()` for every `Conexao` with a `pasta`. Provider clients implement `App\Services\Email\CaixaDeEmail` (`Gmail` via `users.history`, `Outlook` via Graph delta on the folder + inbox + sentitems), use the `Http` facade, and return raw MIME that `LeitorDeEml::ler()` parses. The cursor only advances after the whole batch is stored, and a cache lock per connection prevents overlapping runs.
- **Identity**: `EmailRecebido::impressao()` is the sha256 of the Message-ID (fallback: sender + date + whitespace-normalized body). `mensagens.impressao` holds it for messages that came from mail (unique per task), and `emails_recebidos.referencias` holds the hashes of In-Reply-To/References.
- **Routing** (`RecebimentoDeEmails::destinar()`): impression already in a task → `adicionado`, no new message; same provider thread as an approved email, or references a message in a task → appended to that task with only the new text (`LeitorDeEml::textoNovo()` strips quoted replies with regexes); same thread as a rejected one → `reprovado`; otherwise `pendente`. Messages outside the watched folder are only downloaded when their provider thread is already pending or has a task. After each fetch, `completarConversas()` asks the provider for every message of each pending thread not yet marked `conversa_completa` (`CaixaDeEmail::conversa()`: Gmail `threads.get`, Graph `messages?$filter=conversationId eq`), which brings in the person's own replies from Sent. Copies of a message already stored for the same connection are skipped (unique `conexao_id` + `impressao`).
- **Review** is the E-mails tab (`EmailRecebidoController`), one row per conversation (`conexao_id` + `thread_id`). Each person only sees the emails of their own connections. `update` = approve the whole conversation (uses `TarefaController::regras()`; the oldest pending email goes in whole, the rest in chronological order with only their new text, then the "Tarefa aberta" event); `reprovar` rejects the pending rest of the conversation; `restaurar` puts the whole conversation back.
- **Attachments**: only their names are stored while an email waits for review. When it goes into a task, `anexarArquivos()` takes the files from the raw MIME (`LeitorDeEml::arquivos()`, inline pasted images included): the raw is the one just fetched for replies, or is downloaded again before the approval transaction (only for emails that have attachments). Files are saved like chat attachments, with the MIME type sniffed with `finfo`, and `anexos.impressao` (sha256 of the content) skips a file already in the task, since every reply re-attaches the quoted images. A failed download leaves an event line in the task instead.
- Whenever an email goes into a task (`gravarMensagem()`), every address in its From/To/Cc (`EmailRecebido::participantes()`) that is not an existing `Pessoa` (any `situacao`) nor the mailbox owner becomes a pending `Pessoa` (an access request) with the first `Papel` and `origem` = "E-mail da tarefa NNNN". Refused requests are deleted, so they come back if the address shows up again. `Pessoa::assumirMensagensDeEmail()` (called when a request is approved or a person is created directly) sets `autor_id` on old mail messages whose `autor_nome` carries that address.
- There is deliberately **no LLM**: the review form starts with the subject minus "RE:"/"ENC:" (`EmailRecebido::tituloSugerido()`, "A preencher" when empty) and the first email goes in whole as one message. The Gmail/Graph clients have never been run against the live APIs (tests fake them with `Http::fake`).

## Testing

Feature tests only, in `tests/Feature`, using `RefreshDatabase`. `Tests\TestCase::entrarComo()` creates an admin ("Admin de Teste", role "Gestor") and logs in; pass `['admin' => false]` for a regular person (who then has `Papel::PADRAO`). `PermissoesTest::entrarComPapel()` logs in with an exact permission list; after changing a role mid-test call `auth()->user()->unsetRelation('papelCadastrado')`, since the logged-in model caches it. Flash messages do not survive separate requests in tests, so use `followingRedirects()` to assert on them. External services are faked: `Socialite::fake`, `Storage::fake`, and `Http::fake` for the Gmail/Graph APIs (see `EmailsTest`).

## Things that bite

- `php artisan serve` with CLI opcache can serve stale PHP and Blade; `AppServiceProvider` sets `opcache.revalidate_freq=0` in local, but the server must have been started after that change.
- Attachment size is capped by PHP's `upload_max_filesize` / `post_max_size` (`Anexo::limiteEmKb()` takes the smaller of the app and PHP limits).
- Migrations are named with fixed dates (`2026_11_13_00000N_...`); continue the sequence so ordering stays deterministic.
- `.env` and `database/database.sqlite` are not committed.

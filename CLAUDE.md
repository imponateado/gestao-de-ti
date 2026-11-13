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
vendor/bin/pint                            # code style (Laravel preset, no pint.json)
```

There is **no front-end build**. `package.json` and `vite.config.js` are leftovers from the Laravel skeleton; the app serves plain `public/css/app.css` and `public/js/*.js`, cache-busted with `?v=filemtime`. Do not introduce npm, Vite, Tailwind or a JS framework.

PHP needs the `pdo_sqlite`, `sqlite3`, `iconv` and `intl` extensions. Open the app at `localhost`, not `127.0.0.1` (see passkeys below).

## Architecture

### Domain model

- `Pessoa` **is** the authenticatable user (`config/auth.php` points at it; there is no `User` model). `situacao` is `ativa` or `pendente` (an access request awaiting admin approval); `admin` is a boolean and the only permission, exposed as the `administrar` Gate.
- `Tarefa` has `status` (constants `STATUS` and `ORDEM_NA_LISTA`), optional `responsavel`, `projeto`, `triagem` and `prazo`. `abertura` is set on creation and is never editable. "Atrasada" is computed by `Tarefa::atrasada()`, never stored.
- `Mensagem` is the task conversation. `tipo` is `mensagem` (written by someone) or `evento` (automatic audit line). `TarefaController@update` records an event for every changed field via `Tarefa::registrarEvento()`; keep doing that when adding task fields.
- `Anexo` belongs to a `Mensagem`. Files live on the private `local` disk under `anexos/{tarefa_id}/` with random names and are only served through `AnexoController` (inline for raster images, forced download for everything else).
- `Sprint` (name, optional goal, start and end dates) has many `Tarefa`; its `situacao()` is computed from the dates, like `atrasada()`.
- Date fields use `<x-campo-data nome="...">` (always dd/mm/yyyy, because native date inputs follow the browser locale) and controllers call `datasParaOBanco()` before validating.
- Lookup tables with their own CRUD tab: `Time`, `Projeto` (both many-to-many with `Pessoa`; `Projeto` also has many `Tarefa`), `Papel`, `Triagem` (title + color). `pessoas.papel` stores the role **name**, so renaming a `Papel` updates people and deleting one in use is refused; the others are FK-based and deletion just detaches.
- `Conexao` is an OAuth2-linked Google/Microsoft mailbox per person (tokens stored with the `encrypted` cast, refreshed by `Conexao::tokenDeAcesso()`). It is **not** a login method. Receiving/sending mail through it is not implemented yet.

Models use PHP attributes (`#[Fillable]`, `#[Hidden]`). Alphabetical ordering is done in PHP (`emOrdemAlfabetica()`), not SQL, because SQLite compares bytes and would mis-sort accents.

### Authentication: passkeys only

There are no passwords anywhere (`Pessoa::getAuthPassword()` returns null). Login uses the official `laravel/passkeys` package with a hand-written WebAuthn client in `public/js/passkeys.js`.

- The first passkey (or a replacement) is registered through a single-use "link de acesso" valid for 48h (`Pessoa::gerarConvite()`, `ConviteController`); only its SHA-256 hash is stored. Admins generate links in the Pessoas tab or via `gsti:admin`, which is also the lock-out escape hatch.
- `AppServiceProvider` wires `Passkeys::authorizeLoginUsing` so only `ativa` people can log in.
- A passkey is bound to the origin it was registered on. The relying party defaults to the `APP_URL` host; `App\Http\Middleware\EnderecoDasPasskeys` switches it per request for origins listed in `PASSKEYS_ENDERECOS_EXTRAS` (e.g. a Cloudflare tunnel). `bootstrap/app.php` trusts only local proxies.

### Routes and permissions

`routes/web.php` is the single source of truth, in three groups: `guest` (login, access request, access link), `auth` (everything else), and a nested `can:administrar` group for writes on people and lookup tables. The pattern for lookup tabs is: `index` is visible to everyone logged in, `store/update/destroy` are admin-only, and the Blade view hides the buttons and the modal with `@can('administrar')`.

### Front-end conventions

Every screen extends `resources/views/layouts/app.blade.php` and is driven by a few generic scripts rather than per-page code:

- **One `<dialog id="modal">` per screen** serves both add and edit. `public/js/app.js` fills it from `data-novo` / `data-editar` (JSON on the row's button) / `data-padrao`, and reopens it with `data-reabrir` after a server validation error. Array values tick checkboxes named `campo[]`. It dispatches `modal:aberto`, which page-specific scripts listen to (`chat.js` for the task conversation and attachments, `importar.js` for `.eml` import).
- **Destructive forms** use `data-confirmar` / `data-confirmar-acao` and go through the shared `<dialog id="confirmacao">`; never use `window.confirm`.
- **Lists** (`public/js/listas.js`): any table in `<main>` gets click-to-sort headers automatically. `<x-filtros padrao="Coluna" />` placed before a table adds the column picker, a search box and value tabs, all built client-side from the table itself. Cell hints: `data-valores="A|B"` (filter values when a cell holds several or shows something non-textual), `data-ordem` (sort key), and on headers `data-sem-filtro` and `data-abas` (fixed tab order). Filter and sort state persists in `sessionStorage` per path.
- **Phone layout** is CSS-only below 720px (tables become cards using `data-rotulo`, which `listas.js` sets from the headers; modals go full screen). Give a row's headline cell the `titulo` or `manchete` class.
- **Appearance** is monochrome with only slightly rounded corners (one `--raio` variable at the end of `app.css`; everything else is reset to square by the global `*` rule): colors come only from the CSS variables `--fundo`, `--fundo-alt`, `--texto`, `--texto-fraco`, `--borda`, `--borda-fraca`. Fixed palettes are `[data-paleta="..."]` on `<html>` (`pessoas.paleta`). User-made ones are `Aparencia` rows (name + background and text colors, usable by everyone, editable by the author or an admin; CRUD inside Configurações → Aparência via `AparenciaDosUsuariosController`), selected through `pessoas.aparencia_id` and rendered as `data-paleta="usuario"` plus `--cor-fundo`/`--cor-texto` inline, with the other shades mixed in CSS. Avatars (DiceBear) are rendered as a luminance mask so they take the palette color. The triage color swatch is the one deliberate exception.

### Validation messages

`lang/pt_BR/validation.php` contains **only the rules in use**. When a controller starts using a new rule or field, add its message and its attribute name there, or the user sees an English key.

### LLM import

`ImportacaoController` receives a `.eml`, `LeitorDeEml` parses it, and `SugestorDeTarefa` (the only class that calls the Claude API, via the `anthropic-ai/sdk` PHP package with a JSON-schema output) suggests how to fill the "Nova tarefa" modal. Nothing is saved until the user submits the form, and the LLM output is sanitized as untrusted data. It is disabled (503) without `ANTHROPIC_API_KEY`, and has never been run against the live API.

## Testing

Feature tests only, in `tests/Feature`, using `RefreshDatabase`. `Tests\TestCase::entrarComo()` creates an admin ("Admin de Teste") and logs in; pass `['admin' => false]` for a regular person. Flash messages do not survive separate requests in tests, so use `followingRedirects()` to assert on them. External services are faked: `Socialite::fake`, `Storage::fake`, and a mocked `SugestorDeTarefa`.

## Things that bite

- `php artisan serve` with CLI opcache can serve stale PHP and Blade; `AppServiceProvider` sets `opcache.revalidate_freq=0` in local, but the server must have been started after that change.
- Attachment size is capped by PHP's `upload_max_filesize` / `post_max_size` (`Anexo::limiteEmKb()` takes the smaller of the app and PHP limits).
- Migrations are named with fixed dates (`2026_11_13_00000N_...`); continue the sequence so ordering stays deterministic.
- `.env` and `database/database.sqlite` are not committed.

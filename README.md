# Gestão de Serviços de TI

CRUD de tarefas (chamados) com conversa interna por tarefa, feito em Laravel 13 com SQLite.
Visual propositalmente quadrado e monocromático, sem framework de CSS e sem build de front-end.

## O que tem

- **Tarefas**: título, status, responsável e data de abertura (definida na criação e nunca editável).
- **Interagir**: cada tarefa tem uma conversa. Alterações de título, status e responsável entram nela como registros automáticos.
- **Pessoas**: quem pode ser responsável por tarefas e escrever nas conversas.
- **Importar de e-mail**: em "Nova tarefa", um arquivo `.eml` é lido e enviado a uma LLM (Claude), que sugere o preenchimento da tarefa e da conversa. Nada é gravado antes de você revisar e salvar.

Ainda não há login: na conversa, quem escreve é escolhido no campo "Falando como".

## Como rodar

Requisitos: PHP 8.3+ com as extensões `pdo_sqlite`, `sqlite3`, `iconv` e `intl`, e Composer.

```sh
composer install
cp .env.example .env
php artisan key:generate
touch database/database.sqlite
php artisan migrate --seed
php artisan serve
```

Depois abra http://localhost:8000.

### Importação por IA

Opcional. Defina no `.env`:

```
ANTHROPIC_API_KEY=sua-chave
ANTHROPIC_MODEL=claude-opus-5-5
```

O texto do e-mail (cabeçalhos, corpo e nome dos anexos; o conteúdo dos anexos não) é enviado à API da Anthropic. Sem a chave, o resto do sistema funciona normalmente e o botão "Preencher com IA" avisa que a importação não está configurada.

## Testes

```sh
php artisan test
```

## Onde está cada coisa

- `app/Http/Controllers` e `app/Models`: tarefas, pessoas, mensagens e importação.
- `app/Services`: leitura do `.eml` (`LeitorDeEml`) e chamada à LLM (`SugestorDeTarefa`).
- `resources/views`: telas em Blade.
- `public/css/app.css` e `public/js`: estilo e comportamento dos modais, da conversa e da importação.
- `prototipo.html`: o protótipo estático que deu origem ao projeto.

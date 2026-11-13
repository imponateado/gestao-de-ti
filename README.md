# Gestão de Serviços de TI

CRUD de tarefas (chamados) com conversa interna por tarefa, feito em Laravel 13 com SQLite.
Visual propositalmente quadrado e monocromático, sem framework de CSS e sem build de front-end.

## O que tem

- **Login**: cada pessoa entra com e-mail e senha, ou com uma passkey (digital, rosto ou PIN do aparelho). Quem não tem conta pede acesso na tela de login e entra depois que um administrador aprova.
- **Tarefas**: título, status (Aberta, Em andamento, Pausada, Concluída), responsável e data de abertura (definida na criação e nunca editável).
- **Interagir**: cada tarefa tem uma conversa, assinada por quem está logado. Alterações de título, status e responsável entram nela como registros automáticos.
- **Pessoas**: os usuários do sistema. Qualquer um pode solicitar a adição de alguém; só administradores criam direto, editam, excluem, aprovam e recusam.
- **Configurações**: papéis (só administradores), aparência (paleta de cores de cada pessoa) e passkeys de cada pessoa.
- **Importar de e-mail**: em "Nova tarefa", um arquivo `.eml` é lido e enviado a uma LLM (Claude), que sugere o preenchimento da tarefa e da conversa. Nada é gravado antes de você revisar e salvar.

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

Depois abra http://localhost:8000 (use `localhost`, não `127.0.0.1`: as passkeys ficam presas ao endereço).

O `--seed` cria três pessoas de exemplo, sem passkey. Para entrar, crie ou promova um administrador pelo terminal:

```sh
php artisan gsti:admin fulano@exemplo.com
```

### Importação por IA
O comando mostra um link de acesso. Abra-o no navegador e cadastre a passkey. É também a saída de emergência se o único administrador perder o aparelho.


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

- `app/Http/Controllers` e `app/Models`: login, tarefas, pessoas, mensagens, papéis, aparência e importação.
- `routes/web.php`: o que exige login e o que é só de administradores.
- `app/Services`: leitura do `.eml` (`LeitorDeEml`) e chamada à LLM (`SugestorDeTarefa`).
- `resources/views`: telas em Blade.
- `public/css/app.css` e `public/js`: estilo e comportamento dos modais, da conversa e da importação.
- `prototipo.html`: o protótipo estático que deu origem ao projeto.

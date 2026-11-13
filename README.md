# Gestão de Serviços de TI

CRUD de tarefas (chamados) com conversa interna por tarefa, feito em Laravel 13 com SQLite.
Visual propositalmente quadrado e monocromático, sem framework de CSS e sem build de front-end.

## O que tem

- **Login só por passkey**: a digital, o rosto ou o PIN do aparelho. Não existe senha. Quem não tem conta pede acesso na tela de login e entra depois que um administrador aprova.
- **Link de acesso**: de uso único e com validade de 48 horas, é como alguém cadastra a primeira passkey (ou uma nova, se perdeu o aparelho). Administradores geram na aba Pessoas.
- **Tarefas**: título, status (Aberta, Em andamento, Pausada, Concluída), responsável, data de abertura (definida na criação e nunca editável) e prazo opcional. Passado o prazo sem concluir, a tarefa ganha a etiqueta "Atrasada".
- **Interagir**: cada tarefa tem uma conversa, assinada por quem está logado. Alterações de título, status e responsável entram nela como registros automáticos.
- **Pessoas**: os usuários do sistema. Qualquer um pode solicitar a adição de alguém; só administradores criam direto, editam, excluem, aprovam e recusam.
- **Fotos de perfil**: desenhos gerados pelo serviço [DiceBear](https://www.dicebear.com/), sempre o mesmo para a mesma pessoa. O navegador busca a imagem direto de lá; o que vai na URL é um código derivado do número da pessoa, nunca nome ou e-mail.
- **Times**: cadastro simples de times. Uma pessoa pode estar em nenhum, um ou vários; todos veem a lista, só administradores alteram.
- **Projetos**: igual aos times, mas separado: um cadastro de projetos, e cada pessoa pode estar em nenhum, um ou vários.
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

O comando mostra um link de acesso. Abra-o no navegador e cadastre a passkey. É também a saída de emergência se o único administrador perder o aparelho.

### Acesso por túnel ou outro endereço

A passkey pertence ao endereço em que foi cadastrada. Para o sistema atender também por outro endereço além do `APP_URL` (um túnel da Cloudflare, por exemplo), liste-o no `.env`:

```
PASSKEYS_ENDERECOS_EXTRAS=https://*.trycloudflare.com
```

Cada endereço tem as suas passkeys: a cadastrada em `localhost` não vale no túnel, e vice-versa. O túnel precisa rodar na mesma máquina do servidor.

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

- `app/Http/Controllers` e `app/Models`: login, tarefas, pessoas, times, projetos, mensagens, papéis, aparência e importação.
- `routes/web.php`: o que exige login e o que é só de administradores.
- `app/Services`: leitura do `.eml` (`LeitorDeEml`) e chamada à LLM (`SugestorDeTarefa`).
- `resources/views`: telas em Blade.
- `public/css/app.css` e `public/js`: estilo e comportamento dos modais, da conversa e da importação.
- `prototipo.html`: o protótipo estático que deu origem ao projeto.

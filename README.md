# Gestão de Serviços de TI

CRUD de tarefas (chamados) com conversa interna por tarefa, feito em Laravel 13 com SQLite.
Visual propositalmente quadrado e monocromático, sem framework de CSS e sem build de front-end.

## O que tem

- **Login só por passkey**: a digital, o rosto ou o PIN do aparelho. Não existe senha. Quem não tem conta pede acesso na tela de login e entra depois que um administrador aprova.
- **Link de acesso**: de uso único e com validade de 48 horas, é como alguém cadastra a primeira passkey (ou uma nova, se perdeu o aparelho). Administradores geram na aba Pessoas.
- **Tarefas**: título, status (Aberta, Em andamento, Pausada, Concluída), responsável, projeto, triagem e sprint (opcionais), data de abertura (definida na criação e nunca editável) e prazo opcional. Passado o prazo sem concluir, a tarefa ganha a etiqueta "Atrasada".
- **Interagir**: cada tarefa tem uma conversa, assinada por quem está logado. Alterações de título, status e responsável entram nela como registros automáticos.
- **Anexos**: cada mensagem da conversa pode levar até 5 arquivos (também dá para colar um print). Imagens aparecem em miniatura; os outros viram link para baixar. Ficam em `storage/app/private` e só quem está logado os abre.
- **Pessoas**: os usuários do sistema. Qualquer um pode solicitar a adição de alguém; só administradores criam direto, editam, excluem, aprovam e recusam.
- **Fotos de perfil**: desenhos gerados pelo serviço [DiceBear](https://www.dicebear.com/), sempre o mesmo para a mesma pessoa. O navegador busca a imagem direto de lá; o que vai na URL é um código derivado do número da pessoa, nunca nome ou e-mail.
- **Times**: cadastro simples de times. Uma pessoa pode estar em nenhum, um ou vários; todos veem a lista, só administradores alteram.
- **Projetos**: igual aos times, mas separado: um cadastro de projetos, e cada pessoa pode estar em nenhum, um ou vários.
- **Filtros e ordenação**: toda lista tem uma barra de filtro: à esquerda escolhe-se a coluna e à direita aparecem, em abas, os valores dela (começando por "Todos"). Na mesma barra há uma busca, que procura em todas as colunas. Clicar no nome de uma coluna ordena por ela.
- **Sprints**: períodos de trabalho com nome, objetivo, início e fim. A situação (Planejada, Em andamento, Encerrada) sai das datas, e a lista mostra quantas tarefas de cada sprint estão concluídas. Cada tarefa pode pertencer a uma sprint.
- **Triagem**: cadastro de classificações com título e cor (só administradores alteram). Cada tarefa pode ter uma; na lista de tarefas aparece só a cor.
- **Papéis**: cadastro dos papéis que uma pessoa pode ter (Analista, Gestor...). Todos veem a lista, só administradores alteram.
- **Telefone**: abaixo de 720px de largura as abas rolam para o lado, as tabelas viram cartões (tocar no cartão abre o registro), os modais ocupam a tela toda e a ordenação vai para uma seleção "Ordenar por".
- **Configurações**: aparência, passkeys e conexões, todas de cada pessoa. Em aparência escolhe-se uma das aparências fixas (quatro prontas e a automática) ou uma das aparências dos usuários, e o modo do chat (balões ou lista).
- **Aparências dos usuários**: qualquer pessoa adiciona uma aparência com nome e duas cores (fundo e texto), e todos podem usá-la. Só quem criou ou um administrador edita e exclui; ao excluir, quem a usava volta para a automática.
- **Importar de e-mail**: em "Nova tarefa", um arquivo `.eml` é lido e enviado a uma LLM (Claude), que sugere o preenchimento da tarefa e da conversa. Nada é gravado antes de você revisar e salvar.

## Como rodar

Requisitos: PHP 8.3+ com as extensões `pdo_sqlite`, `sqlite3`, `iconv` e `intl`, e Composer.

```sh
composer install
cp .env.example .env
php artisan key:generate
php artisan migrate --seed
php artisan serve
```

O banco (`database/database.sqlite`) não precisa ser criado à mão: se o arquivo não existir, o sistema o cria e aplica as migrations sozinho ao iniciar. O `migrate --seed` continua ali só pelos dados de exemplo; sem ele o banco começa vazio.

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

### Tamanho dos anexos

O sistema aceita até 10 MB por arquivo, mas o PHP costuma vir limitado a 2 MB por arquivo e 8 MB por envio. Vale o menor dos dois. Para liberar os 10 MB, ajuste no `php.ini` (ou num arquivo em `conf.d`) e reinicie o servidor:

```
upload_max_filesize = 10M
post_max_size = 55M
```

### Conexões (OAuth2)

Em Configurações → Conexões cada pessoa pode entrar com a conta Google ou Microsoft dela e autorizar o sistema a ler e enviar e-mails em seu nome. Isso não é login: quem entra no sistema continua sendo a passkey. Um provedor só aparece depois de configurado no `.env`:

```
GOOGLE_CLIENT_ID=
GOOGLE_CLIENT_SECRET=
MICROSOFT_CLIENT_ID=
MICROSOFT_CLIENT_SECRET=
MICROSOFT_TENANT=common
```

As credenciais vêm de um aplicativo OAuth criado no Google Cloud Console e no portal do Azure (Microsoft Entra). O endereço de retorno a cadastrar lá aparece, para administradores, na própria tela de Conexões. As permissões pedidas são as de identificar a conta, ler e-mails e enviar e-mails. Os tokens recebidos ficam cifrados no banco com a chave do app (`APP_KEY`).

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
- `public/css/app.css` e `public/js`: estilo e comportamento dos modais, das listas (filtros e ordenação), da conversa e da importação.
- `prototipo.html`: o protótipo estático que deu origem ao projeto.

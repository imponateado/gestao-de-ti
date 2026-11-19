# Gestão de Serviços de TI

CRUD de tarefas (chamados) com conversa interna por tarefa, feito em Laravel 13 com SQLite.
Visual propositalmente quadrado e monocromático, sem framework de CSS e sem build de front-end.

## O que tem

- **Login só por passkey**: a digital, o rosto ou o PIN do aparelho. Não existe senha. Quem não tem conta pede acesso na tela de login e entra depois que alguém com permissão aprova.
- **Link de acesso**: de uso único e com validade de 48 horas, é como alguém cadastra a primeira passkey (ou uma nova, se perdeu o aparelho). É gerado na aba Pessoas por quem tem a permissão.
- **Tarefas**: título, status (Aberta, Em andamento, Pausada, Concluída), responsável, projeto, triagem e sprint (opcionais), data de abertura (definida na criação e nunca editável) e prazo opcional. Passado o prazo sem concluir, a tarefa ganha a etiqueta "Atrasada".
- **Tarefas relacionadas**: na aba Informações, escolha outras tarefas pelo número ou título; a relação vale nos dois sentidos, fica registrada na conversa das duas e clicar na etiqueta abre a outra tarefa. Escrever `#0012` numa mensagem também relaciona, e o número vira link. Na lista, "↔ 2" mostra quantas relacionadas a tarefa tem.
- **Interagir**: cada tarefa tem uma conversa, assinada por quem está logado. Alterações de título, status e responsável entram nela como registros automáticos.
- **Anexos**: cada mensagem da conversa pode levar até 5 arquivos (também dá para colar um print). Imagens aparecem em miniatura; os outros viram link para baixar. Ficam em `storage/app/private` e só quem está logado os abre.
- **Pessoas**: os usuários do sistema. Solicitar a adição de alguém, criar direto, editar, excluir, aprovar, recusar e gerar link de acesso dependem do papel (veja Permissões).
- **Fotos de perfil**: desenhos gerados pelo serviço [DiceBear](https://www.dicebear.com/), sempre o mesmo para a mesma pessoa. O navegador busca a imagem direto de lá; o que vai na URL é um código derivado do número da pessoa, nunca nome ou e-mail.
- **Times**: cadastro simples de times. Uma pessoa pode estar em nenhum, um ou vários; quem vê e quem altera depende do papel.
- **Projetos**: igual aos times, mas separado: um cadastro de projetos, e cada pessoa pode estar em nenhum, um ou vários.
- **Filtros e ordenação**: toda lista tem uma barra de filtro: à esquerda escolhe-se a coluna e à direita aparecem, em abas, os valores dela (começando por "Todos"). Na mesma barra há uma busca, que procura em todas as colunas. Clicar no nome de uma coluna ordena por ela.
- **Sprints**: períodos de trabalho com nome, objetivo, início e fim. A situação (Planejada, Em andamento, Encerrada) sai das datas, e a lista mostra quantas tarefas de cada sprint estão concluídas. Cada tarefa pode pertencer a uma sprint.
- **Triagem**: cadastro de classificações com título e cor. Todo banco começa com "Emergência" (vermelho), "Urgência" (amarelo) e "Não urgente" (verde). Cada tarefa pode ter uma; na lista de tarefas aparece só a cor.
- **Diretrizes**: regras de trabalho ("todos os projetos usam skeleton loading"), com título e descrição em Markdown. Sem projeto marcado vale para todas as tarefas; com projetos, só para as deles. Aparecem recolhidas no topo da conversa da tarefa, marcadas como "nova" quando foram criadas depois da abertura. Só se criam e excluem (sem edição); a aba é de Gestor e Administrador, mas todo mundo lê as diretrizes na tarefa.
- **Wiki**: páginas com título (único) e conteúdo em Markdown, em ordem alfabética; clicar no título abre o texto. Todo mundo lê, cria e edita; excluir é de Gestor e Administrador. Num banco que já existia, a tabela é criada sozinha ao iniciar e os papéis ganham essas permissões.
- **Papéis**: cadastro dos papéis que uma pessoa pode ter (Analista, Gestor...), cada um com as suas permissões. Só administradores criam, editam e excluem papéis.
- **Telefone**: abaixo de 720px de largura as abas rolam para o lado, as tabelas viram cartões (tocar no cartão abre o registro), os modais ocupam a tela toda e a ordenação vai para uma seleção "Ordenar por".
- **Configurações**: aparência, passkeys e conexões, todas de cada pessoa. Em aparência escolhe-se o estilo (DevBoard, com menu lateral, fonte Roboto e o azul do Design System do DevBoard, ou Clássico, monoespaçado e monocromático; quem não escolheu usa o padrão de `GSTI_ESTILO` no `.env`), uma das aparências fixas (oito prontas: quatro "X no preto", escuras, e quatro "X no branco", claras sobre um branco-gelo; e a automática) ou uma das aparências dos usuários, e o modo do chat (balões ou lista).
- **Aparências dos usuários**: qualquer pessoa adiciona uma aparência com nome e duas cores (fundo e texto), e todos podem usá-la. Só quem criou ou quem tem a permissão de moderar edita e exclui; ao excluir, quem a usava volta para a automática.
- **E-mails**: o sistema lê a pasta (no Gmail, o marcador) que cada pessoa escolheu na conta conectada e traz os e-mails para a aba E-mails. Lá eles aparecem agrupados por conversa, já com as suas respostas que ficam nos Enviados, e cada conversa é aprovada (vira uma tarefa, com a conversa inteira em ordem e os anexos de cada e-mail presos à mensagem dele; um arquivo repetido no histórico das respostas entra uma vez só) ou reprovada. Quem participa de uma conversa aprovada (De, Para ou Cc) e ainda não está no sistema vira uma solicitação de adição na aba Pessoas; aprovada, as mensagens antigas dela nas tarefas passam a ser dela. Respostas de uma conversa que já virou tarefa entram direto na conversa dela, sem nova revisão; as de uma conversa reprovada ficam de fora. Cada e-mail é identificado pelo sha256 do Message-ID, então o mesmo e-mail nunca entra duas vezes, mesmo chegando pela caixa de duas pessoas.

### Permissões

O que cada pessoa pode fazer vem do papel dela. Na aba Papéis, o administrador marca, para cada papel, as permissões por recurso: ver, criar, editar e excluir tarefas, sprints, times, projetos e triagens; escrever na conversa das tarefas; usar os e-mails (conectar contas e revisar); ver, solicitar, criar, editar, excluir, aprovar pessoas e gerar link de acesso; ver papéis; moderar aparências de outras pessoas. Sem "ver", a aba some do menu.

Administradores (`pessoas.admin`) podem tudo, qualquer que seja o papel, e só eles criam e editam papéis e tornam alguém administrador. Quem não é administrador só dá a alguém um papel que não permite nada além do seu, e só edita, exclui, aprova ou gera link de quem não é administrador e não tem papel mais forte. Isso evita que alguém crie uma pessoa com mais poder, pegue o link de acesso dela e entre como ela.

Os papéis que já existiam começam com o que quem não é administrador já podia fazer: tudo em tarefas e e-mails, solicitar pessoas e ver os cadastros.

Na aba Tarefas, cada pessoa vê só as suas: as de que é responsável e aquelas em cuja conversa já aparece (inclusive por ter aberto ou editado a tarefa). Quem tem a permissão "Ver as de todos" vê todas; ela começa marcada para Gestor, Presidente e Administrador. Tarefas alheias também não abrem pelo endereço direto, nem os anexos delas.

### Excluir não apaga

Tarefas, pessoas, times, projetos, sprints, triagens, papéis e aparências têm exclusão lógica: excluir esconde o registro de todas as telas, mas ele continua no banco com a data e quem excluiu (`deleted_at` e `excluido_por_id`), junto com a conversa e os anexos de uma tarefa. O nome de algo excluído fica livre para um cadastro novo. Por enquanto não há tela de lixeira; restaurar é pelo banco (`restore()`).

O que é apagado de verdade: passkeys, contas de e-mail conectadas e links de acesso (ao excluir uma pessoa, as dela também), e solicitações de adição recusadas, que assim podem voltar a ser sugeridas.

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

Na tela de escolher a pasta há também a opção **Responder por e-mail**: ligada, tudo o que for escrito na conversa de uma tarefa que veio daquela caixa sai por ela como resposta a todos da conversa, com o nome de quem escreveu embaixo. Se o envio falhar, a mensagem fica na tarefa com um aviso logo abaixo.

### Busca de e-mails

Depois de conectar a conta, clique em "Escolher marcador" (Gmail) ou "Escolher pasta" (Microsoft) na tela de Conexões. Na primeira busca vem tudo o que já está naquela pasta, de qualquer data (numa pasta cheia ela demora e enche a aba E-mails); depois, só o que chegar. No Gmail, o jeito mais simples é criar um marcador (por exemplo, «GSTI») e um filtro que o aplique, ou marcar à mão os e-mails que devem virar tarefa.

A busca roda a cada 5 minutos pelo agendador do Laravel, que precisa ficar rodando ao lado do servidor:

```sh
php artisan schedule:work
```

Sem ele, a aba E-mails ainda tem o botão "Buscar agora". Também dá para buscar pelo terminal com `php artisan gsti:buscar-emails`.

Ao revisar, o título da tarefa já vem com o assunto do e-mail (sem "RE:", "ENC:"...), ou "A preencher" quando não há assunto, e o e-mail inteiro entra como a primeira mensagem da conversa.

## Testes

```sh
php artisan test
```

## Onde está cada coisa

- `app/Http/Controllers` e `app/Models`: login, tarefas, pessoas, times, projetos, mensagens, papéis, aparência e e-mails recebidos.
- `routes/web.php`: o que exige login e a permissão que cada ação pede (a lista de permissões fica em `App\Models\Papel::PERMISSOES`).
- `app/Services`: clientes do Gmail e do Microsoft Graph (`Email/`), o destino de cada e-mail recebido (`RecebimentoDeEmails`) e a leitura do e-mail bruto (`LeitorDeEml`).
- `resources/views`: telas em Blade.
- `public/css/app.css` e `public/js`: estilo e comportamento dos modais, das listas (filtros e ordenação), da conversa e da revisão de e-mails.
- `prototipo.html`: o protótipo estático que deu origem ao projeto.

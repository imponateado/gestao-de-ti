# Gestão de Serviços de TI

Um gerenciador de chamados (tarefas) para equipes de TI, com uma conversa interna em cada tarefa, e-mails que viram tarefas.

## Como rodar

Requisito: [SDK do .NET 10](https://dotnet.microsoft.com/download).

```sh
git clone <este repositório>
cd gsti/src/Gsti
cp .env.example .env
dotnet run
```

Abra http://localhost:8000. Use `localhost`, não `127.0.0.1`, porque a passkey só vale no endereço em que foi cadastrada.

O banco (`database/database.sqlite`) é criado sozinho na primeira execução, já com os perfis e as triagens padrão. A `APP_KEY` também é gerada e gravada no `.env` se estiver vazia.

Para criar o primeiro acesso:

```sh
dotnet run -- gsti:admin user@domain.com
```

O comando cria (ou promove) um administrador e mostra o link de acesso para cadastrar a passkey. Ele também serve como saída de emergência se o único administrador perder o aparelho.

Outros comandos:

```sh
dotnet run -- gsti:buscar-emails   # busca os e-mails agora
```

## Licença

[AGPLv3](LICENSE)

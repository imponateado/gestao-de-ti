# Gestão de Serviços de TI — versão ASP.NET Core

A mesma aplicação do projeto Laravel ao lado, em C# (ASP.NET Core 10, MVC + Razor, EF Core com SQLite).
O que cada função do PHP virou está em [MAPA.md](MAPA.md).

## Rodar

```sh
cd src/Gsti
dotnet run                                   # http://localhost:8000 (abra por localhost, por causa das passkeys)
dotnet run -- gsti:admin email@exemplo.com   # cria/promove um administrador e mostra o link de acesso
dotnet run -- gsti:buscar-emails             # busca os e-mails agora (o site já faz isso a cada 5 min)

cd ../..
dotnet test                                  # os 98 testes (banco em memória, HTTP externo falso)
```

A configuração vem do `src/Gsti/.env`, no mesmo formato do Laravel (variáveis de ambiente valem por cima).
Sem `APP_KEY`, uma é gerada e gravada lá na primeira execução. Chaves usadas: `APP_KEY`, `APP_URL`,
`APP_TIMEZONE`, `GSTI_ESTILO`, `PASSKEYS_ENDERECOS_EXTRAS`, `GOOGLE_CLIENT_ID/SECRET`,
`MICROSOFT_CLIENT_ID/SECRET/TENANT`, `DB_DATABASE` (padrão `database/database.sqlite`) e `STORAGE_PATH`
(padrão `storage/app/private`).

## Levar os dados do Laravel

As tabelas e colunas são as mesmas, os tokens das conexões usam o formato de cifra do Laravel e as passkeys
o formato do `web-auth/webauthn-lib`. Basta copiar:

```sh
cp ../.env src/Gsti/.env                                  # a mesma APP_KEY: tokens, avatares e passkeys continuam valendo
mkdir -p src/Gsti/database src/Gsti/storage/app
cp ../database/database.sqlite src/Gsti/database/
cp -r ../storage/app/private src/Gsti/storage/app/
```

Ajuste `APP_URL` para `http://localhost:8000` se ela estiver diferente: a passkey só vale no endereço em
que foi cadastrada.

## O que mudou em relação ao Laravel

- A busca agendada de e-mails roda dentro do próprio site (`BuscaAgendada`); não há `schedule:work`.
- O esquema nasce inteiro na primeira execução (`EnsureCreated`), com os papéis e as triagens que as
  migrations inseriam. Para mudar o esquema daqui em diante, o caminho é adotar as migrations do EF.
- O OAuth com Google e Microsoft é feito à mão (sem Socialite), com o mesmo fluxo e a checagem do `state`.
- As mensagens de erro das passkeys, que no pacote saíam em inglês, estão em português.
- O `Directory.Build.props` tem um `AllowMissingPrunePackageData`: o .NET do CachyOS veio sem o
  `aspnet-targeting-pack`. Com esse pacote instalado, a linha pode sair.

<?php

use App\Models\Papel;
use App\Models\Pessoa;
use Illuminate\Support\Facades\Artisan;
use Illuminate\Support\Facades\Validator;

// Cria um administrador (ou promove uma pessoa existente e redefine a senha dela).
// É assim que nasce o primeiro acesso, já que não há ninguém para aprová-lo.
Artisan::command('gsti:admin {email? : E-mail de quem será administrador} {--nome=} {--senha=}', function () {
    $email = $this->argument('email') ?: $this->ask('E-mail');
    $pessoa = Pessoa::where('email', $email)->first();

    $nome = $this->option('nome') ?: ($pessoa?->nome ?? $this->ask('Nome'));
    $senha = $this->option('senha') ?: $this->secret('Senha (mínimo 8 caracteres)');

    $validador = Validator::make(
        ['email' => $email, 'nome' => $nome, 'senha' => $senha],
        ['email' => ['required', 'email'], 'nome' => ['required', 'string', 'max:120'], 'senha' => ['required', 'string', 'min:8']],
    );
    if ($validador->fails()) {
        foreach ($validador->errors()->all() as $erro) {
            $this->error($erro);
        }

        return 1;
    }

    $dados = ['nome' => $nome, 'senha' => $senha, 'situacao' => Pessoa::ATIVA, 'admin' => true];

    if ($pessoa) {
        $pessoa->update($dados);
        $this->info("{$pessoa->nome} agora é administrador, com a senha informada.");
    } else {
        Pessoa::create($dados + [
            'email' => $email,
            'time' => 'Administração',
            'papel' => Papel::emOrdemAlfabetica()->first()?->nome ?? 'Administrador',
        ]);
        $this->info("Administrador {$nome} criado. Entre com {$email}.");
    }

    return 0;
})->purpose('Cria um administrador ou promove uma pessoa existente');

<?php

use App\Models\Conexao;
use App\Models\Papel;
use App\Models\Pessoa;
use App\Services\RecebimentoDeEmails;
use Illuminate\Support\Facades\Artisan;
use Illuminate\Support\Facades\Schedule;
use Illuminate\Support\Facades\Validator;

// Cria um administrador (ou promove uma pessoa existente) e mostra um link de acesso
// para ela cadastrar a passkey. É assim que nasce o primeiro acesso ao sistema, e também
// a saída de emergência se o único administrador perder o aparelho.
Artisan::command('gsti:admin {email? : E-mail de quem será administrador} {--nome=}', function () {
    $email = $this->argument('email') ?: $this->ask('E-mail');
    $pessoa = Pessoa::where('email', $email)->first();
    $nome = $this->option('nome') ?: ($pessoa?->nome ?? $this->ask('Nome'));

    $validador = Validator::make(
        ['email' => $email, 'nome' => $nome],
        ['email' => ['required', 'email'], 'nome' => ['required', 'string', 'max:120']],
    );
    if ($validador->fails()) {
        foreach ($validador->errors()->all() as $erro) {
            $this->error($erro);
        }

        return 1;
    }

    if ($pessoa) {
        $pessoa->update(['nome' => $nome, 'situacao' => Pessoa::ATIVA, 'admin' => true]);
        $this->info("{$pessoa->nome} agora é administrador.");
    } else {
        $pessoa = Pessoa::create([
            'nome' => $nome,
            'email' => $email,
            'papel' => Papel::emOrdemAlfabetica()->first()?->nome ?? 'Administrador',
            'situacao' => Pessoa::ATIVA,
            'admin' => true,
        ]);
        $this->info("Administrador {$nome} criado.");
    }

    $this->line('Abra este link no navegador para cadastrar a passkey (uso único, vale '.Pessoa::HORAS_DO_CONVITE.' horas):');
    $this->line($pessoa->gerarConvite());

    return 0;
})->purpose('Cria ou promove um administrador e gera o link de acesso dele');

// Lê as caixas de e-mail conectadas (só as que têm uma pasta escolhida) e registra o que chegou:
// e-mail novo vai para a revisão na aba E-mails; resposta de conversa que já é tarefa entra nela.
Artisan::command('gsti:buscar-emails', function (RecebimentoDeEmails $recebimento) {
    $conexoes = Conexao::whereNotNull('pasta')->with('pessoa')->get()->filter->buscaEmails();

    foreach ($conexoes as $conexao) {
        $novos = $recebimento->buscar($conexao);
        $conta = Conexao::PROVEDORES[$conexao->provedor].' de '.$conexao->pessoa->nome;
        $conexao->erro_de_busca
            ? $this->warn("{$conta}: {$conexao->erro_de_busca}")
            : $this->line("{$conta}: {$novos} e-mail(s) novo(s).");
    }

    return 0;
})->purpose('Busca e-mails novos nas contas conectadas');

// Agenda (rode `php artisan schedule:work` ao lado do servidor). A fila processa as sugestões
// da IA para os e-mails novos; sem um worker separado, é o próprio agendador que a esvazia.
Schedule::command('gsti:buscar-emails')->everyFiveMinutes()->withoutOverlapping();
Schedule::command('queue:work --stop-when-empty --max-time=240')->everyMinute()->withoutOverlapping();

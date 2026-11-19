<?php

use App\Http\Controllers\AnexoController;
use App\Http\Controllers\AparenciaController;
use App\Http\Controllers\AparenciaDosUsuariosController;
use App\Http\Controllers\AutenticacaoController;
use App\Http\Controllers\ConexaoController;
use App\Http\Controllers\ConviteController;
use App\Http\Controllers\DiretrizController;
use App\Http\Controllers\EmailRecebidoController;
use App\Http\Controllers\MensagemController;
use App\Http\Controllers\PapelController;
use App\Http\Controllers\PedidoDeAcessoController;
use App\Http\Controllers\PessoaController;
use App\Http\Controllers\ProjetoController;
use App\Http\Controllers\SprintController;
use App\Http\Controllers\TarefaController;
use App\Http\Controllers\TimeController;
use App\Http\Controllers\TriagemController;
use App\Models\Conexao;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Route;

// --- Sem login: entrar, pedir acesso e usar um link de acesso
Route::middleware('guest')->group(function () {
    // A entrada em si (conferir a passkey) é feita pelas rotas do pacote laravel/passkeys.
    Route::get('entrar', [AutenticacaoController::class, 'formulario'])->name('login');

    Route::get('pedir-acesso', [PedidoDeAcessoController::class, 'formulario'])->name('pedir-acesso');
    Route::post('pedir-acesso', [PedidoDeAcessoController::class, 'store'])->middleware('throttle:10,1');

    // Link de acesso: cadastrar uma passkey sem estar logado (primeiro acesso ou aparelho perdido).
    Route::get('acesso/{pessoa}/{codigo}', [ConviteController::class, 'formulario'])->name('convite.formulario');
    Route::get('acesso/{pessoa}/{codigo}/opcoes', [ConviteController::class, 'opcoes'])->middleware('throttle:10,1')->name('convite.opcoes');
    Route::post('acesso/{pessoa}/{codigo}', [ConviteController::class, 'store'])->middleware('throttle:10,1')->name('convite.store');
    // Para navegadores sem passkey: o link (que já dá acesso à conta) entra direto, sem cadastrar nada.
    Route::post('acesso/{pessoa}/{codigo}/entrar', [ConviteController::class, 'entrar'])->middleware('throttle:10,1')->name('convite.entrar');
});

// --- Com login
Route::middleware('auth')->group(function () {
    Route::post('sair', [AutenticacaoController::class, 'sair'])->name('sair');

    // A raiz leva à primeira aba que a pessoa pode ver (normalmente Tarefas).
    Route::get('/', fn (Request $request) => redirect($request->user()->telaInicial()));

    // Cada ação pede a permissão "recurso.ação" do papel da pessoa (ver Papel::PERMISSOES).
    // Administradores passam por todas.
    Route::resource('tarefas', TarefaController::class)
        ->only(['index', 'store', 'update', 'destroy'])
        ->parameters(['tarefas' => 'tarefa'])
        ->middlewareFor('index', 'can:tarefas.ver')
        ->middlewareFor('store', 'can:tarefas.criar')
        ->middlewareFor('update', ['can:tarefas.editar', 'can:acessar-tarefa,tarefa'])
        ->middlewareFor('destroy', ['can:tarefas.excluir', 'can:acessar-tarefa,tarefa']);

    Route::get('tarefas/{tarefa}/mensagens', [MensagemController::class, 'index'])->middleware(['can:tarefas.ver', 'can:acessar-tarefa,tarefa'])->name('tarefas.mensagens.index');
    Route::get('tarefas/{tarefa}/mensagens/exportar', [MensagemController::class, 'exportar'])->middleware(['can:tarefas.ver', 'can:acessar-tarefa,tarefa'])->name('tarefas.mensagens.exportar');
    Route::post('tarefas/{tarefa}/mensagens', [MensagemController::class, 'store'])->middleware(['can:tarefas.comentar', 'can:acessar-tarefa,tarefa'])->name('tarefas.mensagens.store');
    Route::get('anexos/{anexo}', [AnexoController::class, 'show'])->middleware('can:tarefas.ver')->name('anexos.show');

    // E-mails trazidos das contas conectadas, esperando revisão. Cada pessoa vê e revisa só os das
    // próprias contas (o controller confere): aprovar cria a tarefa, reprovar deixa a conversa de fora.
    Route::middleware('can:emails.usar')->group(function () {
        Route::get('emails', [EmailRecebidoController::class, 'index'])->name('emails.index');
        Route::post('emails/buscar', [EmailRecebidoController::class, 'buscar'])->middleware('throttle:6,1')->name('emails.buscar');
        // Aprovar cria uma tarefa: pede também a permissão de criar tarefas.
        Route::put('emails/{email}', [EmailRecebidoController::class, 'update'])->middleware('can:tarefas.criar')->name('emails.update');
        Route::post('emails/{email}/reprovar', [EmailRecebidoController::class, 'reprovar'])->name('emails.reprovar');
        Route::post('emails/{email}/restaurar', [EmailRecebidoController::class, 'restaurar'])->name('emails.restaurar');
    });

    // Pessoas. O store serve a quem cria direto (pessoas.criar) e a quem só solicita (pessoas.solicitar),
    // e o destroy a quem recusa uma solicitação (pessoas.aprovar) e a quem exclui (pessoas.excluir):
    // o controller confere. Mexer em outra pessoa pede também o Gate "gerenciar" (Pessoa::podeGerenciar()).
    Route::get('pessoas', [PessoaController::class, 'index'])->middleware('can:pessoas.ver')->name('pessoas.index');
    Route::post('pessoas', [PessoaController::class, 'store'])->name('pessoas.store');
    Route::put('pessoas/{pessoa}', [PessoaController::class, 'update'])->middleware('can:pessoas.editar')->name('pessoas.update');
    Route::delete('pessoas/{pessoa}', [PessoaController::class, 'destroy'])->name('pessoas.destroy');
    Route::post('pessoas/{pessoa}/aprovar', [PessoaController::class, 'aprovar'])->middleware('can:pessoas.aprovar')->name('pessoas.aprovar');
    Route::post('pessoas/{pessoa}/convite', [ConviteController::class, 'gerar'])->middleware('can:pessoas.gerar_link')->name('pessoas.convite');

    // Cadastros auxiliares: ver, criar, editar e excluir, cada um com a sua permissão.
    foreach ([
        'times' => [TimeController::class, 'time'],
        'projetos' => [ProjetoController::class, 'projeto'],
        'sprints' => [SprintController::class, 'sprint'],
        'triagens' => [TriagemController::class, 'triagem'],
    ] as $recurso => [$controller, $parametro]) {
        Route::resource($recurso, $controller)
            ->only(['index', 'store', 'update', 'destroy'])
            ->parameters([$recurso => $parametro])
            ->middlewareFor('index', "can:{$recurso}.ver")
            ->middlewareFor('store', "can:{$recurso}.criar")
            ->middlewareFor('update', "can:{$recurso}.editar")
            ->middlewareFor('destroy', "can:{$recurso}.excluir");
    }

    // Diretrizes: sem edição (errou, exclui e cria de novo). Lê-las no modal da tarefa não pede permissão.
    Route::resource('diretrizes', DiretrizController::class)
        ->only(['index', 'store', 'destroy'])
        ->parameters(['diretrizes' => 'diretriz'])
        ->middlewareFor('index', 'can:diretrizes.ver')
        ->middlewareFor('store', 'can:diretrizes.criar')
        ->middlewareFor('destroy', 'can:diretrizes.excluir');

    // Papéis: ver depende da permissão; criar, editar e excluir é só para administradores, porque é
    // aqui que se decide o que cada papel pode.
    Route::get('papeis', [PapelController::class, 'index'])->middleware('can:papeis.ver')->name('papeis.index');
    Route::resource('papeis', PapelController::class)
        ->only(['store', 'update', 'destroy'])
        ->parameters(['papeis' => 'papel'])
        ->middleware('can:administrar');

    // Configurações: cada pessoa cuida da própria aparência e das próprias passkeys.
    Route::redirect('configuracoes', '/configuracoes/aparencia')->name('configuracoes');
    Route::redirect('configuracoes/papeis', '/papeis'); // endereço antigo, de quando Papéis era sub-aba
    Route::get('configuracoes/aparencia', [AparenciaController::class, 'edit'])->name('configuracoes.aparencia.edit');
    Route::put('configuracoes/aparencia', [AparenciaController::class, 'update'])->name('configuracoes.aparencia.update');
    // Aparências dos usuários: todos adicionam; editar e excluir, só o autor ou quem tem aparencias.moderar (o controller confere).
    Route::post('configuracoes/aparencias', [AparenciaDosUsuariosController::class, 'store'])->name('configuracoes.aparencia.usuarios.store');
    Route::put('configuracoes/aparencias/{aparencia}', [AparenciaDosUsuariosController::class, 'update'])->name('configuracoes.aparencia.usuarios.update');
    Route::delete('configuracoes/aparencias/{aparencia}', [AparenciaDosUsuariosController::class, 'destroy'])->name('configuracoes.aparencia.usuarios.destroy');

    // Passkeys de quem está logado. Cadastrar, entrar e excluir são rotas do pacote laravel/passkeys.
    Route::get('configuracoes/passkeys', fn (Request $request) => view('configuracoes.passkeys', [
        'passkeys' => $request->user()->passkeys()->orderBy('id')->get(),
    ]))->name('configuracoes.passkeys');

    // Contas externas (OAuth2) de quem está logado. Servem só para trazer e-mails, por isso pedem emails.usar.
    Route::prefix('configuracoes/conexoes')->name('configuracoes.conexoes.')->middleware('can:emails.usar')->group(function () {
        Route::get('/', [ConexaoController::class, 'index'])->name('index');
        Route::whereIn('provedor', array_keys(Conexao::PROVEDORES))->group(function () {
            Route::get('{provedor}/conectar', [ConexaoController::class, 'conectar'])->name('conectar');
            Route::get('{provedor}/retorno', [ConexaoController::class, 'retorno'])->name('retorno');
            Route::delete('{provedor}', [ConexaoController::class, 'destroy'])->name('destroy');
            Route::get('{provedor}/pasta', [ConexaoController::class, 'pasta'])->name('pasta');
            Route::put('{provedor}/pasta', [ConexaoController::class, 'salvarPasta'])->name('pasta.update');
        });
    });
});

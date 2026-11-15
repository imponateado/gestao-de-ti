<?php

use App\Http\Controllers\AnexoController;
use App\Http\Controllers\AparenciaController;
use App\Http\Controllers\AparenciaDosUsuariosController;
use App\Http\Controllers\AutenticacaoController;
use App\Http\Controllers\ConexaoController;
use App\Http\Controllers\ConviteController;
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
});

// --- Com login
Route::middleware('auth')->group(function () {
    Route::post('sair', [AutenticacaoController::class, 'sair'])->name('sair');

    Route::redirect('/', '/tarefas');

    Route::resource('tarefas', TarefaController::class)
        ->only(['index', 'store', 'update', 'destroy'])
        ->parameters(['tarefas' => 'tarefa']);

    Route::get('tarefas/{tarefa}/mensagens', [MensagemController::class, 'index'])->name('tarefas.mensagens.index');
    Route::post('tarefas/{tarefa}/mensagens', [MensagemController::class, 'store'])->name('tarefas.mensagens.store');
    Route::get('anexos/{anexo}', [AnexoController::class, 'show'])->name('anexos.show');

    // E-mails trazidos das contas conectadas, esperando revisão. Cada pessoa vê e revisa só os das
    // próprias contas (o controller confere): aprovar cria a tarefa, reprovar deixa a conversa de fora.
    Route::get('emails', [EmailRecebidoController::class, 'index'])->name('emails.index');
    Route::post('emails/buscar', [EmailRecebidoController::class, 'buscar'])->middleware('throttle:6,1')->name('emails.buscar');
    Route::put('emails/{email}', [EmailRecebidoController::class, 'update'])->name('emails.update');
    Route::post('emails/{email}/reprovar', [EmailRecebidoController::class, 'reprovar'])->name('emails.reprovar');
    Route::post('emails/{email}/restaurar', [EmailRecebidoController::class, 'restaurar'])->name('emails.restaurar');

    // Ver pessoas e solicitar adição: todos. O controller rebaixa a criação direta de quem não é administrador.
    Route::get('pessoas', [PessoaController::class, 'index'])->name('pessoas.index');
    Route::post('pessoas', [PessoaController::class, 'store'])->name('pessoas.store');

    // Ver times, projetos, papéis, triagens e sprints: todos. Adicionar, editar e excluir: só administradores (mais abaixo).
    Route::get('times', [TimeController::class, 'index'])->name('times.index');
    Route::get('projetos', [ProjetoController::class, 'index'])->name('projetos.index');
    Route::get('papeis', [PapelController::class, 'index'])->name('papeis.index');
    Route::get('triagens', [TriagemController::class, 'index'])->name('triagens.index');
    Route::get('sprints', [SprintController::class, 'index'])->name('sprints.index');

    // Configurações: cada pessoa cuida da própria aparência e das próprias passkeys.
    Route::redirect('configuracoes', '/configuracoes/aparencia')->name('configuracoes');
    Route::redirect('configuracoes/papeis', '/papeis'); // endereço antigo, de quando Papéis era sub-aba
    Route::get('configuracoes/aparencia', [AparenciaController::class, 'edit'])->name('configuracoes.aparencia.edit');
    Route::put('configuracoes/aparencia', [AparenciaController::class, 'update'])->name('configuracoes.aparencia.update');
    // Aparências dos usuários: todos adicionam; editar e excluir, só o autor ou um administrador (o controller confere).
    Route::post('configuracoes/aparencias', [AparenciaDosUsuariosController::class, 'store'])->name('configuracoes.aparencia.usuarios.store');
    Route::put('configuracoes/aparencias/{aparencia}', [AparenciaDosUsuariosController::class, 'update'])->name('configuracoes.aparencia.usuarios.update');
    Route::delete('configuracoes/aparencias/{aparencia}', [AparenciaDosUsuariosController::class, 'destroy'])->name('configuracoes.aparencia.usuarios.destroy');

    // Passkeys de quem está logado. Cadastrar, entrar e excluir são rotas do pacote laravel/passkeys.
    Route::get('configuracoes/passkeys', fn (Request $request) => view('configuracoes.passkeys', [
        'passkeys' => $request->user()->passkeys()->orderBy('id')->get(),
    ]))->name('configuracoes.passkeys');

    // Contas externas (OAuth2) de quem está logado.
    Route::prefix('configuracoes/conexoes')->name('configuracoes.conexoes.')->group(function () {
        Route::get('/', [ConexaoController::class, 'index'])->name('index');
        Route::whereIn('provedor', array_keys(Conexao::PROVEDORES))->group(function () {
            Route::get('{provedor}/conectar', [ConexaoController::class, 'conectar'])->name('conectar');
            Route::get('{provedor}/retorno', [ConexaoController::class, 'retorno'])->name('retorno');
            Route::delete('{provedor}', [ConexaoController::class, 'destroy'])->name('destroy');
            Route::get('{provedor}/pasta', [ConexaoController::class, 'pasta'])->name('pasta');
            Route::put('{provedor}/pasta', [ConexaoController::class, 'salvarPasta'])->name('pasta.update');
        });
    });

    // --- Só administradores
    Route::middleware('can:administrar')->group(function () {
        Route::put('pessoas/{pessoa}', [PessoaController::class, 'update'])->name('pessoas.update');
        Route::delete('pessoas/{pessoa}', [PessoaController::class, 'destroy'])->name('pessoas.destroy');
        Route::post('pessoas/{pessoa}/aprovar', [PessoaController::class, 'aprovar'])->name('pessoas.aprovar');
        Route::post('pessoas/{pessoa}/convite', [ConviteController::class, 'gerar'])->name('pessoas.convite');

        Route::resource('times', TimeController::class)
            ->only(['store', 'update', 'destroy'])
            ->parameters(['times' => 'time']);

        Route::resource('projetos', ProjetoController::class)
            ->only(['store', 'update', 'destroy'])
            ->parameters(['projetos' => 'projeto']);

        Route::resource('triagens', TriagemController::class)
            ->only(['store', 'update', 'destroy'])
            ->parameters(['triagens' => 'triagem']);

        Route::resource('sprints', SprintController::class)->only(['store', 'update', 'destroy']);

        Route::resource('papeis', PapelController::class)
            ->only(['store', 'update', 'destroy'])
            ->parameters(['papeis' => 'papel']);
    });
});

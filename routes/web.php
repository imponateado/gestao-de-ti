<?php

use App\Http\Controllers\AparenciaController;
use App\Http\Controllers\AutenticacaoController;
use App\Http\Controllers\ImportacaoController;
use App\Http\Controllers\MensagemController;
use App\Http\Controllers\PapelController;
use App\Http\Controllers\PedidoDeAcessoController;
use App\Http\Controllers\PessoaController;
use App\Http\Controllers\TarefaController;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Route;

// --- Sem login: entrar e pedir acesso
Route::middleware('guest')->group(function () {
    Route::get('entrar', [AutenticacaoController::class, 'formulario'])->name('login');
    Route::post('entrar', [AutenticacaoController::class, 'entrar'])->middleware('throttle:10,1');

    Route::get('pedir-acesso', [PedidoDeAcessoController::class, 'formulario'])->name('pedir-acesso');
    Route::post('pedir-acesso', [PedidoDeAcessoController::class, 'store'])->middleware('throttle:10,1');
});

// --- Com login
Route::middleware('auth')->group(function () {
    Route::post('sair', [AutenticacaoController::class, 'sair'])->name('sair');

    Route::redirect('/', '/tarefas');

    Route::resource('tarefas', TarefaController::class)
        ->only(['index', 'store', 'update', 'destroy'])
        ->parameters(['tarefas' => 'tarefa']);

    Route::post('tarefas/importar', [ImportacaoController::class, 'store'])->name('tarefas.importar');
    Route::get('tarefas/{tarefa}/mensagens', [MensagemController::class, 'index'])->name('tarefas.mensagens.index');
    Route::post('tarefas/{tarefa}/mensagens', [MensagemController::class, 'store'])->name('tarefas.mensagens.store');

    // Ver pessoas e solicitar adição: todos. O controller rebaixa a criação direta de quem não é administrador.
    Route::get('pessoas', [PessoaController::class, 'index'])->name('pessoas.index');
    Route::post('pessoas', [PessoaController::class, 'store'])->name('pessoas.store');

    // Configurações: Aparência é de cada pessoa; Papel é só de administradores.
    Route::get('configuracoes', fn (Request $request) => redirect()->route(
        $request->user()->admin ? 'configuracoes.papeis.index' : 'configuracoes.aparencia.edit'
    ))->name('configuracoes');
    Route::get('configuracoes/aparencia', [AparenciaController::class, 'edit'])->name('configuracoes.aparencia.edit');
    Route::put('configuracoes/aparencia', [AparenciaController::class, 'update'])->name('configuracoes.aparencia.update');

    // Passkeys de quem está logado. Cadastrar, entrar e excluir são rotas do pacote laravel/passkeys.
    Route::get('configuracoes/passkeys', fn (Request $request) => view('configuracoes.passkeys', [
        'passkeys' => $request->user()->passkeys()->orderBy('id')->get(),
    ]))->name('configuracoes.passkeys');

    // --- Só administradores
    Route::middleware('can:administrar')->group(function () {
        Route::put('pessoas/{pessoa}', [PessoaController::class, 'update'])->name('pessoas.update');
        Route::delete('pessoas/{pessoa}', [PessoaController::class, 'destroy'])->name('pessoas.destroy');
        Route::post('pessoas/{pessoa}/aprovar', [PessoaController::class, 'aprovar'])->name('pessoas.aprovar');

        Route::resource('configuracoes/papeis', PapelController::class)
            ->only(['index', 'store', 'update', 'destroy'])
            ->parameters(['papeis' => 'papel'])
            ->names('configuracoes.papeis');
    });
});

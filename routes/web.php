<?php

use App\Http\Controllers\ImportacaoController;
use App\Http\Controllers\MensagemController;
use App\Http\Controllers\PessoaController;
use App\Http\Controllers\TarefaController;
use Illuminate\Support\Facades\Route;

Route::redirect('/', '/tarefas');

Route::resource('tarefas', TarefaController::class)
    ->only(['index', 'store', 'update', 'destroy'])
    ->parameters(['tarefas' => 'tarefa']);

Route::post('tarefas/importar', [ImportacaoController::class, 'store'])->name('tarefas.importar');
Route::get('tarefas/{tarefa}/mensagens', [MensagemController::class, 'index'])->name('tarefas.mensagens.index');
Route::post('tarefas/{tarefa}/mensagens', [MensagemController::class, 'store'])->name('tarefas.mensagens.store');

Route::resource('pessoas', PessoaController::class)
    ->only(['index', 'store', 'update', 'destroy'])
    ->parameters(['pessoas' => 'pessoa']);

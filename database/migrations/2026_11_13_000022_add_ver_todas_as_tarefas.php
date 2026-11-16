<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Support\Facades\DB;

/**
 * Nova permissão "tarefas.ver_todas": sem ela, a pessoa só vê as tarefas que são suas (responsável,
 * ou já escreveu ou mexeu nela). Gestor, Presidente e Administrador continuam vendo todas;
 * os demais papéis (Analista...) passam a ver só as suas. Administradores (`pessoas.admin`) veem tudo de qualquer jeito.
 */
return new class extends Migration
{
    private const PAPEIS = ['Gestor', 'Presidente', 'Administrador'];

    public function up(): void
    {
        $this->trocar(fn (array $permissoes) => array_values(array_unique([...$permissoes, 'tarefas.ver_todas'])));
    }

    public function down(): void
    {
        $this->trocar(fn (array $permissoes) => array_values(array_diff($permissoes, ['tarefas.ver_todas'])));
    }

    private function trocar(callable $mudanca): void
    {
        foreach (DB::table('papeis')->whereIn('nome', self::PAPEIS)->get() as $papel) {
            $permissoes = json_decode($papel->permissoes ?? '[]', true) ?: [];
            DB::table('papeis')->where('id', $papel->id)->update(['permissoes' => json_encode($mudanca($permissoes))]);
        }
    }
};

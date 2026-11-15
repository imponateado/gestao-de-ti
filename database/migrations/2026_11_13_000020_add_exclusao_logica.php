<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    /** Tabelas com exclusão lógica, e a coluna única de cada uma (nome que não pode repetir). */
    private const TABELAS = [
        'tarefas' => null,
        'pessoas' => 'email',
        'times' => 'nome',
        'projetos' => 'nome',
        'sprints' => 'nome',
        'triagens' => 'titulo',
        'papeis' => 'nome',
        'aparencias' => null,
    ];

    public function up(): void
    {
        foreach (self::TABELAS as $tabela => $unica) {
            // Excluir só marca quando e por quem: o registro continua no banco, escondido.
            Schema::table($tabela, function (Blueprint $table) {
                $table->softDeletes();
                $table->foreignId('excluido_por_id')->nullable()->constrained('pessoas')->nullOnDelete();
            });

            // O nome continua sem poder repetir, mas só entre os registros que não foram excluídos:
            // excluir "Urgente" libera o nome para uma triagem nova.
            if ($unica) {
                Schema::table($tabela, fn (Blueprint $table) => $table->dropUnique([$unica]));
                DB::statement("create unique index {$tabela}_{$unica}_unique on {$tabela} ({$unica}) where deleted_at is null");
            }
        }
    }

    public function down(): void
    {
        foreach (self::TABELAS as $tabela => $unica) {
            if ($unica) {
                DB::statement("drop index {$tabela}_{$unica}_unique");
                DB::table($tabela)->whereNotNull('deleted_at')->delete();
                Schema::table($tabela, fn (Blueprint $table) => $table->unique($unica));
            }

            Schema::table($tabela, function (Blueprint $table) {
                $table->dropConstrainedForeignId('excluido_por_id');
                $table->dropSoftDeletes();
            });
        }
    }
};

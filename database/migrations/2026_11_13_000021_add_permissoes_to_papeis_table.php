<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

/**
 * Cada papel passa a ter a lista das permissões que dá (chaves como "tarefas.editar", definidas
 * em Papel::PERMISSOES). Os papéis existentes recebem exatamente o que quem não é administrador
 * já podia fazer, para nada mudar no dia em que isto entra.
 */
return new class extends Migration
{
    public function up(): void
    {
        Schema::table('papeis', function (Blueprint $table) {
            $table->json('permissoes')->nullable()->after('nome');
        });

        // Fixo aqui (e não lido de Papel::PADRAO) para a migration continuar fazendo o mesmo
        // mesmo que o padrão mude no futuro.
        $comoEraAntes = [
            'tarefas.ver', 'tarefas.criar', 'tarefas.editar', 'tarefas.excluir', 'tarefas.comentar',
            'emails.usar',
            'pessoas.ver', 'pessoas.solicitar',
            'sprints.ver', 'times.ver', 'projetos.ver', 'triagens.ver', 'papeis.ver',
        ];

        DB::table('papeis')->update(['permissoes' => json_encode($comoEraAntes)]);
    }

    public function down(): void
    {
        Schema::table('papeis', function (Blueprint $table) {
            $table->dropColumn('permissoes');
        });
    }
};

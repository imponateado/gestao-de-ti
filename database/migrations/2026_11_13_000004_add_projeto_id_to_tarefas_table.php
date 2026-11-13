<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::table('tarefas', function (Blueprint $table) {
            // Opcional. Excluir o projeto não apaga as tarefas: elas só ficam sem projeto.
            $table->foreignId('projeto_id')->nullable()->constrained('projetos')->nullOnDelete();
        });
    }

    public function down(): void
    {
        Schema::table('tarefas', function (Blueprint $table) {
            $table->dropConstrainedForeignId('projeto_id');
        });
    }
};

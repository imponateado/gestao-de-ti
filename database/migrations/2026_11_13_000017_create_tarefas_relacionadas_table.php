<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        // Tarefas relacionadas: a relação vale nos dois sentidos, então cada par é guardado uma vez
        // só, com o número menor em tarefa_a_id (ver Tarefa::relacionar).
        Schema::create('tarefas_relacionadas', function (Blueprint $table) {
            $table->id();
            $table->foreignId('tarefa_a_id')->constrained('tarefas')->cascadeOnDelete();
            $table->foreignId('tarefa_b_id')->constrained('tarefas')->cascadeOnDelete();
            $table->timestamps();

            $table->unique(['tarefa_a_id', 'tarefa_b_id']);
            $table->index('tarefa_b_id');
        });
    }

    public function down(): void
    {
        Schema::dropIfExists('tarefas_relacionadas');
    }
};

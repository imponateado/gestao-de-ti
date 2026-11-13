<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('mensagens', function (Blueprint $table) {
            $table->id();
            $table->foreignId('tarefa_id')->constrained('tarefas')->cascadeOnDelete();
            // Eventos automáticos não têm autor; excluir a pessoa mantém as mensagens dela.
            $table->foreignId('autor_id')->nullable()->constrained('pessoas')->nullOnDelete();
            // 'mensagem' = escrita por alguém; 'evento' = registro automático de alteração.
            $table->string('tipo', 10)->default('mensagem');
            $table->text('texto');
            $table->timestamps();
        });
    }

    public function down(): void
    {
        Schema::dropIfExists('mensagens');
    }
};

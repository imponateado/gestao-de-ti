<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('tarefas', function (Blueprint $table) {
            $table->id();
            $table->string('titulo', 200);
            $table->string('status', 20);
            // Excluir a pessoa deixa a tarefa sem responsável, não apaga a tarefa.
            $table->foreignId('responsavel_id')->nullable()->constrained('pessoas')->nullOnDelete();
            $table->date('abertura');
            $table->timestamps();
        });
    }

    public function down(): void
    {
        Schema::dropIfExists('tarefas');
    }
};

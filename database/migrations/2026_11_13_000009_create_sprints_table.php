<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('sprints', function (Blueprint $table) {
            $table->id();
            $table->string('nome', 60)->unique();
            $table->string('objetivo', 500)->nullable();
            $table->date('inicio');
            $table->date('fim');
            $table->timestamps();
        });

        Schema::table('tarefas', function (Blueprint $table) {
            // Opcional. Excluir a sprint não apaga as tarefas: elas só ficam sem sprint.
            $table->foreignId('sprint_id')->nullable()->constrained('sprints')->nullOnDelete();
        });
    }

    public function down(): void
    {
        Schema::table('tarefas', function (Blueprint $table) {
            $table->dropConstrainedForeignId('sprint_id');
        });
        Schema::dropIfExists('sprints');
    }
};

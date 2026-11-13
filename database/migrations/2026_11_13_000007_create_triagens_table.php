<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('triagens', function (Blueprint $table) {
            $table->id();
            $table->string('titulo', 60)->unique();
            $table->string('cor', 7); // #rrggbb
            $table->timestamps();
        });

        Schema::table('tarefas', function (Blueprint $table) {
            // Opcional. Excluir a triagem não apaga as tarefas: elas só ficam sem triagem.
            $table->foreignId('triagem_id')->nullable()->constrained('triagens')->nullOnDelete();
        });
    }

    public function down(): void
    {
        Schema::table('tarefas', function (Blueprint $table) {
            $table->dropConstrainedForeignId('triagem_id');
        });
        Schema::dropIfExists('triagens');
    }
};

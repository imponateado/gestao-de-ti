<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('projetos', function (Blueprint $table) {
            $table->id();
            $table->string('nome', 60)->unique();
            $table->timestamps();
        });

        // Uma pessoa pode estar em vários projetos.
        Schema::create('pessoa_projeto', function (Blueprint $table) {
            $table->foreignId('pessoa_id')->constrained('pessoas')->cascadeOnDelete();
            $table->foreignId('projeto_id')->constrained('projetos')->cascadeOnDelete();
            $table->primary(['pessoa_id', 'projeto_id']);
        });
    }

    public function down(): void
    {
        Schema::dropIfExists('pessoa_projeto');
        Schema::dropIfExists('projetos');
    }
};

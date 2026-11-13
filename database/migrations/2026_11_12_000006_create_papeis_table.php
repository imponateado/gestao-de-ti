<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('papeis', function (Blueprint $table) {
            $table->id();
            $table->string('nome', 60)->unique();
            $table->timestamps();
        });

        // Os papéis deixam de ser fixos no código: começam com os dois originais
        // mais qualquer outro que já esteja em uso por alguma pessoa.
        $nomes = collect(['Analista', 'Gestor'])
            ->merge(DB::table('pessoas')->distinct()->pluck('papel'))
            ->filter()
            ->unique();

        foreach ($nomes as $nome) {
            DB::table('papeis')->insert(['nome' => $nome, 'created_at' => now(), 'updated_at' => now()]);
        }
    }

    public function down(): void
    {
        Schema::dropIfExists('papeis');
    }
};

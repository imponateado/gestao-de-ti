<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        // Busca de e-mails: a pasta (marcador, no Gmail) que a pessoa escolheu para virar tarefa
        // e até onde o sistema já leu a caixa dela.
        Schema::table('conexoes', function (Blueprint $table) {
            $table->string('pasta')->nullable();          // id do marcador/pasta no provedor
            $table->string('pasta_nome')->nullable();     // nome dele, como a pessoa vê
            $table->text('cursor')->nullable();           // historyId (Gmail) ou deltaLinks (Microsoft)
            $table->timestamp('buscado_em')->nullable();
            $table->string('erro_de_busca')->nullable();  // o que deu errado na última busca
        });
    }

    public function down(): void
    {
        Schema::table('conexoes', function (Blueprint $table) {
            $table->dropColumn(['pasta', 'pasta_nome', 'cursor', 'buscado_em', 'erro_de_busca']);
        });
    }
};

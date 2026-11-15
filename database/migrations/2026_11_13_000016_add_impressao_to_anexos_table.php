<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        // sha256 do conteúdo de um anexo vindo de e-mail: a mesma imagem reanexada em cada resposta
        // (o histórico citado traz as imagens de novo) entra uma vez só na tarefa.
        Schema::table('anexos', function (Blueprint $table) {
            $table->char('impressao', 64)->nullable()->index();
        });
    }

    public function down(): void
    {
        Schema::table('anexos', function (Blueprint $table) {
            $table->dropIndex(['impressao']);
            $table->dropColumn('impressao');
        });
    }
};

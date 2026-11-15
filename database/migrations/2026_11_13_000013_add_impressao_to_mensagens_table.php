<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        // A mensagem que veio de um e-mail guarda a impressão dele: assim o mesmo e-mail nunca entra
        // duas vezes na conversa, mesmo chegando por caixas diferentes.
        Schema::table('mensagens', function (Blueprint $table) {
            $table->char('impressao', 64)->nullable();
            $table->unique(['tarefa_id', 'impressao']);
            $table->index('impressao');
        });
    }

    public function down(): void
    {
        Schema::table('mensagens', function (Blueprint $table) {
            $table->dropUnique(['tarefa_id', 'impressao']);
            $table->dropIndex(['impressao']);
            $table->dropColumn('impressao');
        });
    }
};

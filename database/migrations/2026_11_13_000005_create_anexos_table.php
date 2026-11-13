<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        // Arquivos anexados a uma mensagem da conversa. O arquivo em si fica em storage/app/private.
        Schema::create('anexos', function (Blueprint $table) {
            $table->id();
            $table->foreignId('mensagem_id')->constrained('mensagens')->cascadeOnDelete();
            $table->string('nome');           // nome original, só para mostrar e para o download
            $table->string('caminho');        // onde está no disco (nome gerado, nunca o original)
            $table->string('tipo', 100);      // tipo detectado pelo servidor, não o informado pelo navegador
            $table->unsignedBigInteger('tamanho');
            $table->timestamps();
        });

        Schema::table('pessoas', function (Blueprint $table) {
            // Como a conversa é desenhada para a pessoa: null = balões (ver Pessoa::MODOS_DE_CHAT).
            $table->string('modo_chat', 20)->nullable();
        });
    }

    public function down(): void
    {
        Schema::table('pessoas', function (Blueprint $table) {
            $table->dropColumn('modo_chat');
        });
        Schema::dropIfExists('anexos');
    }
};

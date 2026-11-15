<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        // Cada e-mail trazido da caixa de alguém: espera revisão (aprovar vira tarefa, reprovar
        // descarta) ou, se a conversa dele já tem tarefa, entra direto nela.
        Schema::create('emails_recebidos', function (Blueprint $table) {
            $table->id();
            $table->foreignId('conexao_id')->constrained('conexoes')->cascadeOnDelete();
            $table->string('id_externo');                 // id da mensagem no provedor
            $table->string('thread_id')->nullable();      // conversa no provedor (só vale dentro daquela caixa)
            $table->string('message_id')->nullable();     // cabeçalho Message-ID
            $table->char('impressao', 64);                // sha256 que identifica a mensagem em qualquer caixa
            $table->json('referencias')->nullable();      // impressões das mensagens a que esta responde
            $table->string('assunto')->nullable();
            $table->string('de')->nullable();
            $table->string('de_email')->nullable();
            $table->text('para')->nullable();
            $table->text('cc')->nullable();
            $table->timestamp('recebido_em')->nullable();
            $table->longText('corpo');
            $table->json('anexos')->nullable();           // só os nomes
            $table->string('situacao', 12)->default('pendente');
            $table->json('sugestao')->nullable();         // preenchimento sugerido pela IA, já conferido
            $table->string('sugestao_erro')->nullable();
            $table->foreignId('tarefa_id')->nullable()->constrained('tarefas')->nullOnDelete();
            $table->timestamps();

            $table->unique(['conexao_id', 'id_externo']);
            $table->index(['conexao_id', 'thread_id']);
            $table->index('impressao');
        });
    }

    public function down(): void
    {
        Schema::dropIfExists('emails_recebidos');
    }
};

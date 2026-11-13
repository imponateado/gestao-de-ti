<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        // Contas de e-mail (Google, Microsoft) que cada pessoa conectou por OAuth2, para o sistema
        // receber e enviar e-mails em nome dela.
        Schema::create('conexoes', function (Blueprint $table) {
            $table->id();
            $table->foreignId('pessoa_id')->constrained('pessoas')->cascadeOnDelete();
            $table->string('provedor', 20);
            $table->string('id_externo');          // identificador da conta no provedor
            $table->string('nome')->nullable();
            $table->string('email')->nullable();
            // Credenciais devolvidas pelo provedor: ficam cifradas no banco (ver casts do model).
            $table->text('token')->nullable();
            $table->text('token_de_renovacao')->nullable();
            $table->timestamp('expira_em')->nullable();
            $table->json('escopos')->nullable();   // permissões que a pessoa de fato concedeu
            $table->timestamps();

            $table->unique(['pessoa_id', 'provedor']);     // uma conta de cada provedor por pessoa
            $table->unique(['provedor', 'id_externo']);    // a mesma conta externa não serve a duas pessoas
        });
    }

    public function down(): void
    {
        Schema::dropIfExists('conexoes');
    }
};

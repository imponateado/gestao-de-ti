<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::table('pessoas', function (Blueprint $table) {
            // O único jeito de entrar é por passkey: não existe mais senha.
            $table->dropColumn('senha');

            // Link de acesso de uso único, para a pessoa cadastrar uma passkey sem estar logada
            // (primeiro acesso ou aparelho perdido). Guarda só o hash do código do link.
            $table->string('convite_hash', 64)->nullable();
            $table->timestamp('convite_expira_em')->nullable();
        });
    }

    public function down(): void
    {
        Schema::table('pessoas', function (Blueprint $table) {
            $table->dropColumn(['convite_hash', 'convite_expira_em']);
            $table->string('senha')->nullable();
        });
    }
};

<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::table('pessoas', function (Blueprint $table) {
            // A pessoa é o usuário do sistema: entra com e-mail e senha.
            $table->string('senha')->nullable()->after('email');
            $table->boolean('admin')->default(false)->after('situacao');
            // Paleta de cores escolhida em Configurações → Aparência; vazio = segue o sistema.
            $table->string('paleta', 20)->nullable()->after('admin');
            $table->rememberToken();
        });
    }

    public function down(): void
    {
        Schema::table('pessoas', function (Blueprint $table) {
            $table->dropColumn(['senha', 'admin', 'paleta', 'remember_token']);
        });
    }
};

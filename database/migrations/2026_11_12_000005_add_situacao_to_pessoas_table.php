<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::table('pessoas', function (Blueprint $table) {
            // 'ativa' = pessoa do sistema; 'pendente' = solicitação de adição aguardando aprovação.
            $table->string('situacao', 10)->default('ativa')->after('papel');
        });
    }

    public function down(): void
    {
        Schema::table('pessoas', function (Blueprint $table) {
            $table->dropColumn('situacao');
        });
    }
};

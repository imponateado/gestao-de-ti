<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

/**
 * Cada pessoa escolhe como o que ela escreve no chat é lido (texto puro, Markdown ou HTML) e cada
 * mensagem guarda o formato em que foi escrita, para não mudar se a pessoa trocar depois.
 */
return new class extends Migration
{
    public function up(): void
    {
        Schema::table('pessoas', function (Blueprint $table) {
            // null = texto puro (ver Mensagem::FORMATOS)
            $table->string('formato_texto', 10)->nullable()->after('modo_chat');
        });
        Schema::table('mensagens', function (Blueprint $table) {
            $table->string('formato', 10)->default('texto')->after('texto');
        });
    }

    public function down(): void
    {
        Schema::table('pessoas', function (Blueprint $table) {
            $table->dropColumn('formato_texto');
        });
        Schema::table('mensagens', function (Blueprint $table) {
            $table->dropColumn('formato');
        });
    }
};

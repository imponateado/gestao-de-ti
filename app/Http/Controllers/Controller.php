<?php

namespace App\Http\Controllers;

use Illuminate\Http\Request;

abstract class Controller
{
    /**
     * As telas mandam datas como dia/mês/ano (componente <x-campo-data>); no banco e na
     * validação elas são ano-mês-dia. O que não estiver em dia/mês/ano fica como veio,
     * para a validação recusar.
     */
    protected function datasParaOBanco(Request $request, string ...$campos): void
    {
        foreach ($campos as $campo) {
            if (preg_match('#^(\d{2})/(\d{2})/(\d{4})$#', (string) $request->input($campo), $partes)) {
                $request->merge([$campo => "{$partes[3]}-{$partes[2]}-{$partes[1]}"]);
            }
        }
    }
}

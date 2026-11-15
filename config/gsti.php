<?php

return [

    /*
     * Estilo visual de quem ainda não escolheu um em Configurações → Aparência, e das telas sem
     * login (entrar, pedir acesso). As opções estão em App\Models\Pessoa::ESTILOS:
     * "devboard" (Roboto, azul, menu lateral) ou "classico" (monoespaçado e monocromático).
     */
    'estilo' => env('GSTI_ESTILO', 'devboard'),

];

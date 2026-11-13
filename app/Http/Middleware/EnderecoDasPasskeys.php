<?php

namespace App\Http\Middleware;

use Closure;
use Illuminate\Http\Request;
use Illuminate\Support\Str;
use Symfony\Component\HttpFoundation\Response;

/**
 * Uma passkey pertence ao endereço em que foi cadastrada, e quem confere isso é o navegador.
 * O endereço normal é o APP_URL; este middleware deixa o sistema atender também pelos
 * endereços extras do .env (um túnel, por exemplo), usando como endereço das passkeys
 * aquele por onde a requisição chegou. Passkey de um endereço não vale no outro.
 */
class EnderecoDasPasskeys
{
    public function handle(Request $request, Closure $next): Response
    {
        $origem = $request->getSchemeAndHttpHost();

        foreach (config('passkeys.enderecos_extras', []) as $permitido) {
            // "*" vale por qualquer trecho: https://*.trycloudflare.com cobre túneis que mudam de nome.
            if (Str::is($permitido, $origem)) {
                config([
                    'passkeys.relying_party_id' => $request->getHost(),
                    'passkeys.allowed_origins' => [$origem],
                ]);
                break;
            }
        }

        return $next($request);
    }
}

<?php

use Illuminate\Foundation\Application;
use Illuminate\Foundation\Configuration\Exceptions;
use Illuminate\Foundation\Configuration\Middleware;
use Illuminate\Http\Request;

return Application::configure(basePath: dirname(__DIR__))
    ->withRouting(
        web: __DIR__.'/../routes/web.php',
        commands: __DIR__.'/../routes/console.php',
        health: '/up',
    )
    ->withMiddleware(function (Middleware $middleware): void {
        // Quem já entrou e abre a tela de login vai direto para as tarefas.
        $middleware->redirectUsersTo('/tarefas');

        // Atrás de um túnel ou proxy na própria máquina (cloudflared, nginx), é ele quem
        // sabe o endereço e o https de verdade: sem isso os links sairiam como http.
        $middleware->trustProxies(at: ['127.0.0.1', '::1']);
        $middleware->web(append: [\App\Http\Middleware\EnderecoDasPasskeys::class]);
    })
    ->withExceptions(function (Exceptions $exceptions): void {
        $exceptions->shouldRenderJsonWhen(
            fn (Request $request) => $request->is('api/*') || $request->expectsJson(),
        );
    })->create();

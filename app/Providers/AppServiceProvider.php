<?php

namespace App\Providers;

use App\Models\Pessoa;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Gate;
use Illuminate\Support\ServiceProvider;
use Laravel\Passkeys\Contracts\PasskeyUser;
use Laravel\Passkeys\Passkey;
use Laravel\Passkeys\Passkeys;

class AppServiceProvider extends ServiceProvider
{
    /**
     * Register any application services.
     */
    public function register(): void
    {
        // As passkeys pertencem a Pessoa (precisa valer antes de as migrations do pacote rodarem).
        Passkeys::useUserModel(Pessoa::class);
    }

    /**
     * Bootstrap any application services.
     */
    public function boot(): void
    {
        // Única permissão do sistema por enquanto: o que só administradores podem fazer.
        Gate::define('administrar', fn (Pessoa $pessoa) => $pessoa->admin);

        // Passkey válida não basta: como no login por senha, só pessoa ativa entra.
        Passkeys::authorizeLoginUsing(
            fn (Request $request, PasskeyUser $pessoa, Passkey $passkey) => $pessoa instanceof Pessoa && $pessoa->situacao === Pessoa::ATIVA
        );

        // Em desenvolvimento, o `php artisan serve` é um processo só e o opcache do PHP pode
        // segurar telas e classes antigas por minutos depois de uma edição. Aqui ele passa a
        // conferir os arquivos a cada requisição.
        if ($this->app->isLocal()) {
            @ini_set('opcache.revalidate_freq', '0');
        }
    }
}

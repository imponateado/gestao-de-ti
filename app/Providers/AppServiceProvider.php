<?php

namespace App\Providers;

use App\Models\Pessoa;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Artisan;
use Illuminate\Support\Facades\Event;
use Illuminate\Support\Facades\Gate;
use Illuminate\Support\ServiceProvider;
use Illuminate\Validation\ValidationException;
use Laravel\Passkeys\Contracts\PasskeyUser;
use Laravel\Passkeys\Passkey;
use Laravel\Passkeys\Passkeys;
use SocialiteProviders\Manager\SocialiteWasCalled;
use SocialiteProviders\Microsoft\MicrosoftExtendSocialite;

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

        // Passkey válida não basta: só pessoa ativa entra. Quem ainda aguarda aprovação recebe o motivo.
        Passkeys::authorizeLoginUsing(function (Request $request, PasskeyUser $pessoa, Passkey $passkey): bool {
            if ($pessoa instanceof Pessoa && $pessoa->situacao === Pessoa::PENDENTE) {
                throw ValidationException::withMessages([
                    'credential' => 'Seu pedido de acesso ainda aguarda a aprovação de um administrador.',
                ]);
            }

            return $pessoa instanceof Pessoa && $pessoa->situacao === Pessoa::ATIVA;
        });

        // A Microsoft não vem de fábrica no Socialite: é registrada pelo pacote da comunidade.
        Event::listen(SocialiteWasCalled::class, [MicrosoftExtendSocialite::class, 'handle']);

        // Em desenvolvimento, o `php artisan serve` é um processo só e o opcache do PHP pode
        // segurar telas e classes antigas por minutos depois de uma edição. Aqui ele passa a
        // conferir os arquivos a cada requisição.
        if ($this->app->isLocal()) {
            @ini_set('opcache.revalidate_freq', '0');
        }

        // Só depois de todos os pacotes iniciarem, porque as migrations das passkeys vêm de um deles.
        $this->app->booted(fn () => $this->criarBancoSeNaoExistir());
    }

    /**
     * O banco não vai para o repositório: num clone novo o arquivo do SQLite ainda não existe
     * e a primeira tela já quebraria ao ler a sessão. Aqui ele é criado e recebe as migrations.
     */
    private function criarBancoSeNaoExistir(): void
    {
        $conexao = config('database.connections.'.config('database.default'));
        $arquivo = $conexao['database'] ?? '';

        if (($conexao['driver'] ?? null) !== 'sqlite' || ! empty($conexao['url'])) {
            return;
        }

        // Banco em memória (os testes) ou endereço no formato "file:..." não são arquivos a criar.
        if ($arquivo === '' || str_contains($arquivo, ':memory:') || str_starts_with($arquivo, 'file:')) {
            return;
        }

        if (file_exists($arquivo) || ! is_dir(dirname($arquivo))) {
            return;
        }

        touch($arquivo);
        Artisan::call('migrate', ['--force' => true]);
    }
}

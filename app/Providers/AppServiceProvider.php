<?php

namespace App\Providers;

use Illuminate\Support\ServiceProvider;

class AppServiceProvider extends ServiceProvider
{
    /**
     * Register any application services.
     */
    public function register(): void
    {
        //
    }

    /**
     * Bootstrap any application services.
     */
    public function boot(): void
    {
        // Em desenvolvimento, o `php artisan serve` é um processo só e o opcache do PHP pode
        // segurar telas e classes antigas por minutos depois de uma edição. Aqui ele passa a
        // conferir os arquivos a cada requisição.
        if ($this->app->isLocal()) {
            @ini_set('opcache.revalidate_freq', '0');
        }
    }
}

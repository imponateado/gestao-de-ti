<nav class="sub" aria-label="Configurações">
  @can('administrar')
    <a href="{{ route('configuracoes.papeis.index') }}" @if (request()->routeIs('configuracoes.papeis.*')) aria-current="page" @endif>Papel</a>
  @endcan
  <a href="{{ route('configuracoes.aparencia.edit') }}" @if (request()->routeIs('configuracoes.aparencia.*')) aria-current="page" @endif>Aparência</a>
  <a href="{{ route('configuracoes.passkeys') }}" @if (request()->routeIs('configuracoes.passkeys')) aria-current="page" @endif>Passkeys</a>
</nav>

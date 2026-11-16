<nav class="sub" aria-label="Configurações">
  <a href="{{ route('configuracoes.aparencia.edit') }}" @if (request()->routeIs('configuracoes.aparencia.*')) aria-current="page" @endif>Aparência</a>
  <a href="{{ route('configuracoes.passkeys') }}" @if (request()->routeIs('configuracoes.passkeys')) aria-current="page" @endif>Passkeys</a>
  @can('emails.usar')
    <a href="{{ route('configuracoes.conexoes.index') }}" @if (request()->routeIs('configuracoes.conexoes.*')) aria-current="page" @endif>Conexões</a>
  @endcan
</nav>

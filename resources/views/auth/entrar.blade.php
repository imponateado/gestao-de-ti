@extends('layouts.app')

@section('conteudo')
  <form class="cartao" method="post" action="{{ route('login') }}">
    @csrf
    <h2>Entrar</h2>

    @if ($errors->any())
      <ul class="erros">
        @foreach ($errors->all() as $erro)
          <li>{{ $erro }}</li>
        @endforeach
      </ul>
    @endif

    <div class="campos">
      <label>E-mail <input name="email" type="email" value="{{ old('email') }}" required autofocus autocomplete="username"></label>
      <label>Senha <input name="senha" type="password" required autocomplete="current-password"></label>
      <label class="em-linha-campo"><input name="lembrar" type="checkbox" value="1"> Manter conectado neste navegador</label>
    </div>
    <div class="modal-acoes">
      <a class="botao" href="{{ route('pedir-acesso') }}">Pedir acesso</a>
      <button class="botao cheio" type="submit">Entrar</button>
    </div>

    {{-- Entrada sem senha, para quem cadastrou uma passkey em Configurações → Passkeys --}}
    <div class="cartao-alternativa">
      <button class="botao" type="button" data-passkey-entrar
              data-opcoes="{{ route('passkey.login-options') }}" data-url="{{ route('passkey.login') }}">Entrar com passkey</button>
      <p class="chat-erro" role="alert" data-passkey-erro hidden></p>
    </div>
  </form>
@endsection

@push('scripts')
  <script src="{{ asset('js/passkeys.js') }}?v={{ filemtime(public_path('js/passkeys.js')) }}"></script>
@endpush

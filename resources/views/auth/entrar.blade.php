@extends('layouts.app')

@section('conteudo')
  <div class="cartao">
    <h2>Entrar</h2>

    <div class="campos">
      <p class="cartao-texto">A entrada é por passkey: a digital, o rosto ou o PIN do seu aparelho. Não existe senha.</p>
      <button class="botao cheio" type="button" data-passkey-entrar autofocus
              data-opcoes="{{ route('passkey.login-options') }}" data-url="{{ route('passkey.login') }}">Entrar com passkey</button>
      <label class="em-linha-campo"><input name="lembrar" type="checkbox" value="1"> Manter conectado neste navegador</label>
      <p class="chat-erro" role="alert" data-passkey-erro hidden></p>
    </div>

    <p class="cartao-nota">
      Ainda não tem acesso? Peça abaixo. Perdeu o aparelho? Peça a um administrador um novo link de acesso.
    </p>
    <div class="modal-acoes">
      <a class="botao" href="{{ route('pedir-acesso') }}">Pedir acesso</a>
    </div>
  </div>
@endsection

@push('scripts')
  <script src="{{ asset('js/passkeys.js') }}?v={{ filemtime(public_path('js/passkeys.js')) }}"></script>
@endpush

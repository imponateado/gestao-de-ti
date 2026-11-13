@extends('layouts.app')

@section('conteudo')
  <form class="cartao" data-passkey-cadastrar
        data-opcoes="{{ route('convite.opcoes', ['pessoa' => $pessoa, 'codigo' => $codigo]) }}"
        data-url="{{ route('convite.store', ['pessoa' => $pessoa, 'codigo' => $codigo]) }}">
    <h2>Cadastrar passkey</h2>

    <div class="campos">
      <p class="cartao-texto">
        Olá, <strong>{{ $pessoa->nome }}</strong>. Cadastre aqui a passkey que você vai usar para entrar:
        a digital, o rosto ou o PIN deste aparelho.
      </p>
      <label>Nome da passkey
        <input name="nome" required maxlength="255" autocomplete="off" autofocus placeholder="ex.: Notebook, Celular">
      </label>
      <p class="chat-erro" role="alert" data-passkey-erro hidden></p>
    </div>
    <p class="cartao-nota">Este link só funciona uma vez. Faça o cadastro no aparelho que você vai usar no dia a dia.</p>
    <div class="modal-acoes">
      <button class="botao cheio" type="submit">Cadastrar passkey</button>
    </div>
  </form>
@endsection

@push('scripts')
  <script src="{{ asset('js/passkeys.js') }}?v={{ filemtime(public_path('js/passkeys.js')) }}"></script>
@endpush

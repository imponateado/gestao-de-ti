@extends('layouts.app')

@section('conteudo')
  <form class="cartao" method="post" action="{{ route('pedir-acesso') }}">
    @csrf
    <h2>Pedir acesso</h2>

    @if ($errors->any())
      <ul class="erros">
        @foreach ($errors->all() as $erro)
          <li>{{ $erro }}</li>
        @endforeach
      </ul>
    @endif

    <div class="campos">
      <label>Nome <input name="nome" value="{{ old('nome') }}" required maxlength="120" autofocus autocomplete="name"></label>
      <label>E-mail <input name="email" type="email" value="{{ old('email') }}" required maxlength="255" autocomplete="username"></label>
      <label>Time <input name="time" value="{{ old('time') }}" required maxlength="60" autocomplete="off"></label>
      <label>Papel
        <select name="papel" required>
          @foreach ($papeis as $papel)
            <option @selected(old('papel') === $papel->nome)>{{ $papel->nome }}</option>
          @endforeach
        </select>
      </label>
      <label>Senha (mínimo de 8 caracteres) <input name="senha" type="password" required minlength="8" autocomplete="new-password"></label>
      <label>Repita a senha <input name="senha_confirmation" type="password" required minlength="8" autocomplete="new-password"></label>
    </div>
    <p class="cartao-nota">O pedido fica pendente até um administrador aprovar. Só depois disso você consegue entrar.</p>
    <div class="modal-acoes">
      <a class="botao" href="{{ route('login') }}">Voltar</a>
      <button class="botao cheio" type="submit">Enviar pedido</button>
    </div>
  </form>
@endsection

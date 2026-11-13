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
      <label>E-mail <input name="email" type="email" value="{{ old('email') }}" required maxlength="255" autocomplete="email"></label>
      @if ($times->isNotEmpty())
        <fieldset class="opcoes">
          <legend>Times</legend>
          @foreach ($times as $time)
            <label class="em-linha-campo"><input type="checkbox" name="times[]" value="{{ $time->id }}" @checked(in_array($time->id, old('times', [])))> {{ $time->nome }}</label>
          @endforeach
        </fieldset>
      @endif
      @if ($projetos->isNotEmpty())
        <fieldset class="opcoes">
          <legend>Projetos</legend>
          @foreach ($projetos as $projeto)
            <label class="em-linha-campo"><input type="checkbox" name="projetos[]" value="{{ $projeto->id }}" @checked(in_array($projeto->id, old('projetos', [])))> {{ $projeto->nome }}</label>
          @endforeach
        </fieldset>
      @endif
      <label>Papel
        <select name="papel" required>
          @foreach ($papeis as $papel)
            <option @selected(old('papel') === $papel->nome)>{{ $papel->nome }}</option>
          @endforeach
        </select>
      </label>
    </div>
    <p class="cartao-nota">
      No próximo passo você cadastra a sua passkey. O pedido fica pendente até um administrador aprovar;
      só depois disso você consegue entrar.
    </p>
    <div class="modal-acoes">
      <a class="botao" href="{{ route('login') }}">Voltar</a>
      <button class="botao cheio" type="submit">Continuar</button>
    </div>
  </form>
@endsection

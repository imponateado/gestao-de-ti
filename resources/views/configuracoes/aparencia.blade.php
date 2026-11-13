@extends('layouts.app')

@section('subabas')
  @include('configuracoes._subabas')
@endsection

@section('conteudo')
  <div class="barra">
    <h2>Aparência</h2>
  </div>

  <form method="post" action="{{ route('configuracoes.aparencia.update') }}">
    @csrf
    @method('PUT')

    <div class="paletas">
      {{-- Cada cartão usa as cores da própria paleta (o data-paleta redefine as variáveis ali dentro). --}}
      @foreach ($paletas as $chave => $nome)
        <label class="paleta" data-paleta="{{ $chave }}">
          <input type="radio" name="paleta" value="{{ $chave }}" @checked($atual === $chave)>
          <strong>{{ $nome }}</strong>
          <span class="paleta-amostra"><span class="status">Aberta</span> <span class="status andamento">Em andamento</span></span>
          <span class="paleta-fraco">Texto secundário</span>
        </label>
      @endforeach

      <label class="paleta">
        <input type="radio" name="paleta" value="" @checked(! $atual)>
        <strong>Automática</strong>
        <span class="paleta-amostra"><span class="status">Aberta</span> <span class="status andamento">Em andamento</span></span>
        <span class="paleta-fraco">Segue o tema claro ou escuro do seu sistema</span>
      </label>
    </div>

    <p class="rodape">A escolha vale só para você, em qualquer navegador onde entrar.</p>

    <div class="barra-acoes">
      <button class="botao cheio" type="submit">Salvar</button>
    </div>
  </form>
@endsection

@extends('layouts.app')

@section('subabas')
  @include('configuracoes._subabas')
@endsection

@section('conteudo')
  <div class="barra">
    <h2>Aparência</h2>
  </div>

  @if ($errors->any())
    <ul class="erros">
      @foreach ($errors->all() as $erro)
        <li>{{ $erro }}</li>
      @endforeach
    </ul>
  @endif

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

      {{-- Personalizada: a pessoa escolhe as duas cores e o cartão já mostra como fica. --}}
      <label class="paleta" data-paleta="personalizada" data-paleta-personalizada
             style="--cor-fundo: {{ old('cor_fundo', $corFundo) }}; --cor-texto: {{ old('cor_texto', $corTexto) }};">
        <input type="radio" name="paleta" value="personalizada" @checked($atual === 'personalizada')>
        <strong>Personalizada</strong>
        <span class="paleta-amostra"><span class="status">Aberta</span> <span class="status andamento">Em andamento</span></span>
        <span class="paleta-cores">
          <span>Fundo <input type="color" name="cor_fundo" value="{{ old('cor_fundo', $corFundo) }}" aria-label="Cor do fundo"></span>
          <span>Texto <input type="color" name="cor_texto" value="{{ old('cor_texto', $corTexto) }}" aria-label="Cor do texto"></span>
        </span>
        <span class="paleta-fraco">Você escolhe as duas cores</span>
      </label>
    </div>

    <div class="barra secao">
      <h2>Modo do chat</h2>
    </div>

    <div class="paletas">
      {{-- Cada cartão mostra uma conversa de exemplo desenhada naquele modo. --}}
      @foreach ($modosDeChat as $chave => $nome)
        <label class="paleta">
          <input type="radio" name="modo_chat" value="{{ $chave }}" @checked($modoDeChat === $chave)>
          <strong>{{ $nome }}</strong>
          <ol class="mensagens amostra" data-chat="{{ $chave }}" aria-hidden="true">
            <li class="mensagem"><span class="meta"><x-avatar :pessoa="auth()->user()" /> Colega · 09:30</span><span class="texto">Conseguiu ver o chamado?</span></li>
            <li class="mensagem minha"><span class="meta"><x-avatar :pessoa="auth()->user()" /> Você · 09:31</span><span class="texto">Sim, já estou nele.</span></li>
          </ol>
          <span class="paleta-fraco">{{ $chave === 'lista' ? 'Uma mensagem embaixo da outra, com a foto ao lado' : 'Suas mensagens à direita, as dos outros à esquerda' }}</span>
        </label>
      @endforeach
    </div>

    <p class="rodape">As escolhas valem só para você, em qualquer navegador onde entrar.</p>

    <div class="barra-acoes">
      <button class="botao cheio" type="submit">Salvar</button>
    </div>
  </form>
@endsection

@push('scripts')
<script>
  // Paleta personalizada: mexer numa cor atualiza o cartão na hora e já marca essa opção.
  (() => {
    const cartao = document.querySelector('[data-paleta-personalizada]');
    for (const campo of cartao.querySelectorAll('input[type="color"]')) {
      campo.addEventListener('input', () => {
        cartao.style.setProperty(campo.name === 'cor_fundo' ? '--cor-fundo' : '--cor-texto', campo.value);
        cartao.querySelector('input[type="radio"]').checked = true;
      });
    }
  })();
</script>
@endpush

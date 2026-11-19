@extends('layouts.app')

@section('subabas')
  @include('configuracoes._subabas')
@endsection

@section('conteudo')
  <div class="barra">
    <h2>Aparência</h2>
  </div>

  {{-- Os erros do modal de aparência aparecem dentro dele; aqui ficam só os do formulário principal. --}}
  @if ($errors->any() && old('nome') === null)
    <ul class="erros">
      @foreach ($errors->all() as $erro)
        <li>{{ $erro }}</li>
      @endforeach
    </ul>
  @endif

  {{-- Os botões Excluir dos cartões ficam dentro do formulário principal, então cada um aponta
       (atributo form) para um destes formulários, que ficam fora dele. --}}
  @foreach ($aparencias as $aparencia)
    @if ($aparencia->podeSerAlteradaPor(auth()->user()))
      <form id="excluir-aparencia-{{ $aparencia->id }}" method="post" action="{{ route('configuracoes.aparencia.usuarios.destroy', $aparencia) }}" hidden
            data-confirmar="Excluir a aparência {{ $aparencia->nome }}?{{ $aparencia->pessoas_count ? ' '.$aparencia->pessoas_count.($aparencia->pessoas_count === 1 ? ' pessoa a usa e volta' : ' pessoas a usam e voltam').' para a automática.' : '' }}" data-confirmar-acao="Excluir">
        @csrf
        @method('DELETE')
      </form>
    @endif
  @endforeach

  <form method="post" action="{{ route('configuracoes.aparencia.update') }}">
    @csrf
    @method('PUT')

    <div class="barra secao primeira">
      <h2>Estilo</h2>
    </div>

    <div class="paletas">
      {{-- Cada cartão traz uma miniatura do estilo, com cores fixas (não dependem do estilo em uso). --}}
      @foreach ($estilos as $chave => $nome)
        <label class="paleta">
          <input type="radio" name="estilo" value="{{ $chave }}" @checked($estilo === $chave)>
          <strong>{{ $nome }}@if ($chave === \App\Models\Pessoa::estiloPadrao()) <span class="paleta-fraco">(padrão do sistema)</span>@endif</strong>
          @if ($chave === 'devboard')
            <span class="amostra-estilo amostra-devboard" aria-hidden="true">
              <span class="ae-menu"><i></i><i class="ae-ativo"></i><i></i><i></i></span>
              <span class="ae-corpo"><b>Tarefas</b><span class="ae-linha"><span class="ae-botao">+ Nova tarefa</span><span class="ae-status">Em andamento</span></span></span>
            </span>
            <span class="paleta-fraco">Menu lateral, fonte Roboto e azul do Design System do DevBoard</span>
          @else
            <span class="amostra-estilo amostra-classico" aria-hidden="true">
              <span class="ae-topo">GSTI</span>
              <span class="ae-abas"><i class="ae-ativo">Tarefas</i><i>E-mails</i></span>
              <span class="ae-corpo"><b>Tarefas</b><span class="ae-linha"><span class="ae-botao">+ Nova tarefa</span><span class="ae-status">Aberta</span></span></span>
            </span>
            <span class="paleta-fraco">Abas no alto, letra monoespaçada e as cores da aparência escolhida</span>
          @endif
        </label>
      @endforeach
    </div>

    <div class="barra secao">
      <h2>Aparências fixas</h2>
    </div>
    <p class="rodape aparencia-nota">No estilo DevBoard, as cores são as do DevBoard: a aparência escolhida só decide entre claro (as "no branco" e as de fundo claro) e escuro (as "no preto" e as de fundo escuro). A automática segue o sistema.</p>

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

    <div class="barra secao">
      <h2>Aparências dos usuários</h2>
      <button class="botao" type="button" data-novo>+ Adicionar aparência</button>
    </div>

    @if ($aparencias->isEmpty())
      <p class="paletas-vazio">Nenhuma ainda. Qualquer pessoa pode adicionar uma, com duas cores à escolha, e todos podem usar.</p>
    @else
      <div class="paletas">
        @foreach ($aparencias as $aparencia)
          <label class="paleta" data-paleta="usuario" style="{{ $aparencia->estilo() }}">
            <input type="radio" name="paleta" value="{{ $prefixo.$aparencia->id }}" @checked($atual === $prefixo.$aparencia->id)>
            <strong>{{ $aparencia->nome }}</strong>
            <span class="paleta-amostra"><span class="status">Aberta</span> <span class="status andamento">Em andamento</span></span>
            <span class="paleta-fraco">{{ $aparencia->autor ? 'Criada por '.$aparencia->autor->nome : 'Sem autor' }}</span>
            @if ($aparencia->podeSerAlteradaPor(auth()->user()))
              <span class="paleta-acoes">
                <button title="Editar" aria-label="Editar" class="botao so-icone" type="button" data-editar="{{ json_encode(['id' => $aparencia->id, 'nome' => $aparencia->nome, 'cor_fundo' => $aparencia->cor_fundo, 'cor_texto' => $aparencia->cor_texto]) }}"><x-icone nome="lapis" /></button>
                <button title="Excluir" aria-label="Excluir" class="botao so-icone" type="submit" form="excluir-aparencia-{{ $aparencia->id }}"><x-icone nome="lixeira" /></button>
              </span>
            @endif
          </label>
        @endforeach
      </div>
    @endif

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

    <div class="barra secao">
      <h2>Formato do texto</h2>
    </div>
    <p class="rodape aparencia-nota">Como o que você escreve no chat é lido. Em Markdown e HTML, selecionar um trecho mostra os botões de formatação. As mensagens já enviadas continuam como foram escritas.</p>

    <div class="paletas">
      @foreach ($formatos as $chave => $nome)
        <label class="paleta">
          <input type="radio" name="formato_texto" value="{{ $chave }}" @checked($formato === $chave)>
          <strong>{{ $nome }}</strong>
          <span class="paleta-fraco">{{ ['texto' => 'Como foi digitado, sem marcação', 'markdown' => '**negrito**, _itálico_, - lista', 'html' => '<strong>negrito</strong>, <em>itálico</em>'][$chave] }}</span>
        </label>
      @endforeach
    </div>

    <p class="rodape">As escolhas valem só para você, em qualquer navegador onde entrar.</p>

    <div class="barra-acoes">
      <button aria-label="Salvar" title="Salvar" class="botao so-icone cheio" type="submit"><x-icone nome="salvar" /></button>
    </div>
  </form>
  {{-- Modal único: serve para adicionar e editar uma aparência dos usuários --}}
  <dialog id="modal"
          data-url="{{ url('configuracoes/aparencias') }}"
          data-titulo-novo="Adicionar aparência"
          data-titulo-editar="Editar aparência"
          data-padrao="{{ json_encode(['nome' => '', 'cor_fundo' => '#001b2e', 'cor_texto' => '#7fdbff']) }}"
          @if ($errors->any() && old('nome') !== null) data-reabrir="{{ json_encode(collect(old())->except(['_token', '_method'])) }}" @endif>
    <button class="modal-x" type="button" data-cancelar aria-label="Fechar" title="Fechar">×</button>
    <form method="post">
      @csrf
      <input type="hidden" name="_method" value="POST">
      <input type="hidden" name="_id">
      <h2></h2>

      @if ($errors->any())
        <ul class="erros">
          @foreach ($errors->all() as $erro)
            <li>{{ $erro }}</li>
          @endforeach
        </ul>
      @endif

      <div class="campos">
        <label hidden># <input name="numero" disabled></label>
        <label>Nome <input name="nome" required maxlength="40" autocomplete="off"></label>
        <label>Cor do fundo <input name="cor_fundo" type="color" required></label>
        <label>Cor do texto <input name="cor_texto" type="color" required></label>
        {{-- Amostra: mostra na hora como as duas cores ficam juntas. --}}
        <div class="paleta" data-paleta="usuario" data-amostra aria-hidden="true">
          <strong>Amostra</strong>
          <span class="paleta-amostra"><span class="status">Aberta</span> <span class="status andamento">Em andamento</span></span>
          <span class="paleta-fraco">Texto secundário</span>
        </div>
      </div>
      <div class="modal-acoes">
        <button aria-label="Cancelar" title="Cancelar" class="botao so-icone" type="button" data-cancelar><x-icone nome="fechar" /></button>
        <button aria-label="Salvar" title="Salvar" class="botao so-icone cheio" type="submit"><x-icone nome="salvar" /></button>
      </div>
    </form>
  </dialog>
@endsection

@push('scripts')
<script>
  // Modal de aparência: a amostra acompanha as duas cores, ao abrir e enquanto a pessoa mexe nelas.
  (() => {
    const modal = document.getElementById('modal');
    const form = modal.querySelector('form');
    const amostra = modal.querySelector('[data-amostra]');
    const pintar = () => {
      amostra.style.setProperty('--cor-fundo', form.elements.cor_fundo.value);
      amostra.style.setProperty('--cor-texto', form.elements.cor_texto.value);
    };
    modal.addEventListener('modal:aberto', pintar);
    form.addEventListener('input', pintar);
  })();
</script>
@endpush

@extends('layouts.app')

@php
  $classeStatus = ['Aberta' => '', 'Em andamento' => 'andamento', 'Pausada' => 'pausada', 'Concluída' => 'concluida'];
@endphp

@section('conteudo')
  <div class="barra">
    <h2>Tarefas</h2>
    <button class="botao" type="button" data-novo>+ Nova tarefa</button>
  </div>

  <x-filtros padrao="Status" />

  <div class="rolagem">
    <table>
      <thead>
        <tr>
          <th>#</th>
          <th>Triagem</th>
          <th data-sem-filtro>Título</th>
          <th data-abas="{{ implode('|', \App\Models\Tarefa::ORDEM_NA_LISTA) }}">Status</th>
          <th>Projeto</th>
          <th>Sprint</th>
          <th>Responsável</th>
          <th>Abertura</th>
          <th>Prazo</th>
          <th>Ações</th>
        </tr>
      </thead>
      <tbody>
        @forelse ($tarefas as $tarefa)
          <tr>
            <td class="fraco">{{ str_pad($tarefa->id, 4, '0', STR_PAD_LEFT) }}</td>
            {{-- Só a cor: o título da triagem aparece ao passar o mouse, no filtro e no modal --}}
            <td @class(['fraco' => ! $tarefa->triagem]) data-ordem="{{ $tarefa->triagem?->titulo ?? '—' }}" data-valores="{{ $tarefa->triagem?->titulo ?? '—' }}">@if ($tarefa->triagem)<x-triagem :triagem="$tarefa->triagem" />@else—@endif</td>
            <td class="titulo">{{ $tarefa->titulo }}</td>
            <td data-ordem="{{ array_search($tarefa->status, \App\Models\Tarefa::ORDEM_NA_LISTA, true) }}" data-valores="{{ $tarefa->status }}{{ $tarefa->atrasada() ? '|Atrasada' : '' }}">
              <span class="status {{ $classeStatus[$tarefa->status] ?? '' }}">{{ $tarefa->status }}</span>
              @if ($tarefa->atrasada()) <span class="status atrasada">Atrasada</span> @endif
            </td>
            <td @class(['fraco' => ! $tarefa->projeto])>{{ $tarefa->projeto?->nome ?? '—' }}</td>
            <td @class(['fraco' => ! $tarefa->sprint]) @if ($tarefa->sprint) title="{{ $tarefa->sprint->periodo() }}" @endif>{{ $tarefa->sprint?->nome ?? '—' }}</td>
            <td @class(['fraco' => ! $tarefa->responsavel]) data-valores="{{ $tarefa->responsavel?->nome ?? '—' }}"><x-avatar :pessoa="$tarefa->responsavel" /> {{ $tarefa->responsavel?->nome ?? '—' }}</td>
            <td class="fraco">{{ $tarefa->abertura->format('d/m/Y') }}</td>
            <td @class(['fraco' => ! $tarefa->atrasada()])>{{ $tarefa->prazo?->format('d/m/Y') ?? '—' }}</td>
            <td>
              <button class="botao" type="button" data-editar="{{ json_encode([
                'id' => $tarefa->id,
                'titulo' => $tarefa->titulo,
                'status' => $tarefa->status,
                'responsavel_id' => $tarefa->responsavel_id,
                'projeto_id' => $tarefa->projeto_id,
                'triagem_id' => $tarefa->triagem_id,
                'sprint_id' => $tarefa->sprint_id,
                'abertura' => $tarefa->abertura->format('d/m/Y'),
                'prazo' => $tarefa->prazo?->format('d/m/Y'),
                'atrasada' => $tarefa->atrasada(),
              ]) }}">Interagir</button>
              <form class="em-linha" method="post" action="{{ route('tarefas.destroy', $tarefa) }}"
                    data-confirmar="Excluir a tarefa {{ str_pad($tarefa->id, 4, '0', STR_PAD_LEFT) }}? A conversa dela também é apagada." data-confirmar-acao="Excluir">
                @csrf
                @method('DELETE')
                <button class="botao" type="submit">Excluir</button>
              </form>
            </td>
          </tr>
        @empty
          <tr><td class="vazio" colspan="10">Nenhuma tarefa</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">{{ $tarefas->count() }} {{ $tarefas->count() === 1 ? 'tarefa' : 'tarefas' }}</p>

  {{-- Modal único: "Nova tarefa" mostra só os dados; "Interagir" tem as abas Conversa e Informações. --}}
  <dialog id="modal"
          data-url="{{ route('tarefas.index') }}"
          data-titulo-novo="Nova tarefa"
          data-titulo-editar="Interagir com a tarefa"
          data-usuario="{{ auth()->id() }}"
          data-chat="{{ auth()->user()->modoDeChat() }}"
          data-padrao="{{ json_encode(['status' => 'Aberta', 'responsavel_id' => '', 'projeto_id' => '', 'triagem_id' => '', 'sprint_id' => '', 'abertura' => today()->format('d/m/Y'), 'prazo' => '']) }}"
          @if ($errors->any()) data-reabrir="{{ json_encode(collect(old())->except(['_token', '_method'])) }}" @endif>
    <button class="modal-x" type="button" data-cancelar aria-label="Fechar" title="Fechar">×</button>
    <h2></h2>

    <div class="modal-abas" role="tablist" hidden>
      <button type="button" role="tab" data-aba="conversa">Conversa</button>
      <button type="button" role="tab" data-aba="dados">Informações</button>
    </div>

    <div class="modal-corpo">
      <form class="modal-dados" method="post">
        @csrf
        <input type="hidden" name="_method" value="POST">
        <input type="hidden" name="_id">

        @if ($errors->any())
          <ul class="erros">
            @foreach ($errors->all() as $erro)
              <li>{{ $erro }}</li>
            @endforeach
          </ul>
        @endif

        {{-- Só em "Nova tarefa": a IA lê um .eml e sugere o preenchimento, conversa incluída. --}}
        <fieldset class="importar" hidden>
          <legend>Importar de e-mail</legend>
          <input type="file" accept=".eml,message/rfc822" aria-label="Arquivo .eml" data-importar-arquivo>
          <button class="botao" type="button" data-importar>Preencher com IA</button>
          <p class="importar-estado" role="status" hidden></p>
        </fieldset>
        <input type="hidden" name="mensagens_importadas">

        <div class="campos">
          <label># <input name="numero" disabled></label>
          <label>Título <input name="titulo" required maxlength="200" autocomplete="off"></label>
          <label>Status
            <select name="status">
              @foreach (\App\Models\Tarefa::STATUS as $status)
                <option>{{ $status }}</option>
              @endforeach
            </select>
          </label>
          <label>Responsável
            <select name="responsavel_id">
              <option value="">— sem responsável —</option>
              @foreach ($pessoas as $pessoa)
                <option value="{{ $pessoa->id }}">{{ $pessoa->nome }}</option>
              @endforeach
            </select>
          </label>
          <label>Triagem
            <select name="triagem_id">
              <option value="">— sem triagem —</option>
              @foreach ($triagens as $triagem)
                <option value="{{ $triagem->id }}">{{ $triagem->titulo }}</option>
              @endforeach
            </select>
          </label>
          <label>Projeto
            <select name="projeto_id">
              <option value="">— sem projeto —</option>
              @foreach ($projetos as $projeto)
                <option value="{{ $projeto->id }}">{{ $projeto->nome }}</option>
              @endforeach
            </select>
          </label>
          <label>Sprint
            <select name="sprint_id">
              <option value="">— sem sprint —</option>
              @foreach ($sprints as $sprint)
                <option value="{{ $sprint->id }}">{{ $sprint->nome }} ({{ $sprint->periodo() }})</option>
              @endforeach
            </select>
          </label>
          {{-- Só leitura: a abertura é definida pelo servidor na criação e nunca muda. --}}
          <label>Abertura <input name="abertura" disabled></label>
          <label>Prazo (opcional) <x-campo-data nome="prazo" /></label>
        </div>
        <section class="importadas" hidden>
          <h3>
            <span data-importadas-titulo></span>
            <button class="botao" type="button" data-descartar>Descartar</button>
          </h3>
          <ol class="mensagens"></ol>
        </section>

        <div class="modal-acoes">
          <button class="botao" type="button" data-cancelar>Fechar</button>
          <button class="botao cheio" type="submit">Salvar</button>
        </div>
      </form>

      <section class="chat" hidden>
        {{-- Resumo da tarefa, para não perder o contexto enquanto conversa --}}
        <h3 data-resumo></h3>
        <ol class="mensagens" aria-live="polite"></ol>
        <form class="chat-envio">
          <textarea name="texto" rows="2" maxlength="2000"
                    placeholder="Escreva uma mensagem. Enter envia, Shift+Enter quebra a linha."></textarea>
          {{-- Arquivos escolhidos e ainda não enviados, com miniatura quando são imagens --}}
          <ul class="anexos pendentes" data-anexos-pendentes hidden></ul>
          <p class="chat-erro" role="alert" hidden></p>
          <div class="chat-acoes">
            <input type="file" multiple hidden data-anexos-arquivos
                   data-maximo="{{ \App\Models\Anexo::MAXIMO_POR_MENSAGEM }}" data-limite-kb="{{ \App\Models\Anexo::limiteEmKb() }}">
            <button class="botao" type="button" data-anexar title="Até {{ \App\Models\Anexo::MAXIMO_POR_MENSAGEM }} arquivos de {{ number_format(\App\Models\Anexo::limiteEmKb() / 1024, 0, ',', '.') }} MB cada">Anexar</button>
            <button class="botao cheio" type="submit">Enviar</button>
          </div>
        </form>
      </section>
    </div>
  </dialog>
@endsection

@push('scripts')
  <script src="{{ asset('js/chat.js') }}?v={{ filemtime(public_path('js/chat.js')) }}"></script>
  <script src="{{ asset('js/importar.js') }}?v={{ filemtime(public_path('js/importar.js')) }}"></script>
@endpush

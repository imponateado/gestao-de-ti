@extends('layouts.app')

@php
  $classeStatus = ['Aberta' => '', 'Em andamento' => 'andamento', 'Pausada' => 'pausada', 'Concluída' => 'concluida'];
@endphp

@section('conteudo')
  <div class="barra">
    <h2>Tarefas</h2>
    @can('tarefas.criar')
      <button class="botao" type="button" data-novo>+ Nova tarefa</button>
    @endcan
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
            @php($relacionadas = $tarefa->relacionadas())
            <td class="titulo">{{ $tarefa->titulo }}@if ($relacionadas->isNotEmpty()) <span class="relacoes" title="Relacionada a {{ $relacionadas->map->numero()->join(', ') }}">↔ {{ $relacionadas->count() }}</span>@endif</td>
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
              <button title="Interagir" aria-label="Interagir" class="botao so-icone" type="button" data-editar="{{ json_encode([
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
                // Só as que a pessoa enxerga: as outras ficam fora do formulário e não são tocadas ao salvar.
                'relacionadas' => $relacionadas->pluck('id')->intersect($tarefas->modelKeys())->values()->all(),
              ]) }}"><x-icone nome="lapis" /></button>
              @can('tarefas.excluir')
                <form class="em-linha" method="post" action="{{ route('tarefas.destroy', $tarefa) }}"
                      data-confirmar="Excluir a tarefa {{ str_pad($tarefa->id, 4, '0', STR_PAD_LEFT) }}? Ela sai da lista; a conversa e os anexos ficam guardados." data-confirmar-acao="Excluir">
                  @csrf
                  @method('DELETE')
                  <button title="Excluir" aria-label="Excluir" class="botao so-icone" type="submit"><x-icone nome="lixeira" /></button>
                </form>
              @endcan
            </td>
          </tr>
        @empty
          <tr><td class="vazio" colspan="10">Nenhuma tarefa</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">{{ $tarefas->count() }} {{ $tarefas->count() === 1 ? 'tarefa' : 'tarefas' }}</p>

  {{-- Modal único: "Nova tarefa" mostra só os dados; "Interagir" mostra Informações e Conversa lado a lado (abas no celular).
       Sem tarefas.editar, as Informações ficam só para leitura; sem tarefas.comentar, a conversa não tem o campo de envio (chat.js). --}}
  <dialog id="modal"
          data-url="{{ route('tarefas.index') }}"
          data-pode-editar="{{ auth()->user()->can('tarefas.editar') ? '1' : '0' }}"
          data-pode-comentar="{{ auth()->user()->can('tarefas.comentar') ? '1' : '0' }}"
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
          {{-- Preenchido pelo relacionadas.js: cada tarefa escolhida vira uma etiqueta com um relacionadas[] oculto.
               Escrever #0012 numa mensagem da conversa também relaciona. --}}
          <fieldset class="opcoes relacionadas" data-relacionadas>
            <legend>Tarefas relacionadas</legend>
            <input type="hidden" name="_relacionadas" value="1">
            <ul class="relacionadas-lista" data-relacionadas-lista></ul>
            <input class="relacionadas-busca" list="tarefas-para-relacionar" autocomplete="off"
                   placeholder="Número ou título da tarefa" aria-label="Relacionar a outra tarefa" data-relacionadas-busca>
            <datalist id="tarefas-para-relacionar">
              @foreach ($tarefas as $opcao)
                <option value="#{{ $opcao->numero() }} · {{ $opcao->titulo }}"></option>
              @endforeach
            </datalist>
          </fieldset>
        </div>
        <div class="modal-acoes">
          <button title="Fechar" aria-label="Fechar" class="botao so-icone" type="button" data-cancelar><x-icone nome="fechar" /></button>
          {{-- O endereço é preenchido pelo chat.js com a tarefa aberta --}}
          <a aria-label="Exportar conversa" title="Exportar conversa" class="botao so-icone" data-exportar hidden><x-icone nome="baixar" /></a>
          <button aria-label="Salvar" title="Salvar" class="botao so-icone cheio" type="submit" data-salvar><x-icone nome="salvar" /></button>
        </div>
      </form>

      <section class="chat" hidden>
        {{-- Resumo da tarefa, para não perder o contexto enquanto conversa --}}
        <h3 data-resumo></h3>
        @if ($diretrizes->isNotEmpty())
          {{-- Vêm todas; o chat.js mostra as da tarefa aberta (sem projeto = todas) e marca como nova a criada depois da abertura. --}}
          <details class="diretrizes" data-diretrizes>
            <summary>Diretrizes (<span data-diretrizes-total></span>) <span class="status andamento" data-diretrizes-novas hidden></span></summary>
            <ul>
              @foreach ($diretrizes as $diretriz)
                <li data-projetos="{{ $diretriz->projetos->pluck('id')->join('|') }}" data-criada="{{ $diretriz->created_at->toDateString() }}">
                  @if ($html = $diretriz->html())
                    <details>
                      <summary>{{ $diretriz->titulo }} <span class="status andamento" data-nova hidden>nova</span></summary>
                      <div class="texto formatado">{!! $html !!}</div>
                    </details>
                  @else
                    {{ $diretriz->titulo }} <span class="status andamento" data-nova hidden>nova</span>
                  @endif
                </li>
              @endforeach
            </ul>
          </details>
        @endif
        <ol class="mensagens" aria-live="polite"></ol>
        <form class="chat-envio">
          {{-- Aparece ao selecionar um trecho; o chat.js põe a marcação do formato escolhido em Configurações → Aparência --}}
          @if (($formato = auth()->user()->formatoDeTexto()) !== \App\Models\Mensagem::TEXTO)
            <div class="ferramentas" role="toolbar" aria-label="Formatação ({{ \App\Models\Mensagem::FORMATOS[$formato] }})" data-ferramentas="{{ $formato }}" hidden>
              <button class="botao so-icone" type="button" data-ferramenta="negrito" title="Negrito" aria-label="Negrito"><b>B</b></button>
              <button class="botao so-icone" type="button" data-ferramenta="italico" title="Itálico" aria-label="Itálico"><i>I</i></button>
              <button class="botao so-icone" type="button" data-ferramenta="riscado" title="Riscado" aria-label="Riscado"><s>S</s></button>
              <button class="botao so-icone" type="button" data-ferramenta="codigo" title="Código" aria-label="Código">&lt;/&gt;</button>
              <button class="botao so-icone" type="button" data-ferramenta="link" title="Link" aria-label="Link"><x-icone nome="link" /></button>
              <button class="botao so-icone" type="button" data-ferramenta="lista" title="Lista" aria-label="Lista">•</button>
              <button class="botao so-icone" type="button" data-ferramenta="citacao" title="Citação" aria-label="Citação">❝</button>
            </div>
          @endif
          <textarea name="texto" rows="2" maxlength="2000"
                    placeholder="Escreva uma mensagem. Enter envia, Shift+Enter quebra a linha."></textarea>
          {{-- Arquivos escolhidos e ainda não enviados, com miniatura quando são imagens --}}
          <ul class="anexos pendentes" data-anexos-pendentes hidden></ul>
          <p class="chat-erro" role="alert" hidden></p>
          <div class="chat-acoes">
            <input type="file" multiple hidden data-anexos-arquivos
                   data-maximo="{{ \App\Models\Anexo::MAXIMO_POR_MENSAGEM }}" data-limite-kb="{{ \App\Models\Anexo::limiteEmKb() }}">
            <button aria-label="Anexar" class="botao so-icone" type="button" data-anexar title="Anexar: até {{ \App\Models\Anexo::MAXIMO_POR_MENSAGEM }} arquivos de {{ number_format(\App\Models\Anexo::limiteEmKb() / 1024, 0, ',', '.') }} MB cada"><x-icone nome="anexar" /></button>
            <button title="Enviar" aria-label="Enviar" class="botao so-icone cheio" type="submit"><x-icone nome="enviar" /></button>
          </div>
        </form>
      </section>
    </div>
  </dialog>
@endsection

@push('scripts')
  <script src="{{ asset('js/chat.js') }}?v={{ filemtime(public_path('js/chat.js')) }}"></script>
  <script src="{{ asset('js/relacionadas.js') }}?v={{ filemtime(public_path('js/relacionadas.js')) }}"></script>@endpush

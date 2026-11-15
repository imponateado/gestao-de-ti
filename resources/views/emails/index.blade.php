@extends('layouts.app')

@use('App\Models\EmailRecebido')

@php
  $classeSituacao = [
      EmailRecebido::PENDENTE => 'andamento',
      EmailRecebido::APROVADO => 'concluida',
      EmailRecebido::ADICIONADO => 'concluida',
      EmailRecebido::REPROVADO => 'pausada',
  ];
  $buscando = $conexoes->filter->buscaEmails();
  $variasContas = $conexoes->count() > 1;
  $iaConfigurada = filled(config('services.anthropic.key'));
  $nomes = $pessoas->pluck('nome', 'id');
@endphp

@section('conteudo')
  <div class="barra">
    <h2>E-mails</h2>
    @if ($buscando->isNotEmpty())
      <form class="em-linha" method="post" action="{{ route('emails.buscar') }}">
        @csrf
        <button class="botao" type="submit">Buscar agora</button>
      </form>
    @endif
  </div>

  @if ($buscando->isEmpty())
    <p class="rodape">
      Nenhuma conta está trazendo e-mails. Em <a href="{{ route('configuracoes.conexoes.index') }}">Configurações → Conexões</a>,
      conecte a sua conta Google ou Microsoft e escolha a pasta (no Gmail, o marcador) cujos e-mails devem virar tarefa.
    </p>
  @else
    <ul class="contas-vigiadas">
      @foreach ($buscando as $conexao)
        <li>
          {{ \App\Models\Conexao::PROVEDORES[$conexao->provedor] }} · «{{ $conexao->pasta_nome }}» ·
          {{ $conexao->buscado_em ? 'última busca em '.$conexao->buscado_em->format('d/m/Y H:i') : 'ainda não buscou' }}
          @if ($conexao->erro_de_busca) <span class="status atrasada">{{ $conexao->erro_de_busca }}</span> @endif
        </li>
      @endforeach
    </ul>
  @endif

  <x-filtros padrao="Situação" />

  <div class="rolagem">
    <table>
      <thead>
        <tr>
          <th data-sem-filtro>Recebido</th>
          <th>De</th>
          <th data-sem-filtro>Assunto</th>
          @if ($variasContas)<th>Conta</th>@endif
          <th data-abas="{{ implode('|', EmailRecebido::SITUACOES) }}">Situação</th>
          <th data-sem-filtro>Tarefa</th>
          <th>Ações</th>
        </tr>
      </thead>
      <tbody>
        @forelse ($emails as $email)
          <tr>
            <td class="fraco" data-ordem="{{ $email->recebido_em?->format('Y-m-d H:i:s') ?? '' }}">{{ $email->recebido_em?->format('d/m/Y H:i') ?? '—' }}</td>
            <td>{{ $email->de ?: '—' }}</td>
            <td class="titulo">{{ $email->assunto ?: '(sem assunto)' }}</td>
            @if ($variasContas)<td>{{ \App\Models\Conexao::PROVEDORES[$email->conexao->provedor] }}</td>@endif
            <td data-ordem="{{ array_search($email->situacao, array_keys(EmailRecebido::SITUACOES), true) }}" data-valores="{{ EmailRecebido::SITUACOES[$email->situacao] }}">
              <span class="status {{ $classeSituacao[$email->situacao] }}">{{ EmailRecebido::SITUACOES[$email->situacao] }}</span>
            </td>
            <td @class(['fraco' => ! $email->tarefa])>
              {{ $email->tarefa ? str_pad($email->tarefa->id, 4, '0', STR_PAD_LEFT).' · '.$email->tarefa->titulo : '—' }}
            </td>
            <td>
              @if ($email->situacao === EmailRecebido::PENDENTE)
                <button class="botao" type="button" data-editar="{{ json_encode([
                  'id' => $email->id,
                  'titulo' => $email->tituloSugerido(),
                  'status' => $email->sugestao['status'] ?? 'Aberta',
                  'responsavel_id' => $email->sugestao['responsavel_id'] ?? '',
                  'triagem_id' => '',
                  'projeto_id' => '',
                  'sprint_id' => '',
                  'prazo' => '',
                  'email' => [
                    'de' => $email->de,
                    'assunto' => $email->assunto,
                    'recebido' => $email->recebido_em?->format('d/m/Y H:i'),
                    'anexos' => $email->anexos ?? [],
                    'nota' => match (true) {
                      $email->sugestao !== null => 'Preenchido pela IA. Revise antes de aprovar.',
                      filled($email->sugestao_erro) => $email->sugestao_erro.' Preencha você mesmo.',
                      ! $iaConfigurada => 'A IA não está configurada: o título veio do assunto e a conversa é o e-mail inteiro.',
                      default => 'A IA ainda está lendo este e-mail. Recarregue a página em instantes ou preencha você mesmo.',
                    },
                  ],
                  'mensagens' => array_map(fn ($mensagem) => [
                    'autor' => ($mensagem['autor_id'] ? $nomes[$mensagem['autor_id']] ?? null : null) ?? $mensagem['autor_nome'] ?? 'Autor desconhecido',
                    'quando' => $mensagem['quando'] ? \Illuminate\Support\Carbon::parse($mensagem['quando'])->format('d/m/Y H:i') : null,
                    'texto' => $mensagem['texto'],
                  ], $email->mensagensParaATarefa()),
                ]) }}">Revisar</button>
                <form class="em-linha" method="post" action="{{ route('emails.reprovar', $email) }}"
                      data-confirmar="Reprovar o e-mail «{{ $email->assunto ?: '(sem assunto)' }}»? As próximas mensagens dessa conversa também ficam de fora." data-confirmar-acao="Reprovar">
                  @csrf
                  <button class="botao" type="submit">Reprovar</button>
                </form>
              @elseif ($email->situacao === EmailRecebido::REPROVADO)
                <form class="em-linha" method="post" action="{{ route('emails.restaurar', $email) }}">
                  @csrf
                  <button class="botao" type="submit">Voltar para revisão</button>
                </form>
              @else
                <span class="fraco">—</span>
              @endif
            </td>
          </tr>
        @empty
          <tr><td class="vazio" colspan="{{ $variasContas ? 7 : 6 }}">Nenhum e-mail recebido</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">
    {{ $emails->count() }} {{ $emails->count() === 1 ? 'e-mail' : 'e-mails' }} ·
    respostas a conversas que já viraram tarefa entram direto na conversa da tarefa, sem passar por aqui.
  </p>

  {{-- Modal de revisão: aprovar cria a tarefa com estes campos e a conversa mostrada embaixo. --}}
  <dialog id="modal" class="largo"
          data-url="{{ route('emails.index') }}"
          data-titulo-editar="Revisar e-mail"
          data-padrao="{{ json_encode([]) }}"
          @if ($errors->any()) data-reabrir="{{ json_encode(collect(old())->except(['_token', '_method'])) }}" @endif>
    <button class="modal-x" type="button" data-cancelar aria-label="Fechar" title="Fechar">×</button>
    <form class="modal-dados" method="post">
      @csrf
      <input type="hidden" name="_method" value="PUT">
      <input type="hidden" name="_id">
      <h2></h2>

      @if ($errors->any())
        <ul class="erros">
          @foreach ($errors->all() as $erro)
            <li>{{ $erro }}</li>
          @endforeach
        </ul>
      @endif

      <p class="nota-do-email" data-email-nota></p>

      <div class="campos">
        <label># do e-mail <input name="numero" disabled></label>
        <label>Título da tarefa <input name="titulo" required maxlength="200" autocomplete="off"></label>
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
        <label>Prazo (opcional) <x-campo-data nome="prazo" /></label>
      </div>

      <section class="previa">
        <h3 data-email-cabecalho></h3>
        <ol class="mensagens"></ol>
      </section>

      <div class="modal-acoes">
        <button class="botao" type="button" data-cancelar>Fechar</button>
        <button class="botao cheio" type="submit">Aprovar e criar tarefa</button>
      </div>
    </form>
  </dialog>
@endsection

@push('scripts')
  <script src="{{ asset('js/emails.js') }}?v={{ filemtime(public_path('js/emails.js')) }}"></script>
@endpush

<!doctype html>
{{-- Aparência de Configurações → Aparência: uma fixa (data-paleta com a chave dela), uma criada por
     usuário (data-paleta="usuario" + as duas cores no style) ou nenhuma: aí as cores seguem o tema do sistema.
     Estilo (data-estilo): "classico" é só o app.css; "devboard" liga as regras de devboard.css, que tem
     cores próprias e usa da aparência só o claro/escuro (data-tema; sem ele, segue o sistema). --}}
@php
  $eu = auth()->user();
  $aparencia = $eu?->aparencia;
  $estilo = $eu?->estiloEscolhido() ?? \App\Models\Pessoa::estiloPadrao();
  $tema = $eu?->tema();
@endphp
<html lang="pt-BR" data-estilo="{{ $estilo }}" @if ($tema) data-tema="{{ $tema }}" @endif @if ($aparencia) data-paleta="usuario" style="{{ $aparencia->estilo() }}" @elseif ($eu?->paleta) data-paleta="{{ $eu->paleta }}" @endif>
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="csrf-token" content="{{ csrf_token() }}">
<title>{{ config('app.name') }}</title>
@if ($estilo === 'devboard')
  <link rel="preconnect" href="https://fonts.googleapis.com">
  <link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
  <link rel="stylesheet" href="https://fonts.googleapis.com/css2?family=Roboto:wght@400;500;600;700&amp;display=swap">
@endif
<link rel="stylesheet" href="{{ asset('css/app.css') }}?v={{ filemtime(public_path('css/app.css')) }}">
<link rel="stylesheet" href="{{ asset('css/devboard.css') }}?v={{ filemtime(public_path('css/devboard.css')) }}">
</head>
<body @class(['com-menu' => (bool) $eu])>

{{-- Ícones no traço do Lucide. Os do menu só aparecem no estilo DevBoard; os dos botões, nos dois. --}}
<svg width="0" height="0" style="position:absolute" aria-hidden="true">
  <defs>
    <symbol id="i-tarefas" viewBox="0 0 24 24"><rect x="3" y="3" width="18" height="18" rx="2"/><path d="M9 3v18M15 3v12"/></symbol>
    <symbol id="i-emails" viewBox="0 0 24 24"><rect x="2" y="4" width="20" height="16" rx="2"/><path d="m22 6-10 7L2 6"/></symbol>
    <symbol id="i-sprints" viewBox="0 0 24 24"><path d="m12 3 9 5-9 5-9-5z"/><path d="m3 13 9 5 9-5"/></symbol>
    <symbol id="i-pessoas" viewBox="0 0 24 24"><circle cx="9" cy="8" r="4"/><path d="M2 21a7 7 0 0 1 14 0M16 3.5a4 4 0 0 1 0 9M22 21a7 7 0 0 0-4-6.3"/></symbol>
    <symbol id="i-times" viewBox="0 0 24 24"><rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/><rect x="14" y="14" width="7" height="7" rx="1"/></symbol>
    <symbol id="i-projetos" viewBox="0 0 24 24"><path d="M3 7a2 2 0 0 1 2-2h4l2 2.5h8a2 2 0 0 1 2 2V18a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z"/></symbol>
    <symbol id="i-papeis" viewBox="0 0 24 24"><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10"/><path d="m9 12 2 2 4-4"/></symbol>
    <symbol id="i-triagem" viewBox="0 0 24 24"><path d="M3 12h4l3-8 4 16 3-8h4"/></symbol>
    <symbol id="i-diretrizes" viewBox="0 0 24 24"><path d="M4 19.5v-15A2.5 2.5 0 0 1 6.5 2H20v20H6.5a2.5 2.5 0 0 1 0-5H20M8 7h8M8 11h6"/></symbol>
    <symbol id="i-configuracoes" viewBox="0 0 24 24"><path d="M4 21v-7M4 10V3M12 21v-9M12 8V3M20 21v-5M20 12V3M1 14h6M9 8h6M17 16h6"/></symbol>
    <symbol id="i-sair" viewBox="0 0 24 24"><path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4M16 17l5-5-5-5M21 12H9"/></symbol>
    {{-- Botões só com ícone (classe so-icone), nos dois estilos --}}
    <symbol id="i-lapis" viewBox="0 0 24 24"><path d="M21.174 6.812a1 1 0 0 0-3.986-3.987L3.842 16.174a2 2 0 0 0-.5.83l-1.321 4.352a.5.5 0 0 0 .623.622l4.353-1.32a2 2 0 0 0 .83-.497zM15 5l4 4"/></symbol>
    <symbol id="i-fechar" viewBox="0 0 24 24"><path d="M18 6 6 18M6 6l12 12"/></symbol>
    <symbol id="i-enviar" viewBox="0 0 24 24"><path d="M14.536 21.686a.5.5 0 0 0 .937-.024l6.5-19a.496.496 0 0 0-.635-.635l-19 6.5a.5.5 0 0 0-.024.937l7.93 3.18a2 2 0 0 1 1.112 1.11zM21.854 2.147l-10.94 10.939"/></symbol>
    <symbol id="i-anexar" viewBox="0 0 24 24"><path d="m21.44 11.05-9.19 9.19a6 6 0 0 1-8.49-8.49l8.57-8.57A4 4 0 1 1 18 8.84l-8.59 8.57a2 2 0 0 1-2.83-2.83l8.49-8.48"/></symbol>
    <symbol id="i-lixeira" viewBox="0 0 24 24"><path d="M3 6h18M19 6v14c0 1-1 2-2 2H7c-1 0-2-1-2-2V6M8 6V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2M10 11v6M14 11v6"/></symbol>
    <symbol id="i-salvar" viewBox="0 0 24 24"><path d="M15.2 3a2 2 0 0 1 1.4.6l3.8 3.8a2 2 0 0 1 .6 1.4V19a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2zM17 21v-7a1 1 0 0 0-1-1H8a1 1 0 0 0-1 1v7M7 3v4a1 1 0 0 0 1 1h7"/></symbol>
    <symbol id="i-baixar" viewBox="0 0 24 24"><path d="M12 15V3M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4M7 10l5 5 5-5"/></symbol>
    <symbol id="i-aprovar" viewBox="0 0 24 24"><path d="M20 6 9 17l-5-5"/></symbol>
    <symbol id="i-recusar" viewBox="0 0 24 24"><circle cx="12" cy="12" r="10"/><path d="m4.9 4.9 14.2 14.2"/></symbol>
    <symbol id="i-link" viewBox="0 0 24 24"><path d="M10 13a5 5 0 0 0 7.54.54l3-3a5 5 0 0 0-7.07-7.07l-1.72 1.71M14 11a5 5 0 0 0-7.54-.54l-3 3a5 5 0 0 0 7.07 7.07l1.71-1.71"/></symbol>
  </defs>
</svg>

<header>
  <h1><span class="marca" aria-hidden="true"><i></i><i></i><i></i></span>{{ config('app.name') }}</h1>
  @guest
    <p class="marca-frase">Tarefas, conversas e e&#8209;mails da equipe num lugar só.</p>
  @endguest
  @auth
    <form class="usuario" method="post" action="{{ route('sair') }}">
      @csrf
      <x-avatar :pessoa="auth()->user()" />
      <span>{{ auth()->user()->nome }}@if (auth()->user()->admin) · admin @endif</span>
      <button class="botao" type="submit" title="Sair"><svg class="icone" aria-hidden="true"><use href="#i-sair"/></svg><span>Sair</span></button>
    </form>
  @endauth
</header>

@auth
  @php
    // [ícone, rota, rotas em que a aba fica marcada, nome, permissão para ver (null = todos)]
    $abas = [
      'Trabalho' => [
        ['tarefas', 'tarefas.index', 'tarefas.*', 'Tarefas', 'tarefas.ver'],
        ['emails', 'emails.index', 'emails.*', 'E-mails', 'emails.usar'],
        ['sprints', 'sprints.index', 'sprints.*', 'Sprints', 'sprints.ver'],
      ],
      'Cadastros' => [
        ['pessoas', 'pessoas.index', 'pessoas.*', 'Pessoas', 'pessoas.ver'],
        ['times', 'times.index', 'times.*', 'Times', 'times.ver'],
        ['projetos', 'projetos.index', 'projetos.*', 'Projetos', 'projetos.ver'],
        ['papeis', 'papeis.index', 'papeis.*', 'Papéis', 'papeis.ver'],
        ['triagem', 'triagens.index', 'triagens.*', 'Triagem', 'triagens.ver'],
        ['diretrizes', 'diretrizes.index', 'diretrizes.*', 'Diretrizes', 'diretrizes.ver'],
      ],
      'Conta' => [
        ['configuracoes', 'configuracoes', 'configuracoes*', 'Configurações', null],
      ],
    ];
    // Só as abas que a pessoa pode ver; um grupo que fica vazio some inteiro.
    $abas = array_filter(array_map(
      fn ($links) => array_filter($links, fn ($link) => $link[4] === null || $eu->can($link[4])),
      $abas,
    ));
  @endphp
  <nav>
    @foreach ($abas as $grupo => $links)
      {{-- Título do grupo: só aparece no menu lateral do estilo DevBoard --}}
      <span class="nav-grupo" aria-hidden="true">{{ $grupo }}</span>
      @foreach ($links as [$icone, $rota, $ativa, $nome])
        <a href="{{ route($rota) }}" title="{{ $nome }}" @if (request()->routeIs($ativa)) aria-current="page" @endif><svg class="icone" aria-hidden="true"><use href="#i-{{ $icone }}"/></svg>{{ $nome }}</a>
      @endforeach
    @endforeach
  </nav>
@endauth

@yield('subabas')

<main>
  {{-- Toast: aparece no alto da tela e some sozinho (ver .aviso no app.css) --}}
  @if (session('aviso'))
    <p class="aviso" role="status" title="Clique para fechar">{{ session('aviso') }}</p>
  @endif

  @yield('conteudo')
</main>

{{-- Confirmação de ações destrutivas: usada por todo formulário com data-confirmar --}}
<dialog id="confirmacao" class="confirmacao">
  <button class="modal-x" type="button" data-cancelar aria-label="Fechar" title="Fechar">×</button>
  <h2>Confirmar</h2>
  <p data-confirmacao-texto></p>
  <div class="modal-acoes">
    <button aria-label="Cancelar" title="Cancelar" class="botao so-icone" type="button" data-cancelar><x-icone nome="fechar" /></button>
    <button class="botao cheio" type="button" data-confirmacao-sim>Confirmar</button>
  </div>
</dialog>

@stack('scripts')
<script src="{{ asset('js/listas.js') }}?v={{ filemtime(public_path('js/listas.js')) }}"></script>
<script src="{{ asset('js/app.js') }}?v={{ filemtime(public_path('js/app.js')) }}"></script>
</body>
</html>

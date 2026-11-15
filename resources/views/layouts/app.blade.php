<!doctype html>
{{-- Aparência de Configurações → Aparência: uma fixa (data-paleta com a chave dela), uma criada por
     usuário (data-paleta="usuario" + as duas cores no style) ou nenhuma: aí as cores seguem o tema do sistema --}}
@php($aparencia = auth()->user()?->aparencia)
<html lang="pt-BR" @if ($aparencia) data-paleta="usuario" style="{{ $aparencia->estilo() }}" @elseif (auth()->user()?->paleta) data-paleta="{{ auth()->user()->paleta }}" @endif>
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="csrf-token" content="{{ csrf_token() }}">
<title>{{ config('app.name') }}</title>
<link rel="stylesheet" href="{{ asset('css/app.css') }}?v={{ filemtime(public_path('css/app.css')) }}">
</head>
<body>

<header>
  <h1>{{ config('app.name') }}</h1>
  @auth
    <form class="usuario" method="post" action="{{ route('sair') }}">
      @csrf
      <x-avatar :pessoa="auth()->user()" />
      <span>{{ auth()->user()->nome }}@if (auth()->user()->admin) · admin @endif</span>
      <button class="botao" type="submit">Sair</button>
    </form>
  @endauth
</header>

@auth
  <nav>
    <a href="{{ route('tarefas.index') }}" @if (request()->routeIs('tarefas.*')) aria-current="page" @endif>Tarefas</a>
    <a href="{{ route('emails.index') }}" @if (request()->routeIs('emails.*')) aria-current="page" @endif>E-mails</a>
    <a href="{{ route('sprints.index') }}" @if (request()->routeIs('sprints.*')) aria-current="page" @endif>Sprints</a>
    <a href="{{ route('pessoas.index') }}" @if (request()->routeIs('pessoas.*')) aria-current="page" @endif>Pessoas</a>
    <a href="{{ route('times.index') }}" @if (request()->routeIs('times.*')) aria-current="page" @endif>Times</a>
    <a href="{{ route('projetos.index') }}" @if (request()->routeIs('projetos.*')) aria-current="page" @endif>Projetos</a>
    <a href="{{ route('papeis.index') }}" @if (request()->routeIs('papeis.*')) aria-current="page" @endif>Papéis</a>
    <a href="{{ route('triagens.index') }}" @if (request()->routeIs('triagens.*')) aria-current="page" @endif>Triagem</a>
    <a href="{{ route('configuracoes') }}" @if (request()->routeIs('configuracoes*')) aria-current="page" @endif>Configurações</a>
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
    <button class="botao" type="button" data-cancelar>Cancelar</button>
    <button class="botao cheio" type="button" data-confirmacao-sim>Confirmar</button>
  </div>
</dialog>

@stack('scripts')
<script src="{{ asset('js/listas.js') }}?v={{ filemtime(public_path('js/listas.js')) }}"></script>
<script src="{{ asset('js/app.js') }}?v={{ filemtime(public_path('js/app.js')) }}"></script>
</body>
</html>

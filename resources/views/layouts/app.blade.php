<!doctype html>
<html lang="pt-BR">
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
</header>

<nav>
  <a href="{{ route('tarefas.index') }}" @if (request()->routeIs('tarefas.*')) aria-current="page" @endif>Tarefas</a>
  <a href="{{ route('pessoas.index') }}" @if (request()->routeIs('pessoas.*')) aria-current="page" @endif>Pessoas</a>
  <a href="{{ route('configuracoes') }}" @if (request()->routeIs('configuracoes.*')) aria-current="page" @endif>Configurações</a>
</nav>

@yield('subabas')

<main>
  @if (session('aviso'))
    <p class="aviso" role="status">{{ session('aviso') }}</p>
  @endif

  @yield('conteudo')
</main>

@stack('scripts')
<script src="{{ asset('js/app.js') }}?v={{ filemtime(public_path('js/app.js')) }}"></script>
</body>
</html>

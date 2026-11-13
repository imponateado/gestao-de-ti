@extends('layouts.app')

@section('conteudo')
  <div class="cartao">
    <h2>Link de acesso inválido</h2>
    <div class="campos">
      <p class="cartao-texto">
        Este link já foi usado, expirou ou foi substituído por um mais novo.
        Peça a um administrador que gere outro link de acesso para você.
      </p>
    </div>
    <div class="modal-acoes">
      <a class="botao" href="{{ route('login') }}">Ir para a entrada</a>
    </div>
  </div>
@endsection

@props(['padrao' => null])
{{--
  Barra de filtros da tabela que vem logo abaixo: à esquerda escolhe-se a coluna, à direita
  aparecem em abas os valores dela (sempre começando por "Todos"). Quem monta as opções e
  filtra é public/js/listas.js, lendo a própria tabela. "padrao" é a coluna que vem escolhida.
--}}
<div class="barra filtros" data-filtros @if ($padrao) data-coluna-padrao="{{ $padrao }}" @endif hidden>
  <select data-filtro-coluna aria-label="Coluna do filtro"></select>
  <div class="filtro-abas" role="group" aria-label="Valores da coluna"></div>
</div>

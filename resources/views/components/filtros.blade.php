@props(['padrao' => null])
{{--
  Barra de filtros da tabela que vem logo abaixo: à esquerda escolhe-se a coluna e digita-se
  a busca (que procura em todas as colunas); à direita aparecem em abas os valores da coluna
  escolhida (sempre começando por "Todos"). Cada coluna guarda o seu valor, então dá para filtrar
  por várias ao mesmo tempo; os filtros ativos aparecem como etiquetas embaixo. Tudo vale junto.
  Quem monta as opções e filtra é public/js/listas.js, lendo a própria tabela. "padrao" é a
  coluna que vem escolhida.
--}}
<div class="barra filtros" data-filtros @if ($padrao) data-coluna-padrao="{{ $padrao }}" @endif hidden>
  <select data-filtro-coluna aria-label="Coluna do filtro"></select>
  <input type="search" data-filtro-busca placeholder="Buscar…" aria-label="Buscar nesta lista" autocomplete="off">
  <div class="filtro-abas" role="group" aria-label="Valores da coluna"></div>
  <div class="filtros-ativos" data-filtros-ativos aria-label="Filtros ativos" aria-live="polite" hidden></div>
</div>

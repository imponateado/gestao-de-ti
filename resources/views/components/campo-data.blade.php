@props(['nome', 'obrigatorio' => false])
{{--
  Campo de data sempre em dia/mês/ano. O campo nativo do navegador segue o idioma do navegador,
  não o do sistema, então aqui ele é de texto, com o calendário aberto pelo botão (public/js/app.js).
  No controller, use datasParaOBanco() antes de validar.
--}}
<span class="campo-data">
  <input name="{{ $nome }}" data-data inputmode="numeric" placeholder="dd/mm/aaaa" maxlength="10" pattern="\d{2}/\d{2}/\d{4}"
         title="Use dia/mês/ano, por exemplo 31/12/2026" autocomplete="off" @required($obrigatorio)>
  <button class="botao" type="button" data-data-abrir aria-label="Escolher a data no calendário" title="Calendário">▦</button>
  <input type="date" data-data-calendario tabindex="-1" aria-hidden="true">
</span>

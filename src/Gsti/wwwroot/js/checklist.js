// "Checklist", na aba Informações da tarefa: cada item é uma linha (caixa + texto + ×) com um
// checklist[] oculto ("[x] texto" feito, "[ ] texto" a fazer), enviado junto com o formulário.
(() => {
  const modal = document.getElementById('modal');
  const campo = modal?.querySelector('[data-checklist]');
  if (!campo) return;

  const lista = campo.querySelector('[data-checklist-lista]');
  const novo = campo.querySelector('[data-checklist-novo]');
  const FEITO = '[x] ', A_FAZER = '[ ] ';

  function adicionar(item) {
    const feito = item.startsWith(FEITO);
    const texto = item.startsWith(FEITO) || item.startsWith(A_FAZER) ? item.slice(FEITO.length) : item;

    const li = document.createElement('li');
    const rotulo = document.createElement('label');
    const caixa = document.createElement('input');
    caixa.type = 'checkbox';
    caixa.checked = feito;
    const oculto = document.createElement('input');
    oculto.type = 'hidden';
    oculto.name = 'checklist[]';
    const atualizar = () => { oculto.value = (caixa.checked ? FEITO : A_FAZER) + texto; li.classList.toggle('feito', caixa.checked); };
    caixa.addEventListener('change', atualizar);
    rotulo.append(caixa, ' ', texto);

    const tirar = document.createElement('button');
    tirar.type = 'button';
    tirar.className = 'checklist-tirar';
    tirar.textContent = '×';
    tirar.title = tirar.ariaLabel = `Tirar «${texto}» da checklist (vale ao salvar)`;
    // O foco não pode cair no <body> com o item que sumiu: vai para o próximo × (ou para o campo de novo item).
    tirar.addEventListener('click', () => {
      const proximo = li.nextElementSibling ?? li.previousElementSibling;
      li.remove();
      (proximo?.querySelector('.checklist-tirar') ?? novo).focus();
    });

    li.append(rotulo, tirar, oculto);
    lista.append(li);
    atualizar();
  }

  novo.addEventListener('keydown', (evento) => {
    if (evento.key !== 'Enter') return;
    evento.preventDefault(); // Enter aqui adiciona o item, não envia o formulário
    if (novo.value.trim()) adicionar(novo.value.trim());
    novo.value = '';
  });

  modal.addEventListener('modal:aberto', (evento) => {
    novo.value = '';
    lista.replaceChildren();
    for (const item of evento.detail.registro?.checklist ?? []) adicionar(item);
  });
})();

// "Tarefas relacionadas", na aba Informações da tarefa: cada relacionada vira uma etiqueta
// (#0012 · título) com um relacionadas[] oculto, enviado junto com o formulário. Clicar no
// número abre a outra tarefa; o × desfaz a relação (vale ao salvar).
(() => {
  const modal = document.getElementById('modal');
  const campo = modal?.querySelector('[data-relacionadas]');
  if (!campo) return;

  const lista = campo.querySelector('[data-relacionadas-lista]');
  const busca = campo.querySelector('[data-relacionadas-busca]');
  let atual = null; // tarefa aberta no modal (null em "Nova tarefa")

  const numero = (id) => String(id).padStart(4, '0');

  // As tarefas da página, pelos botões "Interagir" da lista: título e o botão que abre cada uma.
  function tarefa(id) {
    for (const botao of document.querySelectorAll('main [data-editar]')) {
      const registro = JSON.parse(botao.dataset.editar);
      if (String(registro.id) === String(id)) return { registro, botao };
    }
    return null;
  }

  function abrir(id) {
    const alvo = tarefa(id);
    if (!alvo) return;
    modal.close();
    alvo.botao.click(); // o app.js reabre o modal com a outra tarefa
  }

  function adicionar(id) {
    id = String(Number(id));
    if (id === String(atual) || lista.querySelector(`input[value="${id}"]`)) return;

    const li = document.createElement('li');
    const rotulo = document.createElement('button');
    rotulo.type = 'button';
    rotulo.className = 'relacionada-abrir';
    rotulo.title = 'Abrir esta tarefa';
    rotulo.textContent = [`#${numero(id)}`, tarefa(id)?.registro.titulo].filter(Boolean).join(' · ');
    rotulo.addEventListener('click', () => abrir(id));

    const tirar = document.createElement('button');
    tirar.type = 'button';
    tirar.className = 'relacionada-tirar';
    tirar.textContent = '×';
    tirar.title = tirar.ariaLabel = `Desfazer a relação com a tarefa ${numero(id)} (vale ao salvar)`;
    tirar.addEventListener('click', () => li.remove());

    const oculto = document.createElement('input');
    oculto.type = 'hidden';
    oculto.name = 'relacionadas[]';
    oculto.value = id;

    li.append(rotulo, tirar, oculto);
    lista.append(li);
  }

  // "#12", "12" ou uma opção da lista ("#0012 · Título") viram etiqueta.
  function resolver() {
    const achado = /^#?0*(\d+)/.exec(busca.value.trim());
    if (achado && tarefa(achado[1])) {
      adicionar(achado[1]);
      busca.value = '';
    }
  }

  busca.addEventListener('input', () => { if (busca.value.includes('·')) resolver(); }); // escolheu da lista
  busca.addEventListener('change', resolver);
  busca.addEventListener('keydown', (evento) => {
    if (evento.key === 'Enter') { evento.preventDefault(); resolver(); } // Enter aqui não envia o formulário
  });

  modal.addEventListener('modal:aberto', (evento) => {
    const { id, registro } = evento.detail;
    atual = id;
    busca.value = '';
    lista.replaceChildren();
    for (const relacionada of registro.relacionadas ?? []) adicionar(relacionada);
  });

  // Uma mensagem com "#0012" relacionou tarefas (o chat.js avisa): a etiqueta aparece já, e os
  // botões das duas linhas passam a saber da relação, para o modal abrir certo da próxima vez.
  function anotarNaLinha(de, para) {
    const alvo = tarefa(de);
    if (!alvo) return;
    const atuais = (alvo.registro.relacionadas ?? []).map(Number);
    alvo.registro.relacionadas = [...new Set([...atuais, Number(para)])];
    alvo.botao.dataset.editar = JSON.stringify(alvo.registro);
  }

  modal.addEventListener('tarefa:relacionadas', (evento) => {
    for (const { id } of evento.detail.relacionadas) {
      adicionar(id);
      anotarNaLinha(atual, id);
      anotarNaLinha(id, atual);
    }
  });
})();

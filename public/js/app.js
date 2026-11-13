// Modal único de cada tela: o mesmo <dialog id="modal"> serve para adicionar e editar.
const modal = document.getElementById('modal');

if (modal) {
  const form = modal.querySelector('form');
  const erros = modal.querySelector('.erros');

  const registroDaLinha = (id) => {
    for (const botao of document.querySelectorAll('[data-editar]')) {
      const registro = JSON.parse(botao.dataset.editar);
      if (String(registro.id) === String(id)) return registro;
    }
    return {};
  };

  // registro: valores dos campos; id: null/'' ao adicionar; manterErros: reabertura após validação do servidor
  function abrirModal(registro, id, manterErros = false) {
    form.reset();
    for (const [nome, valor] of Object.entries(registro)) {
      const campo = form.elements[nome];
      if (campo && !nome.startsWith('_')) campo.value = valor ?? '';
    }

    form.elements._id.value = id || '';
    form.elements._method.value = id ? 'PUT' : 'POST';
    form.action = id ? `${modal.dataset.url}/${id}` : modal.dataset.url;
    form.elements.numero.value = id ? String(id).padStart(4, '0') : 'automático';
    modal.querySelector('h2').textContent = id ? modal.dataset.tituloEditar : modal.dataset.tituloNovo;
    if (erros) erros.hidden = !manterErros;

    modal.showModal();
    form.querySelector('.campos input:not(:disabled), .campos select').focus();

    // Telas com algo a mais no modal (as abas e a conversa da tarefa) reagem a este evento.
    modal.dispatchEvent(new CustomEvent('modal:aberto', { detail: { id: id || null, registro, comErros: manterErros } }));
  }

  document.querySelector('[data-novo]').addEventListener('click', () => {
    abrirModal(JSON.parse(modal.dataset.padrao), null);
  });

  document.addEventListener('click', (evento) => {
    const editar = evento.target.closest('[data-editar]');
    if (editar) {
      const registro = JSON.parse(editar.dataset.editar);
      abrirModal(registro, registro.id);
    }
    if (evento.target.closest('[data-cancelar]')) modal.close();
  });

  // O servidor recusou o envio: reabre o modal com o que a pessoa tinha digitado,
  // completando com os valores que o formulário não envia (campos só de leitura).
  if (modal.dataset.reabrir) {
    const antigo = JSON.parse(modal.dataset.reabrir);
    const base = antigo._id ? registroDaLinha(antigo._id) : JSON.parse(modal.dataset.padrao);
    abrirModal({ ...base, ...antigo }, antigo._id, true);
  }
}

// Formulários de exclusão pedem confirmação antes de enviar.
document.addEventListener('submit', (evento) => {
  const pergunta = evento.target.dataset.confirmar;
  if (pergunta && !confirm(pergunta)) evento.preventDefault();
});

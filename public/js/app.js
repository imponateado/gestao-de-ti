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
  function abrirModal(registro, id, manterErros = false, titulo = null) {
    form.reset();
    // form.reset() não limpa campos ocultos preenchidos por script; os de controle (_token etc.) ficam.
    for (const oculto of form.querySelectorAll('input[type="hidden"]')) {
      if (!oculto.name.startsWith('_')) oculto.value = '';
    }
    for (const [nome, valor] of Object.entries(registro)) {
      // Lista de valores: marca as caixas de seleção de mesmo nome (ex.: os times da pessoa).
      if (Array.isArray(valor)) {
        const marcados = valor.map(String);
        for (const caixa of form.querySelectorAll(`input[type="checkbox"][name="${nome}[]"]`)) {
          caixa.checked = marcados.includes(caixa.value);
        }
        continue;
      }
      const campo = form.elements[nome];
      if (campo && !nome.startsWith('_')) campo.value = valor ?? '';
    }

    form.elements._id.value = id || '';
    form.elements._method.value = id ? 'PUT' : 'POST';
    form.action = id ? `${modal.dataset.url}/${id}` : modal.dataset.url;
    form.elements.numero.value = id ? String(id).padStart(4, '0') : 'automático';
    modal.querySelector('h2').textContent = titulo || (id ? modal.dataset.tituloEditar : modal.dataset.tituloNovo);
    if (erros) erros.hidden = !manterErros;

    // Blocos que somem quando outro campo está preenchido (ex.: "Administrador" numa solicitação).
    for (const bloco of form.querySelectorAll('[data-so-sem]')) {
      bloco.hidden = !!form.elements[bloco.dataset.soSem]?.value;
    }

    modal.showModal();
    form.querySelector('.campos input:not(:disabled), .campos select').focus();

    // Telas com algo a mais no modal (as abas e a conversa da tarefa) reagem a este evento.
    modal.dispatchEvent(new CustomEvent('modal:aberto', { detail: { id: id || null, registro, comErros: manterErros } }));
  }

  document.addEventListener('click', (evento) => {
    // Botões de criar: podem trazer um título próprio e valores a mais para o formulário.
    const novo = evento.target.closest('[data-novo]');
    if (novo) {
      const extra = novo.dataset.extra ? JSON.parse(novo.dataset.extra) : {};
      abrirModal({ ...JSON.parse(modal.dataset.padrao), ...extra }, null, false, novo.dataset.titulo || null);
    }
    const editar = evento.target.closest('[data-editar]');
    if (editar) {
      const registro = JSON.parse(editar.dataset.editar);
      abrirModal(registro, registro.id);
    }
  });

  // O servidor recusou o envio: reabre o modal com o que a pessoa tinha digitado,
  // completando com os valores que o formulário não envia (campos só de leitura).
  if (modal.dataset.reabrir) {
    const antigo = JSON.parse(modal.dataset.reabrir);
    const base = antigo._id ? registroDaLinha(antigo._id) : JSON.parse(modal.dataset.padrao);
    const titulo = antigo.solicitacao ? modal.dataset.tituloSolicitacao : null;
    abrirModal({ ...base, ...antigo }, antigo._id, true, titulo);
  }
}

// Qualquer botão com data-cancelar (o X e os "Cancelar"/"Fechar") fecha o modal em que está.
document.addEventListener('click', (evento) => {
  const cancelar = evento.target.closest('[data-cancelar]');
  if (cancelar) cancelar.closest('dialog')?.close();
});

// Formulários com data-confirmar (excluir, recusar) abrem o modal de confirmação antes de enviar.
const confirmacao = document.getElementById('confirmacao');
if (confirmacao) {
  const sim = confirmacao.querySelector('[data-confirmacao-sim]');
  let pendente = null;

  document.addEventListener('submit', (evento) => {
    const formulario = evento.target;
    if (!formulario.dataset.confirmar) return;

    evento.preventDefault();
    pendente = formulario;
    confirmacao.querySelector('[data-confirmacao-texto]').textContent = formulario.dataset.confirmar;
    sim.textContent = formulario.dataset.confirmarAcao || 'Confirmar';
    confirmacao.showModal();
    confirmacao.querySelector('.modal-acoes [data-cancelar]').focus(); // Enter não confirma sem querer
  });

  sim.addEventListener('click', () => {
    confirmacao.close();
    // form.submit() envia direto, sem disparar de novo o evento "submit" acima.
    if (pendente) pendente.submit();
  });

  confirmacao.addEventListener('close', () => { pendente = null; });
}

// Botão "Copiar": copia o valor do campo vizinho (o link de acesso recém-gerado).
document.addEventListener('click', async (evento) => {
  const botao = evento.target.closest('[data-copiar]');
  if (!botao) return;

  const origem = botao.parentElement.querySelector('[data-copiar-origem]');
  origem.select();
  try {
    await navigator.clipboard.writeText(origem.value);
    botao.textContent = 'Copiado';
  } catch {
    botao.textContent = 'Selecione e copie'; // sem permissão de área de transferência: o texto já está selecionado
  }
});

// "Nova tarefa" → Importar de e-mail: envia um .eml ao servidor, que pede à IA uma sugestão,
// e preenche o formulário com ela. A conversa sugerida fica num campo oculto e só é
// gravada quando a pessoa salva a tarefa.
(() => {
  const modal = document.getElementById('modal');
  const form = modal.querySelector('.modal-dados');
  const painel = modal.querySelector('.importar');
  const arquivo = painel.querySelector('[data-importar-arquivo]');
  const botao = painel.querySelector('[data-importar]');
  const estado = painel.querySelector('.importar-estado');
  const oculto = form.elements.mensagens_importadas;
  const previa = modal.querySelector('.importadas');
  const lista = previa.querySelector('.mensagens');
  const tituloPrevia = previa.querySelector('[data-importadas-titulo]');
  const token = document.querySelector('meta[name="csrf-token"]').content;

  function avisar(texto, erro = false) {
    estado.textContent = texto || '';
    estado.hidden = !texto;
    estado.classList.toggle('erro', erro);
  }

  function nomeDaPessoa(id) {
    const opcao = [...form.elements.responsavel_id.options].find((o) => o.value === String(id));
    return opcao ? opcao.textContent : null;
  }

  // "2026-11-12T09:30" → "12/11/2026 09:30"
  function dataLegivel(iso) {
    const partes = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}:\d{2})/.exec(iso || '');
    return partes ? `${partes[3]}/${partes[2]}/${partes[1]} ${partes[4]}` : null;
  }

  function lerOculto() {
    try {
      const valor = JSON.parse(oculto.value || '[]');
      return Array.isArray(valor) ? valor : [];
    } catch {
      return [];
    }
  }

  function desenharPrevia() {
    const mensagens = lerOculto();
    previa.hidden = mensagens.length === 0;
    modal.classList.toggle('com-importadas', mensagens.length > 0);
    tituloPrevia.textContent = `Conversa importada (${mensagens.length}) · entra no chat ao salvar`;

    lista.replaceChildren(...mensagens.map((mensagem) => {
      const li = document.createElement('li');
      li.className = 'mensagem';
      const meta = document.createElement('span');
      meta.className = 'meta';
      const autor = (mensagem.autor_id && nomeDaPessoa(mensagem.autor_id)) || mensagem.autor_nome || 'Autor desconhecido';
      meta.textContent = [autor, dataLegivel(mensagem.quando)].filter(Boolean).join(' · ');
      li.append(meta, mensagem.texto);
      return li;
    }));
  }

  modal.addEventListener('modal:aberto', (evento) => {
    const { id, comErros } = evento.detail;
    painel.hidden = !!id; // importar só existe na criação
    arquivo.value = '';
    avisar(null);
    // Campo oculto não é limpo pelo form.reset(); só mantém o valor na reabertura por erro de validação.
    if (id || !comErros) oculto.value = '';
    desenharPrevia();
  });

  previa.querySelector('[data-descartar]').addEventListener('click', () => {
    oculto.value = '';
    desenharPrevia();
  });

  botao.addEventListener('click', async () => {
    if (!arquivo.files.length) {
      avisar('Escolha um arquivo .eml primeiro.', true);
      return;
    }

    const nome = arquivo.files[0].name;
    const corpo = new FormData();
    corpo.append('arquivo', arquivo.files[0]);

    botao.disabled = true;
    avisar('Lendo o e-mail… isso pode levar alguns segundos.');
    try {
      const resposta = await fetch(`${modal.dataset.url}/importar`, {
        method: 'POST',
        headers: { Accept: 'application/json', 'X-CSRF-TOKEN': token },
        body: corpo,
      });
      const dados = await resposta.json().catch(() => ({}));
      if (!resposta.ok) {
        const primeiro = dados.errors ? Object.values(dados.errors)[0][0] : null;
        throw new Error(primeiro || dados.message || 'Não foi possível importar o e-mail.');
      }

      form.elements.titulo.value = dados.titulo || '';
      form.elements.status.value = dados.status || 'Aberta';
      form.elements.responsavel_id.value = dados.responsavel_id ?? '';
      oculto.value = dados.mensagens.length ? JSON.stringify(dados.mensagens) : '';
      desenharPrevia();
      avisar(`Preenchido a partir de ${nome}. Revise antes de salvar.`);
      form.elements.titulo.focus();
    } catch (falha) {
      avisar(falha.message, true);
    } finally {
      botao.disabled = false;
    }
  });
})();

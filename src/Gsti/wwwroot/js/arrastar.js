// Arrastar e soltar genérico (Kanban, Eisenhower, Planner), com a folha "Mover para…" como alternativa
// por botão (teclado e toque: o arrastar do HTML5 não funciona no dedo).
//
// Marcação que este script entende:
//   Área   [data-soltar]  data-nome="Rótulo na folha"  id="…" (para os contadores)
//          data-campo="status" data-valor="Pausada"   → grava { status: "Pausada" }
//          data-campos='{"triagem":"Não urgente + Importante"}'   → campos fixos da área (JSON)
//          Os itens entram no [data-itens] da área ou, sem ele, na própria área.
//   Item   [data-arrastavel][data-url="/tarefas/12"] draggable="true"
//          data-campos='{"ocorrencia":"2026-11-20"}'  → campos do próprio item (JSON, opcional)
//   Botão  .mover dentro do item: abre <dialog id="mover"> com as áreas (a atual marcada).
//   Contadores [data-contador][data-de="<id da área>"]: recebem o número de itens da área.
//
// Ao soltar: PUT em data-url com o corpo JSON = data-campos da área ∪ data-campos do item ∪ { [data-campo]: data-valor }.
// O item muda de lugar antes da resposta; se ela não for 2xx, volta para onde estava e o "message" do JSON
// aparece num aviso. Deu certo: o corpo enviado e a resposta entram no data-editar do item, para o modal
// abrir com os valores novos, e os campos do item que vierem na resposta substituem os dele (no planner, a
// "ocorrencia" passa a ser o dia novo, para o próximo movimento partir dali).
(() => {
  const token = document.querySelector('meta[name="csrf-token"]').content;
  const ler = (json) => JSON.parse(json || '{}');

  const corpo = (zona, item) => ({
    ...ler(zona.dataset.campos),
    ...ler(item.dataset.campos),
    ...(zona.dataset.campo ? { [zona.dataset.campo]: zona.dataset.valor } : {}),
  });

  const lugarDosItens = (zona) => zona.querySelector('[data-itens]') ?? zona;

  function contar(zona) {
    if (!zona.id) return;
    const total = zona.querySelectorAll('[data-arrastavel]:not([hidden])').length;
    for (const contador of document.querySelectorAll(`[data-contador][data-de="${zona.id}"]`)) {
      contador.dataset.contador = total;
      contador.textContent = total;
    }
  }

  function avisar(texto) {
    document.querySelector('main > .aviso')?.remove();
    const aviso = document.createElement('p');
    aviso.className = 'aviso';
    aviso.setAttribute('role', 'alert');
    aviso.title = 'Clique para fechar';
    aviso.textContent = texto;
    document.querySelector('main').prepend(aviso);
  }

  // Itens com um PUT ainda a caminho: um segundo movimento do mesmo item espera a resposta do primeiro.
  const pendentes = new WeakSet();

  // "Avisar por e-mail" de um card que veio de e-mail: responde na conversa dele (POST /tarefas/{id}/envios).
  async function avisarPorEmail(item) {
    const corpo = new FormData();
    corpo.append('na_conversa', '1');
    try {
      const resposta = await fetch(`${item.dataset.url}/envios`, { method: 'POST', body: corpo, headers: { Accept: 'application/json', 'X-CSRF-TOKEN': token } });
      const json = await resposta.json().catch(() => ({}));
      avisar(resposta.ok ? json.mensagem : (json.message || 'Não foi possível avisar por e-mail.'));
    } catch {
      avisar('Sem conexão com o servidor: o e-mail não foi enviado.');
    }
  }

  // Depois de arrastar um card que veio de e-mail: o aviso oferece mandar a mudança na conversa dele.
  function oferecerAviso(item, zona) {
    avisar(`Movido para ${zona.dataset.nome}.`);
    const aviso = document.querySelector('main > .aviso');
    const botao = document.createElement('button');
    botao.type = 'button';
    botao.className = 'botao';
    botao.textContent = 'Avisar por e-mail';
    botao.addEventListener('click', (evento) => { evento.stopPropagation(); aviso.remove(); avisarPorEmail(item); });
    aviso.append(' ', botao);
  }

  // Devolve se moveu (o servidor aceitou).
  async function mover(item, zona) {
    const origem = item.closest('[data-soltar]');
    if (zona === origem || pendentes.has(item)) return false;
    pendentes.add(item);

    const lugarDeOrigem = item.parentElement;
    const depoisDe = item.nextElementSibling;
    const dados = corpo(zona, item);
    const lista = lugarDosItens(zona);
    lista.append(item);
    lista.scrollTop = lista.scrollHeight; // entra no fim: rola a coluna para o card ficar à vista
    contar(origem);
    contar(zona);

    try {
      const resposta = await fetch(item.dataset.url, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json', Accept: 'application/json', 'X-CSRF-TOKEN': token },
        body: JSON.stringify(dados),
      });
      // Sessão expirada: o fetch segue o redirecionamento e volta a página de entrada (200, HTML). Não é "salvo".
      if (resposta.redirected || !resposta.headers.get('content-type')?.includes('json')) {
        throw new Error(resposta.redirected ? 'Sua sessão expirou: nada mudou. Recarregue a página e entre de novo.' : 'Não foi possível mover.');
      }
      const { filtro, ...json } = await resposta.json().catch(() => ({}));
      if (!resposta.ok) throw new Error(json.message || 'Não foi possível mover.');

      for (const botao of item.querySelectorAll('[data-editar]')) {
        botao.dataset.editar = JSON.stringify({ ...ler(botao.dataset.editar), ...dados, ...json });
      }
      if (item.dataset.campos) {
        const campos = ler(item.dataset.campos);
        for (const chave of Object.keys(campos)) if (chave in json) campos[chave] = json[chave];
        item.dataset.campos = JSON.stringify(campos);
      }
      if (filtro) document.dispatchEvent(new CustomEvent('tarefa:movida', { detail: { id: json.id, valores: filtro } })); // listas.js
      return true;
    } catch (erro) {
      lugarDeOrigem.insertBefore(item, depoisDe);
      contar(origem);
      contar(zona);
      avisar(erro instanceof TypeError ? 'Sem conexão com o servidor: nada mudou.' : erro.message);
      return false;
    } finally {
      pendentes.delete(item);
    }
  }

  // ---------- Arrastar (mouse) ----------
  let arrastado = null;
  let alvo = null;
  const marcar = (zona) => {
    if (zona === alvo) return;
    alvo?.classList.remove('alvo');
    alvo = zona;
    alvo?.classList.add('alvo');
  };

  document.addEventListener('dragstart', (evento) => {
    const item = evento.target.closest?.('[data-arrastavel]');
    if (!item) return;
    arrastado = item;
    evento.dataTransfer.effectAllowed = 'move';
    evento.dataTransfer.setData('text/plain', item.dataset.url);
    // A imagem que acompanha o mouse é tirada ao fim deste evento: sai "levantada" (sombra, leve rotação).
    // No quadro seguinte, o card que ficou no lugar vira só a marca de origem.
    item.classList.add('levantado');
    requestAnimationFrame(() => { if (arrastado === item) item.classList.replace('levantado', 'arrastando'); });
  });

  document.addEventListener('dragend', () => {
    arrastado?.classList.remove('levantado', 'arrastando');
    arrastado = null;
    marcar(null);
  });

  document.addEventListener('dragover', (evento) => {
    if (!arrastado) return;
    const zona = evento.target.closest?.('[data-soltar]') ?? null;
    if (zona) {
      evento.preventDefault(); // aceita soltar aqui
      evento.dataTransfer.dropEffect = 'move';
    }
    marcar(zona);
  });

  document.addEventListener('drop', (evento) => {
    const zona = evento.target.closest?.('[data-soltar]');
    if (!arrastado || !zona) return;
    evento.preventDefault();
    const item = arrastado;
    marcar(null);
    mover(item, zona).then((moveu) => { if (moveu && item.hasAttribute('data-de-email')) oferecerAviso(item, zona); });
  });

  // ---------- "Mover para…" ----------
  const folha = document.getElementById('mover');
  if (!folha) return;
  const opcoes = folha.querySelector('[data-mover-opcoes]');
  const campoEmail = folha.querySelector('[data-mover-email]');
  const avisarEmail = folha.querySelector('[data-avisar-email]');
  let botaoQueAbriu = null;

  document.addEventListener('click', (evento) => {
    const botao = evento.target.closest('.mover');
    const item = botao?.closest('[data-arrastavel]');
    if (!item) return;

    botaoQueAbriu = botao;
    campoEmail.hidden = !item.hasAttribute('data-de-email');
    avisarEmail.checked = false;
    const atual = item.closest('[data-soltar]');
    opcoes.replaceChildren(...[...document.querySelectorAll('[data-soltar]')].map((zona) => {
      const opcao = document.createElement('button');
      opcao.type = 'button';
      opcao.className = 'folha-opcao';
      opcao.textContent = zona.dataset.nome;
      if (zona === atual) opcao.setAttribute('aria-current', 'true');
      opcao.addEventListener('click', async () => {
        const comEmail = !campoEmail.hidden && avisarEmail.checked;
        folha.close();
        if (await mover(item, zona) && comEmail) avisarPorEmail(item);
      });
      const li = document.createElement('li');
      li.append(opcao);
      return li;
    }));

    // Aberta pelo teclado (detail 0): sem animação.
    folha.classList.toggle('sem-animacao', evento.detail === 0);
    folha.showModal();
    (opcoes.querySelector('[aria-current]') ?? opcoes.querySelector('button'))?.focus();
  });

  // Clicar no véu fecha; ao fechar, o foco volta ao botão que abriu.
  folha.addEventListener('click', (evento) => { if (evento.target === folha) folha.close(); });
  folha.addEventListener('close', () => botaoQueAbriu?.focus());
})();

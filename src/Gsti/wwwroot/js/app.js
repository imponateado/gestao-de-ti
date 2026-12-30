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

  // Setas do modal (só o da tarefa tem): o registro antes ou depois do aberto, entre os que a tela mostra agora.
  // A lista é a própria página, já com o filtro e a ordem escolhidos (listas.js).
  const setas = modal.querySelectorAll('[data-vizinho]');
  const vizinho = (seta) => {
    const registros = [...document.querySelectorAll('main [data-editar]')]
      .filter((botao) => !botao.closest('[hidden]'))
      .map((botao) => JSON.parse(botao.dataset.editar));
    const atual = registros.findIndex((registro) => String(registro.id) === form.elements._id.value);
    return atual < 0 ? undefined : registros[atual + Number(seta.dataset.vizinho)];
  };

  // "Copiar link": o endereço que abre este registro (?editar=12; na tarefa, ?tarefa=12). É parâmetro, e não "#",
  // porque só ele chega ao servidor e sobrevive ao login. Só aparece ao editar.
  const parametro = modal.dataset.parametro || 'editar';
  const copiarLink = document.createElement('button');
  copiarLink.type = 'button';
  copiarLink.className = 'modal-x';
  copiarLink.dataset.copiarLink = '';
  copiarLink.title = 'Copiar link';
  copiarLink.setAttribute('aria-label', 'Copiar link');
  copiarLink.innerHTML = '<svg class="icone" aria-hidden="true"><use href="#i-link"/></svg>';
  modal.prepend(copiarLink);
  copiarLink.addEventListener('click', async () => {
    const link = new URL(modal.dataset.link || location.href, location.href);
    link.hash = '';
    link.searchParams.set(parametro, form.elements._id.value);
    // Planner: o bloco só está na tela na semana dele.
    if (form.elements._semana) link.searchParams.set('semana', form.elements._semana.value);
    try {
      await navigator.clipboard.writeText(link.href);
    } catch {
      prompt('Copie o link:', link.href); // http:// fora do localhost: o navegador não deixa copiar sozinho
      return;
    }
    modal.querySelector('.aviso')?.remove();
    const aviso = document.createElement('p');
    aviso.className = 'aviso';
    aviso.setAttribute('role', 'status');
    aviso.textContent = 'Link copiado.';
    modal.append(aviso);
  });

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
      if (campo?.type === 'checkbox') campo.checked = valor === true || valor === 1 || valor === '1';
      else if (campo && !nome.startsWith('_')) campo.value = valor ?? '';
    }

    form.elements._id.value = id || '';
    form.elements._method.value = id ? 'PUT' : 'POST';
    form.action = id ? `${modal.dataset.url}/${id}` : modal.dataset.url;
    // O "#" só aparece ao editar: um registro novo ainda não tem número.
    const numero = form.elements.numero;
    if (numero) {
      numero.closest('label').hidden = !id;
      numero.value = id ? String(id).padStart(4, '0') : '';
    }
    modal.querySelector('h2').textContent = titulo || (id ? modal.dataset.tituloEditar : modal.dataset.tituloNovo);
    if (erros) erros.hidden = !manterErros;

    // Blocos que somem quando outro campo está preenchido (ex.: "Administrador" numa solicitação).
    for (const bloco of form.querySelectorAll('[data-so-sem]')) {
      bloco.hidden = !!form.elements[bloco.dataset.soSem]?.value;
    }

    copiarLink.hidden = !id;
    for (const seta of setas) seta.disabled = !vizinho(seta);
    if (!modal.open) modal.showModal(); // pelas setas, ele já está aberto
    form.querySelector('.campos input:not(:disabled), .campos select').focus();

    // Telas com algo a mais no modal (as abas e a conversa da tarefa) reagem a este evento.
    modal.dispatchEvent(new CustomEvent('modal:aberto', { detail: { id: id || null, registro, comErros: manterErros } }));
    // Depois de um erro do servidor nada foi salvo ainda: fechar sempre pergunta.
    aoAbrir = manterErros ? null : retrato();
  }

  // Os campos de todos os formulários do modal (dados e conversa), para saber se algo mudou desde a abertura.
  const retrato = () => [...modal.querySelectorAll('form')]
    .map((f) => [...new FormData(f)].map(([nome, valor]) => `${nome}=${typeof valor === 'string' ? valor : valor.name}`).join('&'))
    .join('|');
  let aoAbrir = null;

  const confirmarDescarte = (depois) => pedirConfirmacao('Descartar o que você alterou e ainda não salvou?', 'Descartar', depois);

  // Esc ou "Cancelar"/✕ com algo não salvo: pergunta antes de descartar.
  modal.addEventListener('cancel', (evento) => {
    if (retrato() === aoAbrir) return;
    evento.preventDefault();
    confirmarDescarte(() => modal.close());
  });

  for (const seta of setas) {
    seta.addEventListener('click', () => {
      const ir = () => {
        const registro = vizinho(seta);
        abrirModal(registro, registro.id);
        seta.focus(); // para seguir passando pelo teclado
      };
      if (retrato() === aoAbrir) ir(); else confirmarDescarte(ir);
    });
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

  // Link para um registro ("Copiar link", ou #editar-12 das Notificações, de criar um registro e de salvar a tarefa): abre o modal dele, se ele está na tela.
  const endereco = new URL(location.href);
  const alvo = endereco.hash.match(/^#editar-(\d+)$/)?.[1] ?? endereco.searchParams.get(parametro);
  if (alvo && !modal.open && registroDaLinha(alvo).id) {
    abrirModal(registroDaLinha(alvo), alvo);
    const aviso = document.querySelector('main > .aviso');
    if (aviso) modal.append(aviso); // fora do modal ele ficaria atrás do fundo escuro
  }
  // O link já cumpriu o papel: sem isto, recarregar ou salvar outra coisa abriria o mesmo registro de novo.
  if (alvo) {
    endereco.hash = '';
    endereco.searchParams.delete(parametro);
    history.replaceState(history.state, '', endereco);
    for (const campo of modal.querySelectorAll('[name="_voltar"]')) campo.value = endereco.pathname + endereco.search;
  }
}

// Qualquer botão com data-cancelar (o X e os "Cancelar"/"Fechar") fecha o dialog em que está, passando pelo
// mesmo evento "cancel" do Esc: quem tem algo não salvo (o #modal) pode segurar o fechamento e perguntar.
document.addEventListener('click', (evento) => {
  const dialogo = evento.target.closest('[data-cancelar]')?.closest('dialog');
  if (dialogo?.dispatchEvent(new Event('cancel', { cancelable: true }))) dialogo.close();
});

// Confirmação compartilhada (<dialog id="confirmacao">): aoConfirmar só roda se a pessoa confirmar.
const confirmacao = document.getElementById('confirmacao');
let aoConfirmar = null;

function pedirConfirmacao(texto, acao, depois) {
  aoConfirmar = depois;
  confirmacao.querySelector('[data-confirmacao-texto]').textContent = texto;
  confirmacao.querySelector('[data-confirmacao-sim]').textContent = acao;
  confirmacao.showModal();
  confirmacao.querySelector('.modal-acoes [data-cancelar]').focus(); // Enter não confirma sem querer
}

if (confirmacao) {
  // Formulários com data-confirmar (excluir, recusar) perguntam antes de enviar.
  document.addEventListener('submit', (evento) => {
    const formulario = evento.target;
    if (!formulario.dataset.confirmar) return;

    evento.preventDefault();
    // form.submit() envia direto, sem disparar de novo o evento "submit".
    pedirConfirmacao(formulario.dataset.confirmar, formulario.dataset.confirmarAcao || 'Confirmar', () => formulario.submit());
  });

  confirmacao.querySelector('[data-confirmacao-sim]').addEventListener('click', () => {
    const depois = aoConfirmar;
    confirmacao.close();
    depois?.();
  });

  confirmacao.addEventListener('close', () => { aoConfirmar = null; });
}

for (const lista of new Set([...document.querySelectorAll('[data-selecionar]')].map((caixa) => caixa.closest('table, ul')))) {
  const caixas = [...lista.querySelectorAll('[data-selecionar]')];
  const visiveis = () => caixas.filter((caixa) => !caixa.closest('[hidden]'));
  const marcadas = () => visiveis().filter((caixa) => caixa.checked);
  const modelo = caixas[0].form;
  const acao = modelo.dataset.confirmarAcao;
  const feito = { Excluir: 'excluído', Recusar: 'recusado' }[acao] ?? 'concluído';

  const barra = document.createElement('div');
  barra.className = 'barra selecao';
  barra.innerHTML = '<span aria-live="polite"></span><button class="botao" type="button"></button>';
  const [contagem, botao] = barra.children;
  botao.innerHTML = modelo.querySelector('[type="submit"]').innerHTML; // o mesmo ícone do botão da linha
  botao.append(`${acao} selecionados`);
  (lista.closest('.rolagem') ?? lista).before(barra);

  const todos = lista.tHead ? document.createElement('input') : null;
  if (todos) {
    todos.type = 'checkbox';
    todos.title = 'Selecionar todos';
    todos.setAttribute('aria-label', 'Selecionar todos');
    lista.tHead.rows[0].cells[caixas[0].closest('td').cellIndex].append(todos);
  }

  const atualizar = () => {
    const n = marcadas().length;
    barra.hidden = n === 0;
    contagem.textContent = n === 1 ? '1 selecionado' : `${n} selecionados`;
    if (todos) {
      todos.checked = n > 0 && n === visiveis().length;
      todos.indeterminate = n > 0 && !todos.checked;
    }
  };
  todos?.addEventListener('change', () => {
    for (const caixa of visiveis()) caixa.checked = todos.checked;
    atualizar();
  });
  lista.addEventListener('change', (evento) => { if (evento.target.matches('[data-selecionar]')) atualizar(); });
  atualizar(); // o navegador pode ter restaurado caixas marcadas ao recarregar

  botao.addEventListener('click', () => {
    const escolhidas = marcadas();
    if (!escolhidas.length) return;
    const texto = escolhidas.length === 1 ? escolhidas[0].form.dataset.confirmar
      : `${acao} ${escolhidas.length} itens: ${escolhidas.map((caixa) => caixa.value).join(', ')}? ${modelo.dataset.confirmarLote ?? ''}`.trim();
    pedirConfirmacao(texto, acao, async () => {
      botao.disabled = true;
      let feitos = 0;
      for (const caixa of escolhidas) {
        try {
          if ((await fetch(caixa.form.action, { method: 'POST', body: new FormData(caixa.form) })).ok) feitos++;
        } catch { /* sem conexão: conta como não feito */ }
      }
      const falhas = escolhidas.length - feitos;
      const itens = feitos === 1 ? `1 item ${feito}` : `${feitos} itens ${feito}s`;
      const aviso = falhas ? `${itens}; ${falhas} não ${falhas === 1 ? `pôde ser ${feito}` : `puderam ser ${feito}s`}.` : `${itens}.`;
      try { sessionStorage.setItem('gsti-aviso', aviso); } catch { /* sem armazenamento: recarrega sem o aviso */ }
      location.reload();
    });
  });
}

try {
  const aviso = sessionStorage.getItem('gsti-aviso');
  if (aviso) {
    sessionStorage.removeItem('gsti-aviso');
    const toast = Object.assign(document.createElement('p'), { className: 'aviso', textContent: aviso, title: 'Clique para fechar' });
    toast.setAttribute('role', 'status');
    document.querySelector('main')?.prepend(toast);
  }
} catch { /* sem armazenamento */ }

// Aviso no alto da tela (toast): some sozinho pelo CSS; clicar fecha na hora.
document.addEventListener('click', (evento) => evento.target.closest('.aviso')?.remove());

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

// Fotos de perfil com a classe "ampliavel" (aba Pessoas): passar o mouse ou clicar mostra a foto maior.
// A cópia grande fica solta na tela (position: fixed), para não ser cortada pela tabela.
let fotoGrande = null;
let fotoFixada = null; // foto aberta por clique: fica até clicar de novo ou fora

function mostrarFotoGrande(avatar) {
  if (!fotoGrande) {
    fotoGrande = document.createElement('span');
    fotoGrande.className = 'avatar avatar-grande';
    fotoGrande.setAttribute('aria-hidden', 'true');
    document.body.append(fotoGrande);
  }
  const lugar = avatar.getBoundingClientRect();
  const tamanho = 160;
  fotoGrande.style.setProperty('--avatar', avatar.style.getPropertyValue('--avatar'));
  // Ao lado da foto pequena, sem sair da tela.
  fotoGrande.style.left = `${Math.min(lugar.right + 8, window.innerWidth - tamanho - 8)}px`;
  fotoGrande.style.top = `${Math.max(8, Math.min(lugar.top + lugar.height / 2 - tamanho / 2, window.innerHeight - tamanho - 8))}px`;
  fotoGrande.hidden = false;
}

function esconderFotoGrande() {
  if (fotoGrande) fotoGrande.hidden = true;
}

document.addEventListener('mouseover', (evento) => {
  const avatar = evento.target.closest?.('.avatar.ampliavel');
  if (avatar) mostrarFotoGrande(avatar);
});
document.addEventListener('mouseout', (evento) => {
  if (evento.target.closest?.('.avatar.ampliavel')) {
    if (fotoFixada) mostrarFotoGrande(fotoFixada); else esconderFotoGrande();
  }
});
document.addEventListener('click', (evento) => {
  const avatar = evento.target.closest('.avatar.ampliavel');
  fotoFixada = avatar && avatar !== fotoFixada ? avatar : null;
  if (fotoFixada) mostrarFotoGrande(fotoFixada); else if (!avatar) esconderFotoGrande();
});
window.addEventListener('scroll', () => { fotoFixada = null; esconderFotoGrande(); }, true);

// ---------- Telefone ----------
const telaEstreita = window.matchMedia('(max-width: 720px)');

// Com as tabelas em cartões, tocar em qualquer parte do cartão abre o registro (o mesmo que "Interagir"/"Editar").
document.addEventListener('click', (evento) => {
  if (!telaEstreita.matches || evento.target.closest('button, a, input, select, form, summary, .avatar.ampliavel')) return;
  evento.target.closest('main tbody tr')?.querySelector('[data-editar]')?.click();
});

// As abas rolam para o lado: a da tela atual já aparece no meio.
for (const atual of document.querySelectorAll('nav [aria-current="page"]')) {
  const barra = atual.closest('nav');
  barra.scrollLeft = atual.offsetLeft - (barra.clientWidth - atual.offsetWidth) / 2;
}

// Altura realmente visível (desconta o teclado virtual): os modais em tela cheia a usam,
// para o campo de mensagem ficar sempre acima do teclado.
if (window.visualViewport) {
  const medir = () => document.documentElement.style.setProperty('--altura-visivel', `${window.visualViewport.height}px`);
  window.visualViewport.addEventListener('resize', medir);
  medir();
}

// ---------- Campos de data (dia/mês/ano) ----------
// O campo é de texto, para a data aparecer sempre como dd/mm/aaaa; o calendário nativo do
// navegador fica escondido ao lado e só é aberto pelo botão.
document.addEventListener('input', (evento) => {
  const campo = evento.target.closest?.('[data-data]');
  if (!campo) return;
  // Só os números contam: as barras entram sozinhas enquanto a pessoa digita.
  const n = campo.value.replace(/\D/g, '').slice(0, 8);
  campo.value = [n.slice(0, 2), n.slice(2, 4), n.slice(4)].filter(Boolean).join('/');
});

document.addEventListener('click', (evento) => {
  const botao = evento.target.closest('[data-data-abrir]');
  if (!botao) return;
  const grupo = botao.closest('.campo-data');
  const calendario = grupo.querySelector('[data-data-calendario]');
  const partes = grupo.querySelector('[data-data]').value.match(/^(\d{2})\/(\d{2})\/(\d{4})$/);
  calendario.value = partes ? `${partes[3]}-${partes[2]}-${partes[1]}` : '';
  try { calendario.showPicker(); } catch { calendario.focus(); }
});

document.addEventListener('change', (evento) => {
  const calendario = evento.target.closest?.('[data-data-calendario]');
  if (!calendario) return;
  const campo = calendario.closest('.campo-data').querySelector('[data-data]');
  campo.value = calendario.value ? calendario.value.split('-').reverse().join('/') : '';
});

// ---------- Cor das anotações ----------
// "Outro…" no modal já abre a paleta. Só pelo mouse ou toque (clique no rótulo): as setas do teclado clicam no próprio rádio.
document.addEventListener('click', (evento) => {
  const radio = evento.target.closest('.segmento')?.querySelector('input[name="cor"][value="outro"]');
  if (!radio || evento.target === radio) return;
  radio.checked = true; // o campo de cor só aparece com "Outro" marcado
  const cor = radio.form.elements.cor_rgb;
  try { cor.showPicker(); } catch { cor.focus(); }
});

// Paleta do card: escolher a cor livre já salva.
document.addEventListener('change', (evento) => {
  if (evento.target.matches('[data-cor-direta]')) evento.target.form.requestSubmit(evento.target.form.querySelector('[value="outro"]'));
});

// Endereços http(s) num texto livre (chat, prévia de e-mail) viram links; o resto passa por `resto`
// (ex.: as menções #0012 do chat) ou fica texto puro. Só textContent: o texto vem de fora.
function comLinks(texto, resto = (pedaco) => pedaco) {
  const pedacos = document.createDocumentFragment();
  let ultimo = 0;
  // A pontuação no fim ("veja https://x.com.") fica fora do link.
  for (const achado of texto.matchAll(/\bhttps?:\/\/[^\s<>"]*[^\s<>".,;:!?'")\]]/g)) {
    pedacos.append(resto(texto.slice(ultimo, achado.index)));
    const link = document.createElement('a');
    link.href = achado[0];
    link.textContent = achado[0];
    link.target = '_blank';
    link.rel = 'noopener noreferrer';
    pedacos.append(link);
    ultimo = achado.index + achado[0].length;
  }
  pedacos.append(resto(texto.slice(ultimo)));
  return pedacos;
}

// Botão dia/noite: troca data-tema no <html> na hora; logado grava no servidor (PUT), visitante no localStorage.
document.addEventListener('click', async (evento) => {
  const botao = evento.target.closest?.('[data-tema-botao]');
  if (!botao) return;
  const raiz = document.documentElement;
  const atual = raiz.dataset.tema || (matchMedia('(prefers-color-scheme: dark)').matches ? 'escuro' : 'claro');
  const novo = atual === 'escuro' ? 'claro' : 'escuro';
  raiz.dataset.tema = novo;
  const texto = novo === 'escuro' ? 'Mudar para o tema claro' : 'Mudar para o tema escuro';
  botao.title = texto;
  botao.setAttribute('aria-label', texto);

  if (botao.dataset.logado !== '1') {
    try { localStorage.setItem('gsti-tema', novo); } catch { /* sem armazenamento: vale só nesta página */ }
    return;
  }
  const token = document.querySelector('meta[name="csrf-token"]')?.content;
  try {
    await fetch('/configuracoes/aparencia', {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json', Accept: 'application/json', 'X-CSRF-TOKEN': token ?? '' },
      body: JSON.stringify({ tema: novo, _token: token }),
    });
  } catch { /* offline: a troca vale até recarregar */ }
});

// No servidor o rótulo parte do tema salvo; sem tema salvo, só aqui se sabe o do sistema.
document.querySelectorAll('[data-tema-botao]').forEach((botao) => {
  if (document.documentElement.dataset.tema) return;
  const texto = matchMedia('(prefers-color-scheme: dark)').matches ? 'Mudar para o tema claro' : 'Mudar para o tema escuro';
  botao.title = texto;
  botao.setAttribute('aria-label', texto);
});

// Status do item da Sprint semanal: escolher com o mouse ou o dedo já salva; pelo teclado (setas num seletor fechado
// disparam "change" a cada passo) aparece o botão Salvar, para não recarregar a página a cada tecla (WCAG 3.2.2).
// "Outro…" (valor vazio) abre o campo de escrever.
document.addEventListener('pointerdown', (evento) => {
  const status = evento.target.closest('select[data-status]');
  if (status) status.dataset.ponteiro = '1';
});
document.addEventListener('change', (evento) => {
  const status = evento.target.closest('select[data-status]');
  if (!status) return;
  const outro = status.form.elements.situacao_outro;
  const salvar = status.form.querySelector('[data-status-salvar]');
  outro.hidden = status.value !== '';
  if (!status.value) { outro.focus(); return; }
  if (status.dataset.ponteiro) status.form.requestSubmit();
  else salvar.hidden = false;
});

// "Enviar por e-mail" do card: abre a janela com a tarefa e envia em segundo plano (JSON), mostrando o resultado nela.
(() => {
  const janela = document.getElementById('enviar-email');
  if (!janela) return;
  const form = janela.querySelector('[data-enviar-email-form]');
  const [qual, erro, ok] = ['tarefa', 'erro', 'ok'].map((n) => janela.querySelector(`[data-enviar-email-${n}]`));
  const enviar = form.querySelector('[type="submit"]');

  document.addEventListener('click', (evento) => {
    const botao = evento.target.closest('[data-enviar-email]');
    if (!botao) return;
    form.action = `/tarefas/${botao.dataset.enviarEmail}/envios`;
    qual.textContent = botao.dataset.titulo;
    erro.hidden = ok.hidden = true;
    enviar.disabled = false;
    janela.showModal();
    form.elements.para.focus();
  });

  form.addEventListener('submit', async (evento) => {
    evento.preventDefault();
    enviar.disabled = true;
    erro.hidden = ok.hidden = true;
    try {
      const resposta = await fetch(form.action, { method: 'POST', body: new FormData(form), headers: { Accept: 'application/json' } });
      const dados = await resposta.json().catch(() => ({}));
      if (resposta.ok) {
        ok.textContent = dados.mensagem;
        ok.hidden = false;
        form.reset();
        return;
      }
      erro.textContent = Object.values(dados.errors ?? {}).flat()[0] ?? 'Não foi possível enviar. Tente de novo.';
    } catch {
      erro.textContent = 'Sem conexão com o servidor. Tente de novo.';
    }
    erro.hidden = false;
    enviar.disabled = false;
  });
})();

// Barra de formatação (@Ferramentas no Razor): age no campo logo depois dela. Com um trecho selecionado, envolve o
// trecho na marcação do formato; sem seleção, insere um exemplo já selecionado, para digitar por cima.
document.querySelectorAll('[data-ferramentas]').forEach((ferramentas) => {
  const campo = ferramentas.nextElementSibling;
  const envolver = (antes, depois) => (trecho) => antes + trecho + depois;
  const porLinha = (prefixo) => (trecho) => trecho.split('\n').map((linha, i) => prefixo(i) + linha).join('\n');
  const emLista = (tag) => (trecho) => `<${tag}>\n${trecho.split('\n').map((linha) => `<li>${linha}</li>`).join('\n')}\n</${tag}>`;
  const marcas = {
    markdown: {
      titulo: porLinha(() => '## '), negrito: envolver('**', '**'), italico: envolver('_', '_'), riscado: envolver('~~', '~~'),
      codigo: envolver('`', '`'), link: envolver('[', '](https://)'), lista: porLinha(() => '- '),
      numerada: porLinha((i) => `${i + 1}. `), citacao: porLinha(() => '> '),
    },
    html: {
      titulo: envolver('<h2>', '</h2>'), negrito: envolver('<strong>', '</strong>'), italico: envolver('<em>', '</em>'),
      riscado: envolver('<s>', '</s>'), codigo: envolver('<code>', '</code>'), link: envolver('<a href="https://">', '</a>'),
      lista: emLista('ul'), numerada: emLista('ol'), citacao: envolver('<blockquote>', '</blockquote>'),
    },
  }[ferramentas.dataset.ferramentas];
  const exemplos = {
    titulo: 'Título', negrito: 'negrito', italico: 'itálico', riscado: 'riscado', codigo: 'código',
    link: 'texto do link', lista: 'item', numerada: 'item', citacao: 'citação',
  };
  // Estas começam uma linha: no meio de uma, vão para a linha de baixo.
  const deLinha = ['titulo', 'lista', 'numerada', 'citacao'];

  // mousedown sem efeito: o clique no botão não tira o foco (nem a seleção) do campo.
  ferramentas.addEventListener('mousedown', (evento) => evento.preventDefault());
  ferramentas.addEventListener('click', (evento) => {
    const nome = evento.target.closest('[data-ferramenta]')?.dataset.ferramenta;
    if (!marcas?.[nome]) return;
    const { selectionStart: inicio, selectionEnd: fim } = campo;
    const exemplo = inicio === fim ? exemplos[nome] : null;
    const quebra = deLinha.includes(nome) && inicio > 0 && campo.value[inicio - 1] !== '\n' ? '\n' : '';
    const novo = quebra + marcas[nome](exemplo ?? campo.value.slice(inicio, fim));
    campo.focus();
    // execCommand entra no desfazer (Ctrl+Z) do campo; setRangeText é a saída onde ele não existe.
    if (!document.execCommand('insertText', false, novo)) campo.setRangeText(novo, inicio, fim, 'end');
    if (exemplo) {
      const posicao = inicio + novo.lastIndexOf(exemplo);
      campo.setSelectionRange(posicao, posicao + exemplo.length);
    }
  });
});

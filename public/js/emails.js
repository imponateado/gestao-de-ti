// Aba E-mails → "Revisar": mostra no modal de onde veio o e-mail e a conversa que entra na
// tarefa ao aprovar. Os campos do formulário (título, status...) são preenchidos pelo app.js.
(() => {
  const modal = document.getElementById('modal');
  if (!modal) return;

  const nota = modal.querySelector('[data-email-nota]');
  const cabecalho = modal.querySelector('[data-email-cabecalho]');
  const lista = modal.querySelector('.previa .mensagens');

  modal.addEventListener('modal:aberto', (evento) => {
    const { email = {}, mensagens = [] } = evento.detail.registro;

    nota.textContent = email.nota || '';
    nota.hidden = !email.nota;

    const origem = [
      email.de,
      email.recebido,
      email.anexos?.length ? `anexos (não entram na tarefa): ${email.anexos.join(', ')}` : null,
    ].filter(Boolean);
    cabecalho.textContent = [`Conversa que entra na tarefa (${mensagens.length})`, ...origem].join(' · ');

    lista.replaceChildren(...mensagens.map((mensagem) => {
      const li = document.createElement('li');
      li.className = 'mensagem';
      const meta = document.createElement('span');
      meta.className = 'meta';
      meta.textContent = [mensagem.autor, mensagem.quando].filter(Boolean).join(' · ');
      li.append(meta, mensagem.texto);
      return li;
    }));
  });
})();

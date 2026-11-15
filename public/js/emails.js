// Aba E-mails → "Revisar": mostra no modal o e-mail que entra na conversa da tarefa ao aprovar.
// Os campos do formulário (título, status...) são preenchidos pelo app.js.
(() => {
  const modal = document.getElementById('modal');
  if (!modal) return;

  const cabecalho = modal.querySelector('[data-email-cabecalho]');
  const lista = modal.querySelector('.previa .mensagens');

  modal.addEventListener('modal:aberto', (evento) => {
    const email = evento.detail.registro.email || {};

    cabecalho.textContent = [
      'Entra na conversa da tarefa',
      email.anexos?.length ? `anexos (não entram na tarefa): ${email.anexos.join(', ')}` : null,
    ].filter(Boolean).join(' · ');

    const li = document.createElement('li');
    li.className = 'mensagem';
    const meta = document.createElement('span');
    meta.className = 'meta';
    meta.textContent = [email.autor, email.recebido].filter(Boolean).join(' · ');
    li.append(meta, email.texto || '');
    lista.replaceChildren(li);
  });
})();

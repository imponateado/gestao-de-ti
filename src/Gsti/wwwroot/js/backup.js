// Configurações → Backup: envia o arquivo como corpo do pedido (ver BackupController.Importar).
(() => {
  const form = document.querySelector('[data-importar-backup]');
  const botao = form.querySelector('[type="submit"]');
  const erro = form.querySelector('[role="alert"]');

  form.addEventListener('submit', (evento) => {
    evento.preventDefault();
    const arquivo = form.elements.arquivo.files[0];
    pedirConfirmacao(`Trocar todos os dados do sistema pelos de «${arquivo.name}»?`, 'Importar', async () => {
      erro.hidden = true;
      botao.disabled = true;
      botao.textContent = 'Importando…';
      try {
        const resposta = await fetch('/configuracoes/backup', {
          method: 'PUT',
          body: arquivo,
          headers: { 'Content-Type': 'application/zstd', Accept: 'application/json', 'X-CSRF-TOKEN': document.querySelector('meta[name="csrf-token"]').content },
        });
        if (resposta.ok) { location.reload(); return; }
        const dados = await resposta.json().catch(() => ({}));
        erro.textContent = Object.values(dados.errors ?? {}).flat()[0] ?? 'Não foi possível importar. Os dados atuais continuam como estavam.';
      } catch {
        erro.textContent = 'A conexão caiu durante o envio. Recarregue a página antes de tentar de novo.';
      }
      erro.hidden = false;
      botao.disabled = false;
      botao.textContent = 'Importar backup';
    });
  });
})();

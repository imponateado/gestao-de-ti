// Passkeys (WebAuthn) sem biblioteca: conversa com as rotas do pacote laravel/passkeys.
// O servidor manda e recebe os campos binários em base64url; o navegador trabalha com bytes.
(() => {
  const token = document.querySelector('meta[name="csrf-token"]').content;
  const erro = document.querySelector('[data-passkey-erro]');

  function avisar(texto) {
    if (!erro) return;
    erro.textContent = texto || '';
    erro.hidden = !texto;
  }

  const paraBytes = (base64url) => {
    const base64 = base64url.replace(/-/g, '+').replace(/_/g, '/').padEnd(Math.ceil(base64url.length / 4) * 4, '=');
    return Uint8Array.from(atob(base64), (c) => c.charCodeAt(0));
  };
  const paraTexto = (buffer) => {
    if (!buffer) return null;
    let binario = '';
    for (const byte of new Uint8Array(buffer)) binario += String.fromCharCode(byte);
    return btoa(binario).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  };

  // Opções vindas do servidor → formato que navigator.credentials espera.
  function opcoesDeCriacao(opcoes) {
    return {
      ...opcoes,
      challenge: paraBytes(opcoes.challenge),
      user: { ...opcoes.user, id: paraBytes(opcoes.user.id) },
      excludeCredentials: (opcoes.excludeCredentials || []).map((c) => ({ ...c, id: paraBytes(c.id) })),
    };
  }
  function opcoesDeEntrada(opcoes) {
    return {
      ...opcoes,
      challenge: paraBytes(opcoes.challenge),
      allowCredentials: (opcoes.allowCredentials || []).map((c) => ({ ...c, id: paraBytes(c.id) })),
    };
  }

  // Credencial devolvida pelo navegador → JSON para o servidor.
  function credencialEmJson(credencial) {
    if (typeof credencial.toJSON === 'function') return credencial.toJSON();

    const r = credencial.response;
    const resposta = { clientDataJSON: paraTexto(r.clientDataJSON) };
    if (r.attestationObject) {
      resposta.attestationObject = paraTexto(r.attestationObject);
      resposta.transports = typeof r.getTransports === 'function' ? r.getTransports() : [];
    } else {
      resposta.authenticatorData = paraTexto(r.authenticatorData);
      resposta.signature = paraTexto(r.signature);
      resposta.userHandle = paraTexto(r.userHandle);
    }
    return {
      id: credencial.id,
      rawId: paraTexto(credencial.rawId),
      type: credencial.type,
      response: resposta,
      authenticatorAttachment: credencial.authenticatorAttachment ?? undefined,
      clientExtensionResults: credencial.getClientExtensionResults(),
    };
  }

  async function pedir(url, corpo = null) {
    const resposta = await fetch(url, {
      method: corpo ? 'POST' : 'GET',
      headers: { Accept: 'application/json', 'Content-Type': 'application/json', 'X-CSRF-TOKEN': token },
      body: corpo ? JSON.stringify(corpo) : undefined,
    });
    const dados = await resposta.json().catch(() => ({}));
    if (!resposta.ok) {
      const primeiro = dados.errors ? Object.values(dados.errors)[0][0] : null;
      throw new Error(primeiro || dados.message || `O servidor recusou o pedido (${resposta.status}).`);
    }
    return dados;
  }

  function mensagemDe(falha) {
    if (falha?.name === 'NotAllowedError') return 'A operação foi cancelada ou o tempo acabou.';
    if (falha?.name === 'InvalidStateError') return 'Este aparelho já tem uma passkey cadastrada para a sua conta.';
    if (falha?.name === 'SecurityError') return 'O navegador recusou: abra o sistema pelo endereço oficial (em desenvolvimento, http://localhost:8000).';
    return falha?.message || 'Não foi possível usar a passkey.';
  }

  async function executar(botao, acao) {
    if (!window.PublicKeyCredential || !navigator.credentials) {
      avisar('Este navegador não tem suporte a passkeys.');
      return;
    }
    botao.disabled = true;
    avisar(null);
    try {
      await acao();
    } catch (falha) {
      avisar(mensagemDe(falha));
    } finally {
      botao.disabled = false;
    }
  }

  // Tela de login: "Entrar com passkey"
  const entrar = document.querySelector('[data-passkey-entrar]');
  if (entrar) {
    entrar.addEventListener('click', () => executar(entrar, async () => {
      const { options } = await pedir(entrar.dataset.opcoes);
      const credencial = await navigator.credentials.get({ publicKey: opcoesDeEntrada(options) });
      const lembrar = document.querySelector('input[name="lembrar"]')?.checked ?? false;
      const { redirect } = await pedir(entrar.dataset.url, { credential: credencialEmJson(credencial), remember: lembrar });
      window.location.assign(redirect || '/');
    }));
  }

  // Cadastro de passkey: em Configurações → Passkeys e na tela do link de acesso
  const cadastro = document.querySelector('[data-passkey-cadastrar]');
  if (cadastro) {
    cadastro.addEventListener('submit', (evento) => {
      evento.preventDefault();
      const nome = cadastro.elements.nome.value.trim();
      if (!nome) return;

      executar(cadastro.querySelector('[type="submit"]:not([form])'), async () => {
        const { options } = await pedir(cadastro.dataset.opcoes);
        const credencial = await navigator.credentials.create({ publicKey: opcoesDeCriacao(options) });
        const { redirect } = await pedir(cadastro.dataset.url, { name: nome, credential: credencialEmJson(credencial) });
        // O link de acesso responde para onde ir; em Configurações basta recarregar a lista.
        if (redirect) window.location.assign(redirect);
        else window.location.reload();
      });
    });
  }
})();

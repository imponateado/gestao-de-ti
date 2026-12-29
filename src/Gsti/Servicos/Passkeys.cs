using System.Buffers.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Gsti.Dados;
using Gsti.Infra;
using Gsti.Modelos;

namespace Gsti.Servicos;

/// <summary>
/// Passkeys (WebAuthn), no lugar do pacote laravel/passkeys: o mesmo protocolo com o public/js/passkeys.js
/// e a mesma tabela, com a credencial no formato do web-auth/webauthn-lib (as passkeys já cadastradas
/// continuam valendo).
/// </summary>
public class Passkeys(IConfiguration config, Banco banco)
{
    private const string OpcoesDeCadastroNaSessao = "passkey.registration_options";
    private const string OpcoesDeEntradaNaSessao = "passkey.verification_options";

    private static readonly Lazy<Dictionary<string, string>> Autenticadores = new(() =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Dados", "aaguids.json")))!);

    /// <summary>O nome do aparelho/gerenciador da passkey (coluna Dispositivo), pelo AAGUID.</summary>
    public static string? Autenticador(Passkey passkey)
    {
        var aaguid = (JsonNode.Parse(passkey.Credential) as JsonObject)?["aaguid"]?.GetValue<string>();
        return aaguid is null || aaguid == Guid.Empty.ToString() ? null : Autenticadores.Value.GetValueOrDefault(aaguid);
    }

    /// <summary>
    /// Uma passkey pertence ao endereço em que foi cadastrada. O normal é o host do APP_URL; pelos endereços
    /// extras do .env (um túnel, por exemplo) vale o endereço por onde a requisição chegou (o middleware
    /// EnderecoDasPasskeys do Laravel). "*" vale por qualquer trecho.
    /// </summary>
    public (string Id, string Origem) EnderecoDasPasskeys(HttpContext contexto)
    {
        var appUrl = new Uri(config["APP_URL"] ?? "http://localhost:8000");
        var origem = contexto.EnderecoBase();
        foreach (var permitido in (config["PASSKEYS_ENDERECOS_EXTRAS"] ?? "").Split(',').Select(e => e.Trim().TrimEnd('/')).Where(e => e != ""))
        {
            if (Regex.IsMatch(origem, "^" + Regex.Escape(permitido).Replace(@"\*", ".*") + "$"))
            {
                return (contexto.Request.Host.Host, origem);
            }
        }

        return (appUrl.Host, appUrl.GetLeftPart(UriPartial.Authority));
    }

    private Fido2 Fido(HttpContext contexto)
    {
        var (id, origem) = EnderecoDasPasskeys(contexto);
        return new Fido2(new Fido2Configuration { RPID = id, RPName = id, Origins = new HashSet<string> { origem }, Timeout = 60000 });
    }

    /// <summary>Desafio para criar uma passkey, guardado na sessão até a resposta voltar.</summary>
    public JsonNode OpcoesDeCadastro(HttpContext contexto, Pessoa pessoa)
    {
        var opcoes = Fido(contexto).RequestNewCredential(new RequestNewCredentialParams
        {
            User = new Fido2User { Id = pessoa.PasskeyUserHandle(), Name = pessoa.Email, DisplayName = pessoa.Nome },
            ExcludeCredentials = banco.Passkeys.Where(p => p.UserId == pessoa.Id).ToList()
                .Select(p => new PublicKeyCredentialDescriptor(Base64Url.DecodeFromChars(p.CredentialId))).ToList(),
            // Qualquer autenticador; credencial "residente" para entrar sem digitar nada; biometria ou PIN obrigatórios.
            AuthenticatorSelection = new AuthenticatorSelection { ResidentKey = ResidentKeyRequirement.Required, UserVerification = UserVerificationRequirement.Required },
            AttestationPreference = AttestationConveyancePreference.None,
            PubKeyCredParams = [PubKeyCredParam.ES256, PubKeyCredParam.RS256],
        });
        contexto.Session.SetString(OpcoesDeCadastroNaSessao, opcoes.ToJson());
        return JsonNode.Parse(opcoes.ToJson())!;
    }

    public async Task<Passkey> Cadastrar(HttpContext contexto, Pessoa pessoa, string nome, JsonElement credencial)
    {
        var guardadas = contexto.Session.GetString(OpcoesDeCadastroNaSessao);
        contexto.Session.Remove(OpcoesDeCadastroNaSessao);
        if (guardadas is null)
        {
            throw ErroDeValidacao.Com("credential", "O cadastro da passkey expirou. Tente de novo.");
        }

        var resposta = Ler<AuthenticatorAttestationRawResponse>(credencial);
        RegisteredPublicKeyCredential registrada;
        try
        {
            registrada = await Fido(contexto).MakeNewCredentialAsync(new MakeNewCredentialParams
            {
                AttestationResponse = resposta,
                OriginalOptions = CredentialCreateOptions.FromJson(guardadas),
                IsCredentialIdUniqueToUserCallback = (argumentos, _) =>
                {
                    var id = Base64Url.EncodeToString(argumentos.CredentialId);
                    return Task.FromResult(!banco.Passkeys.Any(p => p.CredentialId == id));
                },
            });
        }
        catch (Fido2VerificationException)
        {
            throw ErroDeValidacao.Com("credential", "Não foi possível cadastrar esta passkey. Tente de novo.");
        }

        var passkey = new Passkey
        {
            UserId = pessoa.Id,
            Name = nome,
            CredentialId = Base64Url.EncodeToString(registrada.Id),
            Credential = new JsonObject
            {
                ["publicKeyCredentialId"] = Base64Url.EncodeToString(registrada.Id),
                ["type"] = "public-key",
                ["transports"] = new JsonArray((registrada.Transports ?? []).Select(t => (JsonNode?)JsonValue.Create(t.ToString().ToLowerInvariant())).ToArray()),
                ["attestationType"] = "none",
                ["trustPath"] = new JsonArray(),
                ["aaguid"] = registrada.AaGuid.ToString(),
                ["credentialPublicKey"] = Base64Url.EncodeToString(registrada.PublicKey),
                ["userHandle"] = Base64Url.EncodeToString(pessoa.PasskeyUserHandle()),
                ["counter"] = registrada.SignCount,
                ["backupEligible"] = registrada.IsBackupEligible,
                ["backupStatus"] = registrada.IsBackedUp,
                ["uvInitialized"] = true,
            }.ToJsonString(),
        };
        banco.Passkeys.Add(passkey);
        banco.SaveChanges();
        return passkey;
    }

    /// <summary>Desafio para entrar (sem dizer quem: a passkey é que identifica a pessoa).</summary>
    public JsonNode OpcoesDeEntrada(HttpContext contexto)
    {
        var opcoes = Fido(contexto).GetAssertionOptions(new GetAssertionOptionsParams
        {
            AllowedCredentials = [],
            UserVerification = UserVerificationRequirement.Required,
        });
        contexto.Session.SetString(OpcoesDeEntradaNaSessao, opcoes.ToJson());
        return JsonNode.Parse(opcoes.ToJson())!;
    }

    /// <summary>Confere a assinatura da passkey e devolve qual é ela (o contador é atualizado).</summary>
    public async Task<Passkey> Verificar(HttpContext contexto, JsonElement credencial)
    {
        var guardadas = contexto.Session.GetString(OpcoesDeEntradaNaSessao);
        contexto.Session.Remove(OpcoesDeEntradaNaSessao);
        if (guardadas is null)
        {
            throw ErroDeValidacao.Com("credential", "A entrada com passkey expirou. Tente de novo.");
        }

        var resposta = Ler<AuthenticatorAssertionRawResponse>(credencial);
        var id = Base64Url.EncodeToString(resposta.RawId);
        var passkey = banco.Passkeys.FirstOrDefault(p => p.CredentialId == id)
            ?? throw ErroDeValidacao.Com("credential", "Passkey não reconhecida. Ela pode ter sido removida da sua conta.");

        var dados = JsonNode.Parse(passkey.Credential)!.AsObject();
        var userHandle = Base64Url.DecodeFromChars(dados["userHandle"]!.GetValue<string>());
        VerifyAssertionResult resultado;
        try
        {
            resultado = await Fido(contexto).MakeAssertionAsync(new MakeAssertionParams
            {
                AssertionResponse = resposta,
                OriginalOptions = AssertionOptions.FromJson(guardadas),
                StoredPublicKey = Base64Url.DecodeFromChars(dados["credentialPublicKey"]!.GetValue<string>()),
                StoredSignatureCounter = dados["counter"]?.GetValue<uint>() ?? 0,
                IsUserHandleOwnerOfCredentialIdCallback = (argumentos, _) => Task.FromResult(argumentos.UserHandle.AsSpan().SequenceEqual(userHandle)),
            });
        }
        catch (Fido2VerificationException)
        {
            throw ErroDeValidacao.Com("credential", "Não foi possível conferir a passkey. Tente de novo.");
        }

        dados["counter"] = resultado.SignCount;
        dados["backupStatus"] = resultado.IsBackedUp;
        passkey.Credential = dados.ToJsonString();
        passkey.LastUsedAt = Relogio.Agora;
        banco.SaveChanges();
        return passkey;
    }

    private static T Ler<T>(JsonElement credencial)
    {
        try
        {
            return credencial.Deserialize<T>() ?? throw new JsonException();
        }
        catch (Exception erro) when (erro is JsonException or InvalidOperationException or FormatException)
        {
            throw ErroDeValidacao.Com("credential", "A credencial veio num formato inválido.");
        }
    }
}

namespace Gsti.Infra;

/// <summary>
/// Lê o arquivo .env (o mesmo formato do Laravel: CHAVE=valor, # comentário, aspas opcionais) como
/// fonte de configuração. Variáveis de ambiente de verdade continuam valendo por cima dele.
/// </summary>
public static class ArquivoEnv
{
    public static Dictionary<string, string?> Ler(string caminho)
    {
        var valores = new Dictionary<string, string?>();
        if (!File.Exists(caminho))
        {
            return valores;
        }

        foreach (var linha in File.ReadAllLines(caminho))
        {
            var texto = linha.Trim();
            var igual = texto.IndexOf('=');
            if (texto.StartsWith('#') || igual <= 0)
            {
                continue;
            }

            var valor = texto[(igual + 1)..].Trim();
            if (valor.Length >= 2 && (valor[0] == '"' || valor[0] == '\'') && valor[^1] == valor[0])
            {
                valor = valor[1..^1];
            }
            else if (valor.IndexOf(" #", StringComparison.Ordinal) is var comentario and >= 0)
            {
                valor = valor[..comentario].TrimEnd();
            }

            valores[texto[..igual].Trim()] = valor is "null" or "" ? null : valor;
        }

        return valores;
    }
}

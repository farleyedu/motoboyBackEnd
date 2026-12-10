using System.Collections.Concurrent;
using System.Globalization;
using APIBack.Atendimento;
using APIBack.Automation.Services;
using Dapper;
using Microsoft.Extensions.Options;
using Npgsql;

namespace APIBack.ConsoleSql;

public sealed record NumeroCentral(string PhoneNumberId, string Telefone);

/// <summary>O número da Zippy que recebe a confirmação, e o envio de texto por ele.</summary>
public interface IConsoleSqlWhatsapp
{
    Task<NumeroCentral?> CentralAsync();
    Task EnviarAsync(NumeroCentral central, string destino, string texto);
}

public sealed class ConsoleSqlWhatsapp(ICanalRepository canais, WhatsAppSender sender) : IConsoleSqlWhatsapp
{
    public async Task<NumeroCentral?> CentralAsync()
    {
        var c = await canais.ObterCentralAsync();
        return c == null || string.IsNullOrWhiteSpace(c.PhoneNumberId) || string.IsNullOrWhiteSpace(c.NumeroE164)
            ? null : new NumeroCentral(c.PhoneNumberId, c.NumeroE164);
    }

    // Sem conversa (Guid.Empty): não vira mensagem gravada no chat.
    public Task EnviarAsync(NumeroCentral central, string destino, string texto) =>
        sender.SendTextAsync(Guid.Empty, central.PhoneNumberId, destino, texto);
}

public sealed record NumeroRegistrado(string Telefone, string RecuperacaoHash, int Versao, DateTime? UltimaMensagemEm, bool Integro);
public sealed record DesafioCriado(Guid Id, string Codigo, string Mensagem, string Token, DateTime ExpiraEm, string TelefoneMascarado,
    string? Link, string? NumeroZippy, bool EnviadoAoSeuNumero, string? CodigoRecuperacao);

/// <summary>
/// Quem pode alterar o banco. O número fica em console_sql_telefone e cada linha (número, desafio, autorização) é assinada com a
/// ConsoleSql__ChaveSeguranca, que não está no banco: quem mexer direto nas tabelas não consegue liberar nada.
/// </summary>
public sealed class ConsoleSqlSeguranca(NpgsqlDataSource banco, IOptions<ConsoleSqlOptions> opcoes, IConsoleSqlWhatsapp whatsapp,
    ILogger<ConsoleSqlSeguranca> logger)
{
    private static readonly ConcurrentDictionary<int, (int Erros, DateTime Desde)> Tentativas = new();

    internal Func<DateTime> Agora { get; set; } = () => DateTime.UtcNow;

    private string Chave => opcoes.Value.ChaveOk
        ? opcoes.Value.ChaveSeguranca!.Trim()
        : throw new ConsoleSqlException("SEM_CHAVE",
            $"Falta a variável ConsoleSql__ChaveSeguranca no servidor (mínimo {ConsoleSqlOptions.ChaveMinima} caracteres). Sem ela só a leitura funciona.", 503);

    private static string Data(DateTime d) => new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc)).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
    private static DateTime Segundos(DateTime d) => new(d.Ticks - d.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);

    private string AssinarNumero(string telefone, string recuperacao, int versao) =>
        ConsoleSqlRegras.Hmac(Chave, "numero", telefone, recuperacao, versao.ToString(CultureInfo.InvariantCulture));

    public async Task<NumeroRegistrado?> NumeroAsync(CancellationToken ct)
    {
        await using var cx = await banco.OpenConnectionAsync(ct);
        var n = await cx.QueryFirstOrDefaultAsync<(string Telefone, string Recuperacao, int Versao, DateTime? Ultima, string Assinatura)?>(
            new CommandDefinition("SELECT telefone, recuperacao_hash, versao, ultima_mensagem_em, assinatura FROM console_sql_telefone WHERE id = 1;", cancellationToken: ct));
        if (n == null) return null;
        var v = n.Value;
        var integro = opcoes.Value.ChaveOk && ConsoleSqlRegras.Igual(v.Assinatura, AssinarNumero(v.Telefone, v.Recuperacao, v.Versao));
        return new NumeroRegistrado(v.Telefone, v.Recuperacao, v.Versao, v.Ultima, integro);
    }

    private static void Tentar(int usuario, Func<bool> confere, DateTime agora, string erro)
    {
        var t = Tentativas.TryGetValue(usuario, out var atual) && agora - atual.Desde < TimeSpan.FromMinutes(15) ? atual : (Erros: 0, Desde: agora);
        if (t.Erros >= 5) throw new ConsoleSqlException("MUITAS_TENTATIVAS", "Bloqueado por 15 minutos: foram 5 códigos ou chaves errados.", 429);
        if (confere()) { Tentativas.TryRemove(usuario, out _); return; }
        Tentativas[usuario] = (t.Erros + 1, t.Desde);
        throw new ConsoleSqlException("NAO_CONFERE", erro, 403);
    }

    public async Task<DesafioCriado> CadastrarAsync(int usuario, string? chaveInformada, string? telefone, CancellationToken ct)
    {
        var chave = Chave;
        Tentar(usuario, () => ConsoleSqlRegras.Igual((chaveInformada ?? "").Trim(), chave), Agora(), "A chave de segurança não confere com a do servidor.");
        var atual = await NumeroAsync(ct);
        if (atual is { Integro: true })
            throw new ConsoleSqlException("JA_CADASTRADO", "Já há um número cadastrado. Use Trocar número.", 409);
        var recuperacao = ConsoleSqlRegras.NovaRecuperacao();
        return await CriarAsync(usuario, "cadastrar", ConsoleSqlRegras.TelefoneE164(telefone), recuperacao, null, ct);
    }

    /// <summary>Troca o número: com o código de recuperação (perdeu o número) ou com uma autorização de 2 h ativa.</summary>
    public async Task<DesafioCriado> TrocarAsync(int usuario, string? codigoRecuperacao, string? tokenAutorizacao, string? telefone, CancellationToken ct)
    {
        var chave = Chave;
        var atual = await NumeroIntegroAsync(ct);
        if (!string.IsNullOrWhiteSpace(codigoRecuperacao))
            Tentar(usuario, () => ConsoleSqlRegras.Igual(
                ConsoleSqlRegras.Hmac(chave, "recuperacao", ConsoleSqlRegras.NormalizarRecuperacao(codigoRecuperacao)), atual.RecuperacaoHash),
                Agora(), "O código de recuperação não confere.");
        else if (await AutorizadoAteAsync(usuario, tokenAutorizacao, ct) == null)
            throw new ConsoleSqlException("PRECISA_AUTORIZACAO", "Para trocar o número, autorize pelo número atual ou informe o código de recuperação.", 403);
        return await CriarAsync(usuario, "trocar", ConsoleSqlRegras.TelefoneE164(telefone), ConsoleSqlRegras.NovaRecuperacao(), null, ct);
    }

    public async Task<DesafioCriado> AutorizarAsync(int usuario, CancellationToken ct)
    {
        var numero = await NumeroIntegroAsync(ct);
        var janela = numero.UltimaMensagemEm is DateTime u && Agora() - u < TimeSpan.FromHours(23.5);
        return await CriarAsync(usuario, "autorizar", numero.Telefone, null, janela ? numero.Telefone : null, ct);
    }

    private async Task<NumeroRegistrado> NumeroIntegroAsync(CancellationToken ct)
    {
        _ = Chave;
        var n = await NumeroAsync(ct) ?? throw new ConsoleSqlException("SEM_NUMERO", "Cadastre primeiro o seu número de WhatsApp.", 409);
        return n.Integro ? n : throw new ConsoleSqlException("NUMERO_ADULTERADO",
            "O número guardado no banco não confere com a assinatura (foi alterado por fora ou a chave mudou). Alterações travadas: cadastre de novo com a chave de segurança.", 409);
    }

    private async Task<DesafioCriado> CriarAsync(int usuario, string finalidade, string telefone, string? recuperacao, string? enviarPara, CancellationToken ct)
    {
        var central = await whatsapp.CentralAsync()
            ?? throw new ConsoleSqlException("SEM_NUMERO_ZIPPY", "Não há número central da Zippy configurado para receber a confirmação.", 503);
        var id = Guid.NewGuid();
        var codigo = ConsoleSqlRegras.NovoCodigo();
        var token = ConsoleSqlRegras.NovoToken();
        var expira = Segundos(Agora() + ConsoleSqlRegras.ValidadeCodigo);
        var codigoHash = ConsoleSqlRegras.Hmac(Chave, "codigo", id.ToString("N"), codigo);
        var tokenHash = ConsoleSqlRegras.Hmac(Chave, "token", token);
        var recHash = recuperacao == null ? "" : ConsoleSqlRegras.Hmac(Chave, "recuperacao", ConsoleSqlRegras.NormalizarRecuperacao(recuperacao));
        await using (var cx = await banco.OpenConnectionAsync(ct))
        {
            // Um desafio por pessoa: o anterior deixa de valer.
            await cx.ExecuteAsync(new CommandDefinition(@"
DELETE FROM console_sql_desafio WHERE usuario_id = @usuario;
INSERT INTO console_sql_desafio (id, usuario_id, finalidade, telefone, codigo_hash, token_hash, recuperacao_hash, expira_em, assinatura)
VALUES (@id, @usuario, @finalidade, @telefone, @codigoHash, @tokenHash, @recHash, @expira, @assinatura);",
                new { id, usuario, finalidade, telefone, codigoHash, tokenHash, recHash, expira,
                    assinatura = AssinarDesafio(id, usuario, finalidade, telefone, codigoHash, tokenHash, recHash, expira) }, cancellationToken: ct));
        }

        var mensagem = $"{ConsoleSqlRegras.PrefixoCodigo} {codigo}";
        var enviado = false;
        if (enviarPara != null)
        {
            try
            {
                await whatsapp.EnviarAsync(central, enviarPara,
                    "Zippy · Gestão > Banco: há um pedido para liberar alterações no banco por 2 horas.\n\n" +
                    $"Se foi você, responda com *{ConsoleSqlRegras.PrefixoCodigo}* seguido do código que aparece na sua tela. Se não foi, ignore.");
                enviado = true;
            }
            catch (Exception ex) { logger.LogWarning("[console-sql] não foi possível enviar a mensagem: {Erro}", ex.GetType().Name); }
        }
        var destino = new string(central.Telefone.Where(char.IsDigit).ToArray());
        return new DesafioCriado(id, codigo, mensagem, token, expira, ConsoleSqlRegras.Mascarar(telefone),
            $"https://wa.me/{destino}?text={Uri.EscapeDataString(mensagem)}", central.Telefone, enviado, recuperacao);
    }

    private string AssinarDesafio(Guid id, int usuario, string finalidade, string telefone, string codigo, string token, string rec, DateTime expira) =>
        ConsoleSqlRegras.Hmac(Chave, "desafio", id.ToString("N"), usuario.ToString(CultureInfo.InvariantCulture), finalidade, telefone, codigo, token, rec, Data(expira));

    private sealed record Desafio(Guid Id, int Usuario, string Finalidade, string Telefone, string CodigoHash, string TokenHash,
        string RecuperacaoHash, DateTime ExpiraEm, string Assinatura);

    /// <summary>pendente, confirmado ou expirado. Só quem tem o token do desafio (o navegador que pediu) consulta.</summary>
    public async Task<string> SituacaoDoDesafioAsync(int usuario, Guid id, string? token, CancellationToken ct)
    {
        await using var cx = await banco.OpenConnectionAsync(ct);
        var d = await cx.QueryFirstOrDefaultAsync<(string TokenHash, DateTime? Confirmado, DateTime Expira)?>(new CommandDefinition(
            "SELECT token_hash, confirmado_em, expira_em FROM console_sql_desafio WHERE id = @id AND usuario_id = @usuario;", new { id, usuario }, cancellationToken: ct));
        if (d == null || !ConsoleSqlRegras.Igual(d.Value.TokenHash, ConsoleSqlRegras.Hmac(Chave, "token", token ?? ""))) return "expirado";
        if (d.Value.Confirmado != null) return "confirmado";
        return d.Value.Expira > Agora() ? "pendente" : "expirado";
    }

    /// <summary>
    /// Mensagem recebida (já com a assinatura da Meta conferida). Devolve verdadeiro quando é uma confirmação desta tela, que não
    /// deve seguir para o atendimento.
    /// </summary>
    public async Task<bool> ReceberAsync(NumeroCentral central, string de, string? texto, CancellationToken ct)
    {
        if (!opcoes.Value.ChaveOk) return false;
        var remetente = ConsoleSqlRegras.NormalizarTelefone(de);
        var codigo = ConsoleSqlRegras.CodigoDaMensagem(texto);
        var comPrefixo = codigo != null && texto!.Contains("ZIPPY", StringComparison.OrdinalIgnoreCase);

        await using var cx = await banco.OpenConnectionAsync(ct);
        var numero = await NumeroAsync(ct);
        var doDono = numero is { Integro: true } && ConsoleSqlRegras.NormalizarTelefone(numero.Telefone) == remetente;
        if (doDono)
            await cx.ExecuteAsync(new CommandDefinition("UPDATE console_sql_telefone SET ultima_mensagem_em = @agora WHERE id = 1;",
                new { agora = Agora() }, cancellationToken: ct));
        if (codigo == null) return false;

        var pendentes = await cx.QueryAsync<Desafio>(new CommandDefinition(@"
SELECT id AS Id, usuario_id AS Usuario, finalidade AS Finalidade, telefone AS Telefone, codigo_hash AS CodigoHash,
       token_hash AS TokenHash, recuperacao_hash AS RecuperacaoHash, expira_em AS ExpiraEm, assinatura AS Assinatura
  FROM console_sql_desafio WHERE confirmado_em IS NULL AND expira_em > @agora;", new { agora = Agora() }, cancellationToken: ct));

        var d = pendentes.FirstOrDefault(x =>
            ConsoleSqlRegras.NormalizarTelefone(x.Telefone) == remetente
            && ConsoleSqlRegras.Igual(x.Assinatura, AssinarDesafio(x.Id, x.Usuario, x.Finalidade, x.Telefone, x.CodigoHash, x.TokenHash, x.RecuperacaoHash, x.ExpiraEm))
            && ConsoleSqlRegras.Igual(x.CodigoHash, ConsoleSqlRegras.Hmac(Chave, "codigo", x.Id.ToString("N"), codigo))
            && (x.Finalidade != "autorizar" || doDono));
        if (d == null)
        {
            if (!comPrefixo) return false;
            await ResponderAsync(central, de, "Esse código não vale (errado, expirado ou de outro número). Peça um novo na tela.");
            return true;
        }

        await using (var tx = await cx.BeginTransactionAsync(ct))
        {
            if (await cx.ExecuteAsync(new CommandDefinition("UPDATE console_sql_desafio SET confirmado_em = @agora WHERE id = @Id AND confirmado_em IS NULL;",
                    new { d.Id, agora = Agora() }, tx, cancellationToken: ct)) == 0)
                return true;

            if (d.Finalidade == "autorizar")
            {
                var id = Guid.NewGuid();
                var expira = Segundos(Agora() + ConsoleSqlRegras.ValidadeAutorizacao);
                await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO console_sql_autorizacao (id, usuario_id, token_hash, versao, expira_em, assinatura)
VALUES (@id, @Usuario, @TokenHash, @Versao, @expira, @assinatura);",
                    new { id, d.Usuario, d.TokenHash, numero!.Versao, expira,
                        assinatura = AssinarAutorizacao(id, d.Usuario, d.TokenHash, numero.Versao, expira) }, tx, cancellationToken: ct));
            }
            else
            {
                var versao = (numero?.Versao ?? 0) + 1;
                await cx.ExecuteAsync(new CommandDefinition("SET LOCAL console_sql.troca = '1';", transaction: tx, cancellationToken: ct));
                await cx.ExecuteAsync(new CommandDefinition(@"
INSERT INTO console_sql_telefone (id, telefone, recuperacao_hash, versao, atualizado_em, assinatura, ultima_mensagem_em)
VALUES (1, @Telefone, @RecuperacaoHash, @versao, @agora, @assinatura, @agora)
ON CONFLICT (id) DO UPDATE SET telefone = EXCLUDED.telefone, recuperacao_hash = EXCLUDED.recuperacao_hash, versao = EXCLUDED.versao,
    atualizado_em = EXCLUDED.atualizado_em, assinatura = EXCLUDED.assinatura, ultima_mensagem_em = EXCLUDED.ultima_mensagem_em;",
                    new { d.Telefone, d.RecuperacaoHash, versao, agora = Agora(), assinatura = AssinarNumero(d.Telefone, d.RecuperacaoHash, versao) },
                    tx, cancellationToken: ct));
            }
            await tx.CommitAsync(ct);
        }

        logger.LogWarning("[console-sql] ev=confirmado finalidade={Finalidade} usuario={Usuario}", d.Finalidade, d.Usuario);
        await ResponderAsync(central, de, d.Finalidade == "autorizar"
            ? "Alterações liberadas por 2 horas no navegador que pediu. Para encerrar antes, use o botão na tela."
            : "Número confirmado. É por ele que as alterações no banco serão autorizadas.");
        return true;
    }

    private async Task ResponderAsync(NumeroCentral central, string destino, string texto)
    {
        try { await whatsapp.EnviarAsync(central, destino, texto); }
        catch (Exception ex) { logger.LogWarning("[console-sql] resposta não enviada: {Erro}", ex.GetType().Name); }
    }

    private string AssinarAutorizacao(Guid id, int usuario, string token, int versao, DateTime expira) =>
        ConsoleSqlRegras.Hmac(Chave, "autorizacao", id.ToString("N"), usuario.ToString(CultureInfo.InvariantCulture), token,
            versao.ToString(CultureInfo.InvariantCulture), Data(expira));

    /// <summary>Até quando este navegador pode alterar o banco; nulo se não pode.</summary>
    public async Task<DateTime?> AutorizadoAteAsync(int usuario, string? token, CancellationToken ct)
    {
        if (!opcoes.Value.ChaveOk || string.IsNullOrWhiteSpace(token)) return null;
        var numero = await NumeroAsync(ct);
        if (numero is not { Integro: true }) return null;
        var tokenHash = ConsoleSqlRegras.Hmac(Chave, "token", token);
        await using var cx = await banco.OpenConnectionAsync(ct);
        var linhas = await cx.QueryAsync<(Guid Id, int Versao, DateTime Expira, string Assinatura)>(new CommandDefinition(@"
SELECT id, versao, expira_em, assinatura FROM console_sql_autorizacao
 WHERE usuario_id = @usuario AND token_hash = @tokenHash AND encerrada_em IS NULL AND expira_em > @agora;",
            new { usuario, tokenHash, agora = Agora() }, cancellationToken: ct));
        foreach (var a in linhas)
            if (a.Versao == numero.Versao && a.Expira - Agora() <= ConsoleSqlRegras.ValidadeAutorizacao
                && ConsoleSqlRegras.Igual(a.Assinatura, AssinarAutorizacao(a.Id, usuario, tokenHash, a.Versao, a.Expira)))
                return DateTime.SpecifyKind(a.Expira, DateTimeKind.Utc);
        return null;
    }

    public async Task EncerrarAsync(int usuario, CancellationToken ct)
    {
        await using var cx = await banco.OpenConnectionAsync(ct);
        await cx.ExecuteAsync(new CommandDefinition("UPDATE console_sql_autorizacao SET encerrada_em = NOW() WHERE usuario_id = @usuario AND encerrada_em IS NULL;",
            new { usuario }, cancellationToken: ct));
    }
}

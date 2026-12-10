using APIBack.ConsoleSql;
using APIBack.DTOs.Common;
using APIBack.Extensions;
using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Npgsql;

namespace APIBack.Controllers;

public sealed record ExecutarSqlRequest(Guid? ExecucaoId, string? Script, bool Completo, int? Linhas, int? Segundos, int? PrimeiraLinha);
public sealed record CadastrarNumeroRequest(string? Chave, string? Telefone);
public sealed record TrocarNumeroRequest(string? CodigoRecuperacao, string? Telefone);
public sealed record DesafioTokenRequest(string? Token);

/// <summary>
/// Gestão > Banco: SQL direto no banco. É o ponto mais sensível do sistema. Só a conta da plataforma (super admin na loja
/// central), conferida no banco a cada pedido; alterar exige ainda a autorização de 2 h confirmada pelo WhatsApp.
/// </summary>
[ApiController]
[Route("api/gestao/sql")]
public sealed class GestaoConsoleSqlController : GestaoControllerBase
{
    public const string CabecalhoAutorizacao = "X-Console-Autorizacao";

    private readonly IOptions<ConsoleSqlOptions> _opcoes;
    private readonly ConsoleSqlSeguranca _seguranca;
    private readonly ExecutorSql _executor;
    private readonly ConsoleSqlHistorico _historico;
    private readonly EsquemaSql _esquema;
    private readonly PapelDeLeitura _leitura;
    private readonly IConsoleSqlWhatsapp _whatsapp;
    private readonly IConfiguration _configuration;
    private readonly NpgsqlDataSource _banco;
    private readonly ILogger<GestaoConsoleSqlController> _logger;

    public GestaoConsoleSqlController(IOptions<ConsoleSqlOptions> opcoes, ConsoleSqlSeguranca seguranca, ExecutorSql executor,
        ConsoleSqlHistorico historico, EsquemaSql esquema, PapelDeLeitura leitura, IConsoleSqlWhatsapp whatsapp,
        IConfiguration configuration, NpgsqlDataSource banco, ILogger<GestaoConsoleSqlController> logger)
    {
        _opcoes = opcoes;
        _seguranca = seguranca;
        _executor = executor;
        _historico = historico;
        _esquema = esquema;
        _leitura = leitura;
        _whatsapp = whatsapp;
        _configuration = configuration;
        _banco = banco;
        _logger = logger;
    }

    private string? Autorizacao => Request.Headers[CabecalhoAutorizacao].FirstOrDefault();
    private CancellationToken Abortado => HttpContext.RequestAborted;

    [HttpGet("situacao")]
    public Task<IActionResult> Situacao() => Run<object>(async usuario =>
    {
        var o = _opcoes.Value;
        if (!o.Habilitado) return new { habilitado = false };
        var numero = await _seguranca.NumeroAsync(Abortado);
        string? leituraErro = null;
        try { await _leitura.ConexaoAsync(Abortado); }
        catch (ConsoleSqlException ex) { leituraErro = ex.Message; }
        var central = await _whatsapp.CentralAsync();
        return new
        {
            habilitado = true,
            chaveOk = o.ChaveOk,
            assinaturaMetaOk = ConsoleSqlConfirmacao.AppSecret(_configuration) != null,
            numeroZippy = central?.Telefone,
            numeroCadastrado = numero != null,
            numeroIntegro = numero?.Integro ?? false,
            numero = numero == null ? null : ConsoleSqlRegras.Mascarar(numero.Telefone),
            autorizadoAte = await _seguranca.AutorizadoAteAsync(usuario, Autorizacao, Abortado),
            leituraErro,
            agora = DateTime.UtcNow,
        };
    }, exigeLigado: false);

    [HttpPost("executar")]
    public Task<IActionResult> Executar([FromBody] ExecutarSqlRequest? req) => Run<object>(async usuario =>
    {
        var script = req?.Script ?? "";
        if (string.IsNullOrWhiteSpace(script)) throw new ConsoleSqlException("VAZIO", "Não há comando para rodar.");
        if (script.Length > ConsoleSqlRegras.ScriptMaximo)
            throw new ConsoleSqlException("GRANDE_DEMAIS", $"Bloqueado: o script passa de {ConsoleSqlRegras.ScriptMaximo / 1000} mil caracteres.", 413);
        if (req!.Completo && await _seguranca.AutorizadoAteAsync(usuario, Autorizacao, Abortado) == null)
            throw new ConsoleSqlException("PRECISA_AUTORIZACAO",
                "Bloqueado: acesso total precisa de autorização. Clique em Autorizar alterações e confirme pelo seu WhatsApp (vale 2 horas).", 403);

        var id = req.ExecucaoId is { } pedido && pedido != Guid.Empty ? pedido : Guid.NewGuid();
        var modo = req.Completo ? "completo" : "leitura";
        await _historico.IniciarAsync(id, usuario, HttpContext.GetUserNome() ?? "", modo, script, Abortado);
        try
        {
            // Fechar a aba não corta um script que altera no meio: quem corta é o limite de tempo ou o Cancelar.
            var r = await _executor.ExecutarAsync(id, script, req.Completo, req.Linhas ?? ConsoleSqlRegras.LinhasPadrao,
                req.Segundos ?? ConsoleSqlRegras.SegundosPadrao, Math.Max(1, req.PrimeiraLinha ?? 1), req.Completo ? CancellationToken.None : Abortado);
            var linhas = r.LinhasAfetadas > 0 ? r.LinhasAfetadas : r.Resultados.LastOrDefault(x => x.Colunas != null)?.Linhas ?? 0;
            await _historico.ConcluirAsync(id, r.Erro == null ? "ok" : r.Erro.Bloqueado ? "bloqueado" : "erro", r.Ms, linhas,
                r.Erro == null ? null : $"{r.Erro.Codigo}: {r.Erro.Mensagem}");
            return r;
        }
        catch (Exception ex)
        {
            await _historico.ConcluirAsync(id, ex is ConsoleSqlException ? "bloqueado" : "erro", 0, 0, ex.Message);
            throw;
        }
    });

    [HttpPost("cancelar/{id:guid}")]
    public Task<IActionResult> Cancelar(Guid id) => Run<object>(_ => Task.FromResult<object>(new { cancelado = ExecutorSql.Cancelar(id) }));

    [HttpGet("historico")]
    public Task<IActionResult> Historico() => Run<object>(async _ => await _historico.ListarAsync(Abortado));

    [HttpGet("esquema")]
    public Task<IActionResult> Esquema() => Run<object>(async _ => await _esquema.TabelasAsync(Abortado));

    [HttpGet("esquema/{esquema}/{tabela}")]
    public Task<IActionResult> Tabela(string esquema, string tabela) => Run<object>(async _ =>
        await _esquema.TabelaAsync(esquema, tabela, Abortado)
            ?? throw new ConsoleSqlException("NAO_ENCONTRADA", "Tabela não encontrada.", 404));

    [HttpPost("autorizar")]
    public Task<IActionResult> Autorizar() => Run<object>(async usuario =>
    {
        ExigirAssinaturaMeta();
        return await _seguranca.AutorizarAsync(usuario, Abortado);
    });

    [HttpPost("numero/cadastrar")]
    public Task<IActionResult> Cadastrar([FromBody] CadastrarNumeroRequest? req) => Run<object>(async usuario =>
    {
        ExigirAssinaturaMeta();
        return await _seguranca.CadastrarAsync(usuario, req?.Chave, req?.Telefone, Abortado);
    });

    [HttpPost("numero/trocar")]
    public Task<IActionResult> Trocar([FromBody] TrocarNumeroRequest? req) => Run<object>(async usuario =>
    {
        ExigirAssinaturaMeta();
        return await _seguranca.TrocarAsync(usuario, req?.CodigoRecuperacao, Autorizacao, req?.Telefone, Abortado);
    });

    [HttpPost("desafio/{id:guid}")]
    public Task<IActionResult> Desafio(Guid id, [FromBody] DesafioTokenRequest? req) => Run<object>(async usuario =>
        new { situacao = await _seguranca.SituacaoDoDesafioAsync(usuario, id, req?.Token, Abortado) });

    [HttpPost("encerrar")]
    public Task<IActionResult> Encerrar() => Run<object>(async usuario =>
    {
        await _seguranca.EncerrarAsync(usuario, Abortado);
        return new { encerrado = true };
    });

    private void ExigirAssinaturaMeta()
    {
        if (ConsoleSqlConfirmacao.AppSecret(_configuration) == null)
            throw new ConsoleSqlException("SEM_ASSINATURA_META",
                "Bloqueado: falta Automation__Meta__AppSecret no servidor. Sem ele não dá para saber se a confirmação veio mesmo do WhatsApp.", 503);
    }

    private async Task<IActionResult> Run<T>(Func<int, Task<T>> acao, bool exigeLigado = true)
    {
        Response.Headers.CacheControl = "no-store";
        if (CurrentUserId is not int usuario) return UnauthorizedResponse();
        // O login automático de depuração entra sem token: aqui só vale quem mandou o próprio token.
        if (Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) == false || !CurrentIsPlatformAdmin
            || !await AindaSuperAdminAsync(usuario))
        {
            _logger.LogWarning("[console-sql] ev=acesso_negado usuario={Usuario} rota={Rota}", usuario, Request.Path.Value);
            return ForbiddenResponse();
        }
        if (exigeLigado && !_opcoes.Value.Habilitado)
            return NotFound(ApiResponse<object>.Fail("Bloqueado: o recurso está desligado no servidor (ConsoleSql__Habilitado).", "DESLIGADO"));
        try
        {
            return Ok(ApiResponse<T>.Ok(await acao(usuario)));
        }
        catch (ConsoleSqlException ex)
        {
            return StatusCode(ex.Status, ApiResponse<object>.Fail(ex.Message, ex.Codigo));
        }
    }

    private async Task<bool> AindaSuperAdminAsync(int usuario)
    {
        await using var cx = await _banco.OpenConnectionAsync(Abortado);
        return await cx.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT EXISTS (SELECT 1 FROM usuario WHERE id = @usuario AND COALESCE(is_super_admin, FALSE) AND deleted_at IS NULL);",
            new { usuario }, cancellationToken: Abortado));
    }
}

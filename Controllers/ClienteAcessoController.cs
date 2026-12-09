using APIBack.DTOs.Clientes;
using APIBack.DTOs.Common;
using APIBack.Repository.Interface;
using APIBack.Service;
using APIBack.Service.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace APIBack.Controllers;

[ApiController, AllowAnonymous, Route("api/cardapio/web/cliente")]
public sealed class ClienteAcessoController(IClienteAcessoService acesso, IClienteEnderecoRepository enderecos, IMemoryCache cache) : ControllerBase
{
    private string? Token => Request.Headers["X-Cliente-Sessao"].FirstOrDefault();

    /// <summary>Abriu o cardápio pelo link do robô (?c=): troca o código por uma sessão.</summary>
    [HttpPost("link")]
    public Task<IActionResult> TrocarCodigo(ClienteCodigoLinkRequest body) => Execute(async () =>
    {
        LimitarPorIp("cliente-link", 120);
        return await acesso.TrocarCodigoAsync(body.EstabelecimentoId, body.Codigo);
    });

    /// <summary>Link vencido: manda um novo para o WhatsApp do dono do código.</summary>
    [HttpPost("link/reenviar")]
    public Task<IActionResult> Reenviar(ClienteCodigoLinkRequest body) => Execute(async () =>
    {
        LimitarPorIp("cliente-acesso", 30);
        return await acesso.ReenviarLinkAsync(body.EstabelecimentoId, body.Codigo);
    });

    /// <summary>Chegou sem o link e digitou o telefone: o link vai para aquele WhatsApp; a tela não recebe dado nenhum.</summary>
    [HttpPost("pedir-link")]
    public Task<IActionResult> PedirLink(ClientePedirLinkRequest body) => Execute(async () =>
    {
        LimitarPorIp("cliente-acesso", 30);
        return await acesso.PedirLinkAsync(body.EstabelecimentoId, body.Telefone);
    });

    /// <summary>A tela que pediu o link consulta (a cada poucos segundos) se o dono do WhatsApp já liberou.</summary>
    [HttpPost("espera")]
    public Task<IActionResult> ConsultarEspera(ClienteEsperaRequest body) => Execute(async () =>
    {
        LimitarPorIp("cliente-espera", 600);
        return await acesso.ConsultarEsperaAsync(body.EstabelecimentoId, body.Espera);
    });

    /// <summary>Quem abriu o link no WhatsApp libera a outra tela (mesmo código de conferência).</summary>
    [HttpPost("espera/liberar")]
    public Task<IActionResult> LiberarEspera(Guid estabelecimentoId, ClienteConferenciaRequest body) => Execute(async () =>
    {
        LimitarPorIp("cliente-liberar", 30);
        return new { liberado = await acesso.LiberarOutraTelaAsync(estabelecimentoId, Token, body.Conferencia) };
    });

    /// <summary>"Não fui eu": a outra tela para de esperar.</summary>
    [HttpPost("espera/recusar")]
    public Task<IActionResult> RecusarEspera(Guid estabelecimentoId, ClienteConferenciaRequest body) => Execute(async () =>
    {
        LimitarPorIp("cliente-liberar", 30);
        return new { recusado = await acesso.RecusarOutraTelaAsync(estabelecimentoId, Token, body.Conferencia) };
    });

    private void LimitarPorIp(string rota, int maximo)
    {
        if (!LimitePublicoDoCardapio.Permitir(HttpContext, cache, rota, maximo, TimeSpan.FromMinutes(10)))
            throw new DeliveryDomainException(429, "RATE_LIMIT", "Muitas tentativas. Aguarde alguns minutos.");
    }

    [HttpGet("sessao")]
    public Task<IActionResult> Profile(Guid estabelecimentoId) => Execute(() => acesso.ProfileAsync(estabelecimentoId, Token));

    [HttpDelete("sessao")]
    public Task<IActionResult> Logout(Guid estabelecimentoId) => Execute(async () => { await acesso.LogoutAsync(estabelecimentoId, Token); return new { saiu = true }; });

    [HttpPost("enderecos")]
    public Task<IActionResult> Create(Guid estabelecimentoId, ClienteEnderecoRequest body) => Save(estabelecimentoId, null, body);

    [HttpPut("enderecos/{id:guid}")]
    public Task<IActionResult> Update(Guid estabelecimentoId, Guid id, ClienteEnderecoRequest body) => Save(estabelecimentoId, id, body);

    private Task<IActionResult> Save(Guid est, Guid? id, ClienteEnderecoRequest body) => Execute(async () =>
    {
        var session = await acesso.RequireAsync(est, Token);
        return await enderecos.SaveAsync(est, session.ClienteId, id, body);
    });

    [HttpDelete("enderecos/{id:guid}")]
    public Task<IActionResult> Delete(Guid estabelecimentoId, Guid id) => Execute(async () =>
    {
        var session = await acesso.RequireAsync(estabelecimentoId, Token);
        await enderecos.DeleteAsync(estabelecimentoId, session.ClienteId, id);
        return new { id };
    });

    private async Task<IActionResult> Execute<T>(Func<Task<T>> action)
    {
        try { return Ok(ApiResponse<T>.Ok(await action())); }
        catch (DeliveryDomainException ex) { return StatusCode(ex.StatusCode, ApiResponse<object>.Fail(ex.Message, ex.Code)); }
    }
}

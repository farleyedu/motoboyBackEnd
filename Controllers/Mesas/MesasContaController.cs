using APIBack.Mesas.Conta;
using APIBack.Mesas.Nucleo;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers.Mesas;

/// <summary>
/// Conta da mesa (CONTRATO-API §3.6): divisão, pagamentos manuais, desconto, isenção de taxa, rolha, estorno, fechar/abrir comanda,
/// maquininha e a entrega do dinheiro do garçom ao Caixa. Quem pode cada ação e a autonomia do garçom são conferidos no serviço.
/// </summary>
[Route("api/v2/mesas/conta")]
public sealed class MesasContaController(IMesasNucleoService nucleo, ContaService conta) : MesasControllerBase(nucleo)
{
    private CancellationToken Ct => HttpContext.RequestAborted;
    private Task<IActionResult> Ir<T>(string acao, Func<MesasContexto, Task<T>> f) where T : notnull => Run(acao, async ctx => await f(ctx));

    // Leitura
    [HttpGet("")]
    public Task<IActionResult> Conta([FromQuery] Guid? mesaId) => Ir(MesasPermissoes.Ver, ctx => conta.ContaAsync(ctx, mesaId, Ct));

    [HttpGet("garcom/{garcomId:guid}/dinheiro")]
    public Task<IActionResult> DinheiroGarcom([FromRoute] Guid garcomId) => Ir(MesasPermissoes.Caixa, ctx => conta.DinheiroGarcomAsync(ctx, garcomId, Ct));

    // Divisão
    [HttpPost("dividir-conta")]
    public Task<IActionResult> DividirConta([FromBody] DividirContaRequest? req) =>
        Ir(MesasPermissoes.Operar, ctx => conta.DividirContaAsync(ctx, req ?? new(null, null, null, null, null), Ct));

    [HttpPost("dividir-item")]
    public Task<IActionResult> DividirItem([FromBody] DividirItemRequest? req) =>
        Ir(MesasPermissoes.Operar, ctx => conta.DividirItemAsync(ctx, req ?? new(null, null, null, null), Ct));

    [HttpPost("contestar-divisao")]
    public Task<IActionResult> Contestar([FromBody] ContestarDivisaoRequest? req) =>
        Ir(MesasPermissoes.Operar, ctx => conta.ContestarDivisaoAsync(ctx, req ?? new(null, null, null, null), Ct));

    // Pagamento
    [HttpPost("pagar")]
    public Task<IActionResult> Pagar([FromBody] PagarRequest? req) =>
        Ir(MesasPermissoes.Caixa, ctx => conta.PagarAsync(ctx, req ?? new(null, null, null, null, null, null, null, null, null), Ct));

    [HttpPost("fechar-comanda")]
    public Task<IActionResult> FecharComanda([FromBody] FecharComandaRequest? req) =>
        Ir(MesasPermissoes.Caixa, ctx => conta.FecharComandaAsync(ctx, req ?? new(null, null, null, null, null, null, null, null, null, null), Ct));

    [HttpPost("nova-comanda")]
    public Task<IActionResult> NovaComanda([FromBody] NovaComandaRequest? req) =>
        Ir(MesasPermissoes.Operar, ctx => conta.NovaComandaAsync(ctx, req ?? new(null, null), Ct));

    [HttpPost("reabrir-comanda")]
    public Task<IActionResult> ReabrirComanda([FromBody] ReabrirComandaRequest? req) =>
        Ir(MesasPermissoes.Gerir, ctx => conta.ReabrirComandaAsync(ctx, req ?? new(null, null, null, null, null), Ct));

    // Desconto, taxa, rolha
    [HttpPost("aplicar-desconto")]
    public Task<IActionResult> Desconto([FromBody] DescontoRequest? req) =>
        Ir(MesasPermissoes.Operar, ctx => conta.AplicarDescontoAsync(ctx, req ?? new(null, null, null, null, null, null, null), Ct));

    [HttpPost("isentar-taxa")]
    public Task<IActionResult> IsentarTaxa([FromBody] IsentarTaxaRequest? req) =>
        Ir(MesasPermissoes.Operar, ctx => conta.IsentarTaxaAsync(ctx, req ?? new(null, null, null, null, null, null), Ct));

    [HttpPost("taxa-servico")]
    public Task<IActionResult> TaxaServico([FromBody] TaxaServicoRequest? req) =>
        Ir(MesasPermissoes.Operar, ctx => conta.TaxaServicoAsync(ctx, req ?? new(null, null, null, null, null), Ct));

    [HttpPost("registrar-rolha")]
    public Task<IActionResult> Rolha([FromBody] RolhaRequest? req) =>
        Ir(MesasPermissoes.Operar, ctx => conta.RegistrarRolhaAsync(ctx, req ?? new(null, null, null, null), Ct));

    // Estorno
    [HttpPost("estornar")]
    public Task<IActionResult> Estornar([FromBody] EstornarRequest? req) =>
        Ir(MesasPermissoes.Operar, ctx => conta.EstornarAsync(ctx, req ?? new(null, null, null), Ct));

    // Maquininha
    [HttpPost("enviar-maquininha")]
    public Task<IActionResult> EnviarMaquininha([FromBody] EnviarMaquininhaRequest? req) =>
        Ir(MesasPermissoes.Caixa, ctx => conta.EnviarMaquininhaAsync(ctx, req ?? new(null, null, null, null, null), Ct));

    [HttpPost("confirmar-maquininha")]
    public Task<IActionResult> ConfirmarMaquininha([FromBody] ConfirmarMaquininhaRequest? req) =>
        Ir(MesasPermissoes.Caixa, ctx => conta.ConfirmarMaquininhaAsync(ctx, req ?? new(null, null, null), Ct));

    [HttpPost("cancelar-maquininha")]
    public Task<IActionResult> CancelarMaquininha([FromBody] CancelarMaquininhaRequest? req) =>
        Ir(MesasPermissoes.Caixa, ctx => conta.CancelarMaquininhaAsync(ctx, req ?? new(null, null), Ct));

    // Entrega do dinheiro ao Caixa
    [HttpPost("entregar-dinheiro-caixa")]
    public Task<IActionResult> EntregarDinheiro([FromBody] EntregarDinheiroRequest? req) =>
        Ir(MesasPermissoes.Caixa, ctx => conta.EntregarDinheiroCaixaAsync(ctx, req ?? new(null, null, null), Ct));
}

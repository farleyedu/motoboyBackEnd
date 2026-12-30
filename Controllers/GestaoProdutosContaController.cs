using APIBack.Extensions;
using APIBack.GestaoProdutos;
using APIBack.Payments.Controllers;
using APIBack.Payments.MercadoPago;
using APIBack.Security;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers
{
    /// <summary>
    /// A conta que recebe as vendas dos produtos. Ver e conferir: quem cuida dos produtos. Conectar e trocar: dono e gerentes, como em
    /// Integracoes, mas nunca o suporte da Zippy, porque aqui muda para onde vai o dinheiro.
    /// </summary>
    [ApiController]
    [Route("api/gestao/produtos/conta")]
    public sealed class GestaoProdutosContaController(ContaQueRecebeService conta, IProdutosDigitaisService produtos, ILogger<GestaoProdutosContaController> log) : PagamentoControllerBase
    {
        [HttpGet]
        public Task<IActionResult> Ver() => Fazer(false, (loja, _) => conta.VerAsync(loja, PodeTrocar(HttpContext), HttpContext.RequestAborted));

        [HttpPost("conferir")]
        public Task<IActionResult> Conferir() => Fazer(false, (loja, usuario) => conta.ConferirAsync(loja, usuario, HttpContext.RequestAborted));

        /// <param name="trocarComAssinaturas">A pessoa viu quantas assinaturas continuam na conta de agora e quis trocar mesmo assim.</param>
        [HttpPost("conectar")]
        public Task<IActionResult> Conectar([FromQuery] bool trocarComAssinaturas = false) =>
            Fazer(true, (loja, usuario) => conta.ConectarAsync(loja, usuario, trocarComAssinaturas, HttpContext.RequestAborted));

        [HttpGet("tentativas/{id:guid}")]
        public Task<IActionResult> Tentativa(Guid id) => Fazer(true, (loja, _) => conta.TentativaAsync(loja, id, HttpContext.RequestAborted));

        public static bool PodeTrocar(HttpContext http) => !http.IsSuperAdmin() && RoleCatalog.CanViewUsers(http.GetTipoAcessoEmpresa(), http.GetTipoAcesso(), false);

        private Task<IActionResult> Fazer<T>(bool trocar, Func<Guid, int, Task<T>> acao) => Executar(async () =>
        {
            Response.Headers.CacheControl = "no-store";
            var usuario = HttpContext.GetUserId() ?? throw new PagamentoException(PagamentoCodigos.NaoAutenticado, 401, "Usuário não autenticado.");
            var loja = HttpContext.GetEstabelecimentoId() ?? Guid.Empty;
            if (!await produtos.AtendeAsync(loja, HttpContext.RequestAborted) || !(HttpContext.IsSuperAdmin() || HttpContext.TemPermissao("Configuracoes", "configurar")))
                throw PagamentoException.SemPermissao("Os produtos aparecem na loja que cuida deles.");
            if (trocar && !PodeTrocar(HttpContext)) throw PagamentoException.SemPermissao("Só o dono ou um gerente da loja pode trocar a conta que recebe.");
            return await acao(loja, usuario);
        }, log);
    }
}

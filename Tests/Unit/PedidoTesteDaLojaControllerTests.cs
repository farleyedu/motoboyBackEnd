using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Acesso;
using APIBack.Acompanhamento.Implantacao;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace APIBack.Tests.Unit
{
    public class PedidoTesteDaLojaControllerTests
    {
        private static readonly Guid Loja = Guid.NewGuid();
        private readonly Mock<IImplantacaoService> _servico = new(MockBehavior.Strict);

        private PedidoTesteDaLojaController Criar(Action<HttpContext> entrar)
        {
            var http = new DefaultHttpContext();
            entrar(http);
            return new PedidoTesteDaLojaController(_servico.Object) { ControllerContext = new ControllerContext { HttpContext = http } };
        }

        [Fact]
        public async Task Usa_a_loja_do_token_e_nunca_um_telefone_da_chamada()
        {
            var dto = new PedidoTesteDto(Guid.NewGuid(), 7, "criado", "aceito", false, new List<EtapaPedidoTesteDto>(), false);
            _servico.Setup(s => s.CriarPedidoTesteAsync(Loja, null, 5, It.IsAny<CancellationToken>())).ReturnsAsync(dto);
            var r = await Criar(h => { h.Items["UserId"] = 5; h.Items["EstabelecimentoId"] = Loja; }).Criar();
            Assert.IsType<OkObjectResult>(r);
            _servico.VerifyAll();
        }

        [Fact]
        public async Task Sem_login_ou_sem_loja_nao_chama_o_servico()
        {
            Assert.IsType<UnauthorizedObjectResult>(await Criar(_ => { }).Criar());
            Assert.IsType<BadRequestObjectResult>(await Criar(h => h.Items["UserId"] = 5).Criar());
        }
    }
}

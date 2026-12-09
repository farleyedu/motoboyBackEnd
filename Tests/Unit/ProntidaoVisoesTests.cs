using System;
using System.Linq;
using APIBack.Service;
using Xunit;

namespace APIBack.Tests.Unit
{
    /// <summary>P18: a loja ("Aguardando a Zippy") e a Gestao (detalhe de cada variavel) contam a infraestrutura como um item so.</summary>
    public class ProntidaoVisoesTests
    {
        private static readonly DateTimeOffset Agora = new(2026, 10, 25, 12, 0, 0, TimeSpan.Zero);

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(4)]
        [InlineData(6)]
        public void Loja_e_gestao_mostram_o_mesmo_percentual_e_as_mesmas_pendencias(int variaveisFaltando)
        {
            var dados = ProntidaoRegrasTests.Pronta(d =>
            {
                d.InfraMapsApiKey = variaveisFaltando < 1;
                d.InfraChaveToken = variaveisFaltando < 2;
                d.InfraCardapioBaseUrl = variaveisFaltando < 3;
                d.InfraMetaAppSecret = variaveisFaltando < 4;
                d.InfraMetaVerifyToken = variaveisFaltando < 5;
                d.InfraDeliveryTracking = variaveisFaltando < 6;
                d.Telefone = null; // mais uma pendencia fora da infra, para o percentual nao ficar so em 0 ou 100
            });

            var loja = ProntidaoRegras.Avaliar(dados, false, Agora);
            var gestao = ProntidaoRegras.Avaliar(dados, true, Agora);

            Assert.Equal(loja.Percentual, gestao.Percentual);
            Assert.Equal(loja.PendenciasBloqueantes, gestao.PendenciasBloqueantes);
            Assert.Equal(loja.PodeComecarAOperar, gestao.PodeComecarAOperar);
            Assert.Equal(variaveisFaltando, gestao.Itens.Count(i => i.Grupo == "infra" && i.Status == ProntidaoRegras.Pendente));
            Assert.Equal(variaveisFaltando > 0 ? 1 : 0, loja.Itens.Count(i => i.Grupo == "infra" && i.Status == ProntidaoRegras.Pendente));
        }

        [Fact]
        public void Contagem_conta_a_infra_uma_vez_e_ignora_o_que_nao_se_aplica()
        {
            static ProntidaoItemDto Item(string grupo, string status, bool bloqueia = true) =>
                new("x", grupo, "t", status, bloqueia, "", "", QuemResolve.Loja, new CorrecaoDto());

            var (total, pendentes) = ProntidaoRegras.Contagem(new[]
            {
                Item("infra", ProntidaoRegras.Pendente), Item("infra", ProntidaoRegras.Pendente), Item("infra", ProntidaoRegras.Ok),
                Item("loja", ProntidaoRegras.Pendente), Item("loja", ProntidaoRegras.Ok),
                Item("loja", ProntidaoRegras.NaoSeAplica), Item("loja", ProntidaoRegras.Aviso, bloqueia: false)
            });

            Assert.Equal(3, total);
            Assert.Equal(2, pendentes);
        }
    }
}

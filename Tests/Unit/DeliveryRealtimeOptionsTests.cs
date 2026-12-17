using System;
using APIBack.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace APIBack.Tests.Unit
{
    public class DeliveryRealtimeOptionsTests
    {
        /// <summary>Aba escondida so manda sinal uma vez por minuto: com o padrao de 30 s a conexao caia e refazia o negotiate sem parar.</summary>
        [Fact]
        public void Painel_em_segundo_plano_nao_e_derrubado_entre_dois_sinais()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDeliveryRealtime();
            using var provider = services.BuildServiceProvider();

            var limite = provider.GetRequiredService<IOptions<HubOptions>>().Value.ClientTimeoutInterval;

            Assert.True(limite >= TimeSpan.FromMinutes(2), $"O limite atual e de {limite}.");
        }
    }
}

using System;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;

namespace APIBack.Hubs
{
    public static class DeliveryRealtimeServiceExtensions
    {
        /// <summary>
        /// O padrao do SignalR derruba quem fica 30 s sem dar sinal. O painel em segundo plano nao consegue: o navegador
        /// segura os temporizadores da aba escondida e eles rodam uma vez por minuto. Cada conexao caia em 31 a 46 s e
        /// refazia o negotiate, sem parar. O limite precisa cobrir pelo menos dois desses sinais.
        /// </summary>
        public static readonly TimeSpan TempoSemSinalDoCliente = TimeSpan.FromSeconds(150);

        public static ISignalRServerBuilder AddDeliveryRealtime(this IServiceCollection services) =>
            services.AddSignalR(options => options.ClientTimeoutInterval = TempoSemSinalDoCliente);
    }
}

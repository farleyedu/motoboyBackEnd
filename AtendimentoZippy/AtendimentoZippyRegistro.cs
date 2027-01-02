using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace APIBack.AtendimentoZippy
{
    /// <summary>Venda pelo atendimento: fim em 24 h e conversas por loja. A loja de demonstração, a oferta nova e o fim em 24 h seguem a chave das vendas (ComprasZippy/ChaveDasVendas); cada loja liga o atendimento dela. Já é chamado no Program.cs.</summary>
    public static class AtendimentoZippyRegistro
    {
        public static IServiceCollection AddAtendimentoZippyVendas(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddSingleton<LojaDaZippy>();
            services.AddHostedService<EncerramentoZippyWorker>();
            services.AddScoped<ILinkDaCompra>(s => ActivatorUtilities.CreateInstance<AtendimentoZippyServico>(s));
            return services;
        }
    }
}

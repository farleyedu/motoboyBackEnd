using APIBack.Repository;
using APIBack.Repository.Interface;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace APIBack.ComprasZippy
{
    /// <summary>Venda da Zippy pelo site. Nasce desligada: ComprasZippy:Ligado libera compras e ComprasZippy:Mensagens libera o WhatsApp.</summary>
    public static class ComprasZippyRegistro
    {
        public static IServiceCollection AddComprasZippy(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<ComprasZippyOptions>(configuration.GetSection(ComprasZippyOptions.Secao));
            services.AddScoped<CompraAcesso>();
            services.AddScoped(sp => ActivatorUtilities.CreateInstance<CriacaoDeLoja>(sp, (CrmRepository)sp.GetRequiredService<ICrmRepository>()));
            services.AddScoped<ICriacaoDeLoja>(sp => sp.GetRequiredService<CriacaoDeLoja>());
            services.AddScoped<MensagemZippy>();
            services.AddScoped<IMensagemZippy>(sp => sp.GetRequiredService<MensagemZippy>());
            services.AddScoped<CompraZippyService>();
            services.AddScoped<ICompraZippyService>(sp => sp.GetRequiredService<CompraZippyService>());
            services.AddScoped<CompraConferencia>();
            services.AddHostedService<ConferenciaWorker>();
            return services;
        }
    }
}

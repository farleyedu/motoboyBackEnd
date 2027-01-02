using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace APIBack.Acesso
{
    /// <summary>Link de senha pelo WhatsApp. Nasce desligado: usa a mesma chave das mensagens da venda, ComprasZippy:Mensagens.</summary>
    public static class AcessoRegistro
    {
        public static IServiceCollection AddAcesso(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddScoped<ICarteiroDoLink, CarteiroDoLink>();
            services.AddScoped<IEnvioDoLinkDeSenha, EnvioDoLinkDeSenha>();
            services.AddSingleton<FilaDoLinkDeSenha>();
            services.AddSingleton<IFilaDoLinkDeSenha>(sp => sp.GetRequiredService<FilaDoLinkDeSenha>());
            services.AddHostedService(sp => sp.GetRequiredService<FilaDoLinkDeSenha>());
            return services;
        }
    }
}

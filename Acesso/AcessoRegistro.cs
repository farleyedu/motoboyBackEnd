using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace APIBack.Acesso
{
    /// <summary>Lugar reservado para os serviços de acesso do prompt 4 (venda da Zippy pelo ZippyClick). Já é chamado no Program.cs.</summary>
    public static class AcessoRegistro
    {
        public static IServiceCollection AddAcesso(this IServiceCollection services, IConfiguration configuration) => services;
    }
}

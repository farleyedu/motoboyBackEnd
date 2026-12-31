using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace APIBack.AtendimentoZippy
{
    /// <summary>Lugar reservado para os serviços novos do atendimento, prompt 5 (venda da Zippy pelo ZippyClick). Já é chamado no Program.cs.</summary>
    public static class AtendimentoZippyRegistro
    {
        public static IServiceCollection AddAtendimentoZippyVendas(this IServiceCollection services, IConfiguration configuration) => services;
    }
}

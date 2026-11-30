using System.Collections.Generic;
using F = APIBack.Acompanhamento.Fases.FasesAcompanhamento;

namespace APIBack.Acompanhamento.Implantacao
{
    /// <summary>
    /// Uma acao do "Mais" da ficha. <see cref="Rota"/> e relativa a /api/acompanhamento ({id} = loja); a que comeca com "/" e absoluta.
    /// <see cref="Para"/> so existe nas acoes que sao passagens (a avaliacao vem de GET lojas/{id}/passagens/{para}).
    /// </summary>
    public sealed record AcaoFaseDto(string Chave, string Nome, string Metodo, string Rota, string? Para, IReadOnlyList<string> Campos);

    public static class AcoesPorFase
    {
        private static AcaoFaseDto Passagem(string chave, string nome, string para, params string[] campos) =>
            new(chave, nome, "POST", $"lojas/{{id}}/passagens/{para}", para, campos);

        private static AcaoFaseDto Rota(string chave, string nome, string metodo, string rota, params string[] campos) =>
            new(chave, nome, metodo, rota, null, campos);

        private static readonly AcaoFaseDto Passar = Rota("passar", "Passar", "POST", "lojas/passar", "lojaIds", "paraUsuarioId", "motivo");
        private static readonly AcaoFaseDto Sinalizar = Rota("sinalizar", "Sinalizar", "POST", "lojas/{id}/marcacao", "tipo", "motivo");
        private static readonly AcaoFaseDto PedirCancelamento =
            Rota("pediu_cancelar", "Pediu para cancelar", "POST", "lojas/{id}/passagens/saindo", "motivo", "quando") with { Para = F.Saindo };

        public static readonly IReadOnlyDictionary<string, IReadOnlyList<AcaoFaseDto>> Todas = new Dictionary<string, IReadOnlyList<AcaoFaseDto>>
        {
            [F.Implantacao] = new[]
            {
                Rota("caminho", "Pular ou incluir o teste", "PUT", "lojas/{id}/caminho", "caminho", "motivo"),
                Rota("pausar", "Pausar", "POST", "lojas/{id}/implantacao/pausa", "ate", "motivo"),
                Passar, Sinalizar,
                Passagem("perder", "Perder", F.Perdido, "motivo", "tentarDeNovo"),
            },
            [F.Teste] = new[]
            {
                Passagem("prorrogar", "Prorrogar", F.Teste, "dias", "motivo"),
                Passagem("ativar", "Encerrar e ativar", F.Operando, "plano", "formaPagamento"),
                Passar, Sinalizar,
                // No teste nao ha contrato para cancelar: o pedido de saida e "Perder".
                Passagem("pediu_cancelar", "Pediu para cancelar", F.Perdido, "motivo", "tentarDeNovo"),
            },
            [F.Operando] = new[]
            {
                // O fluxo de assinatura da Gestao: sem "confirmar" mostra a situacao e a previa; a pessoa escolhe cobranca ou cortesia.
                // Loja sem assinatura: POST .../assinatura (criar).
                Rota("plano", "Mudar o plano", "POST", "/api/gestao/estabelecimentos/{estabelecimentoId}/assinatura/alterar",
                    "plano", "periodicidade", "quando", "cortesia", "motivo", "confirmar"),
                Passagem("reimplantar", "Refazer a implantação", F.Implantacao, "motivo"),
                Passar, Sinalizar, PedirCancelamento,
            },
        };
    }
}

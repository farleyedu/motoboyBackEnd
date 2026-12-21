using System.Collections.Generic;
using System.Linq;
using APIBack.DTOs.Atendimento;
using APIBack.DTOs.Cardapio;
using APIBack.Model.Cardapio;

namespace APIBack.Service
{
    /// <summary>
    /// O "Ver mais" do cardapio web: endereco e horarios da loja lidos do que ja esta cadastrado (Configuracoes > Loja e o
    /// horario de atendimento, o mesmo que decide aberta ou fechada). Nada de cadastro proprio do cardapio.
    /// </summary>
    public static class CardapioLojaPublicaRules
    {
        /// <summary>"Rua X, 10 - Centro, Cidade/UF". Partes vazias somem; nulo quando nao ha rua nem cidade.</summary>
        public static string? Endereco(CardapioEstabelecimentoPublico loja)
        {
            var rua = Limpo(loja.Logradouro);
            var numero = Limpo(loja.Numero);
            var bairro = Limpo(loja.Bairro);
            var cidade = Limpo(loja.Cidade);
            var uf = Limpo(loja.Uf)?.ToUpperInvariant();

            var linha = rua == null ? null : numero == null ? rua : $"{rua}, {numero}";
            if (bairro != null) linha = linha == null ? bairro : $"{linha} - {bairro}";
            var local = cidade == null ? null : uf == null ? cidade : $"{cidade}/{uf}";
            if (rua == null && local == null) return null;
            return local == null ? linha : linha == null ? local : $"{linha}, {local}";
        }

        /// <summary>Dias abertos da grade semanal, de domingo a sabado; vazio sem grade ou com horario invalido.</summary>
        public static List<CardapioHorarioPublicoDto> Horarios(HorarioAtendimentoDto? horario)
        {
            if (horario == null || horario.SemHorarioSemanal) return new List<CardapioHorarioPublicoDto>();
            return (horario.Dias ?? new List<HorarioDiaDto>())
                .Where(dia => dia.Dia is >= 0 and <= 6 && HorarioRegras.Hora(dia.Abre).HasValue && HorarioRegras.Hora(dia.Fecha).HasValue)
                .GroupBy(dia => dia.Dia)
                .Select(grupo => grupo.First())
                .OrderBy(dia => dia.Dia)
                .Select(dia => new CardapioHorarioPublicoDto { Dia = dia.Dia, Abre = dia.Abre.Trim(), Fecha = dia.Fecha.Trim() })
                .ToList();
        }

        private static string? Limpo(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    }
}

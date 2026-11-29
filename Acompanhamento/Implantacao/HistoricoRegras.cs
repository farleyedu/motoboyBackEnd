using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using F = APIBack.Acompanhamento.Fases.FasesAcompanhamento;
using G = APIBack.Acompanhamento.Implantacao.GruposHistorico;

namespace APIBack.Acompanhamento.Implantacao
{
    /// <summary>Um fato do historico, pronto para a tela.</summary>
    public sealed record FatoHistoricoDto(string Id, string Titulo, string? Detalhe, string Grupo, DateTimeOffset Em, int? QuemUsuarioId, string? Quem);

    public sealed record PassagemFonte(Guid Id, string Nome, string Status, string? Motivo, string? Dados, decimal? ValorProposta, DateTimeOffset Em, int? UsuarioId);
    public sealed record FaseFonte(long Id, string? De, string Para, string? Motivo, DateTimeOffset Em, int? UsuarioId);
    public sealed record RelacionamentoFonte(long Id, string Tipo, string? Detalhe, DateTimeOffset Em, int? UsuarioId);
    public sealed record NotaFonte(string Id, string Texto, DateTimeOffset Em, int? UsuarioId);
    public sealed record PagamentoFonte(string Id, string Descricao, decimal Valor, DateTimeOffset Em);
    public sealed record EventoFonte(long Id, string Grupo, string Titulo, string? Detalhe, DateTimeOffset Em, int? UsuarioId);

    public sealed class FontesHistorico
    {
        public List<PassagemFonte> Passagens { get; } = new();
        /// <summary>So mudancas de fase sem passagem (as com passagem ja estao em <see cref="Passagens"/>).</summary>
        public List<FaseFonte> Fases { get; } = new();
        public List<RelacionamentoFonte> Relacionamento { get; } = new();
        public List<EventoFonte> Eventos { get; } = new();
        public List<NotaFonte> Notas { get; } = new();
        public List<PagamentoFonte> Pagamentos { get; } = new();
        public Dictionary<int, string> Nomes { get; } = new();
    }

    /// <summary>Junta as fontes num historico limpo: um fato = uma linha, sem codigo cru, valores com "R$".</summary>
    public static class HistoricoRegras
    {
        private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

        private static readonly Dictionary<string, string> Palavras = new(StringComparer.OrdinalIgnoreCase)
        {
            ["conversa"] = "Conversa", ["proposta"] = "Proposta", ["implantacao"] = "Implantação", ["teste"] = "Teste", ["operando"] = "Operando",
            ["saindo"] = "Saindo", ["perdido"] = "Perdido", ["pausa"] = "Em pausa", ["encerrado"] = "Encerrado",
            ["porta_a_porta"] = "Porta a porta", ["indicacao"] = "Indicação", ["instagram"] = "Instagram", ["whatsapp"] = "WhatsApp",
            ["ligacao"] = "Ligação", ["reuniao"] = "Reunião", ["visita"] = "Visita", ["mensagem"] = "Mensagem", ["retorno"] = "Retorno",
            ["presencial"] = "Presencial", ["email"] = "E-mail", ["verbal"] = "De boca", ["assinado"] = "Assinado",
            ["renegociar"] = "Renegociar", ["esfriou"] = "Esfriou", ["mudou_quem_decide"] = "Mudou quem decide",
            ["troca_de_dono"] = "Troca de dono", ["novo_cnpj"] = "Novo CNPJ", ["recomeco"] = "Recomeço",
            ["atencao"] = "Atenção", ["risco_de_saida"] = "Risco de saída", ["nao_incomodar"] = "Não incomodar",
            ["contato_realizado"] = "Contato feito", ["interessado"] = "Interessado", ["negociacao_pendente"] = "Negociação pendente",
            ["aguardando_cliente"] = "Aguardando o cliente", ["sem_resposta"] = "Sem resposta", ["problema_encontrado"] = "Problema encontrado",
            ["cancelado"] = "Cancelado", ["retida"] = "Ficou", ["saiu"] = "Saiu", ["em_negociacao"] = "Em negociação", ["pausada"] = "Em pausa",
        };

        /// <summary>Codigo vira palavra; texto livre fica como esta.</summary>
        public static string? Palavra(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor)) return null;
            var v = valor.Trim();
            if (Palavras.TryGetValue(v, out var p)) return p;
            if (!v.Contains('_') || v.Contains(' ')) return v;
            var texto = v.Replace('_', ' ');
            return char.ToUpper(texto[0], Br) + texto[1..];
        }

        public static string Reais(decimal valor) => "R$ " + valor.ToString("N2", Br);

        private static string? Juntar(params string?[] partes)
        {
            var texto = string.Join(" · ", partes.Where(p => !string.IsNullOrWhiteSpace(p)));
            return texto.Length == 0 ? null : texto;
        }

        public static IReadOnlyList<FatoHistoricoDto> Montar(FontesHistorico f, int limite = 200)
        {
            var fatos = new List<FatoHistoricoDto>();
            void Add(string id, string titulo, string? detalhe, string grupo, DateTimeOffset em, int? usuario) =>
                fatos.Add(new FatoHistoricoDto(id, titulo, detalhe, grupo, em, usuario,
                    usuario is { } u && f.Nomes.TryGetValue(u, out var nome) ? nome : null));

            foreach (var p in f.Passagens) Add($"passagem:{p.Id}", TituloPassagem(p), DetalhePassagem(p), G.Marco, p.Em, p.UsuarioId);

            var temLead = f.Relacionamento.Any(r => r.Tipo == "lead_criado");
            foreach (var m in f.Fases)
            {
                if (m.De == null)
                {
                    if (!temLead) Add($"fase:{m.Id}", "Acompanhamento começou", F.Nome(m.Para), G.Marco, m.Em, m.UsuarioId);
                    continue;
                }
                var titulo = m.Para == F.Teste ? "Teste começou" : m.Para == F.Operando ? "Começou a operar" : $"Passou para {F.Nome(m.Para)}";
                var detalhe = m.Motivo != null && m.Motivo.StartsWith("Situação da loja", StringComparison.Ordinal) ? "Pela situação da loja"
                    : Palavra(m.Motivo);
                Add($"fase:{m.Id}", titulo, detalhe, G.Marco, m.Em, m.UsuarioId);
            }

            foreach (var r in f.Relacionamento)
            {
                var (titulo, detalhe, grupo) = Relacionamento(r, f.Nomes);
                Add($"relacionamento:{r.Id}", titulo, detalhe, grupo, r.Em, r.UsuarioId);
            }

            foreach (var e in f.Eventos) Add($"evento:{e.Id}", e.Titulo, e.Detalhe, e.Grupo, e.Em, e.UsuarioId);
            foreach (var n in f.Notas) Add($"nota:{n.Id}", "Anotação", n.Texto, G.Contato, n.Em, n.UsuarioId);
            foreach (var c in f.Pagamentos) Add($"cobranca:{c.Id}", "Pagamento recebido", Juntar(c.Descricao, Reais(c.Valor)), G.Marco, c.Em, null);

            // O mesmo texto no mesmo minuto e o mesmo fato registrado duas vezes.
            return fatos.GroupBy(x => (x.Titulo, x.Detalhe, x.Em.UtcTicks / TimeSpan.TicksPerMinute))
                .Select(g => g.First())
                .OrderByDescending(x => x.Em).ThenBy(x => x.Id, StringComparer.Ordinal)
                .Take(limite).ToList();
        }

        private static string TituloPassagem(PassagemFonte p) =>
            p.Status == "pendente_aprovacao" ? p.Nome + " (aguardando aprovação)" : p.Nome;

        private static string? DetalhePassagem(PassagemFonte p)
        {
            var d = Json(p.Dados);
            var aceite = Texto(d, "aceite");
            var valor = p.ValorProposta ?? Numero(d, "valorMensal");
            var dias = Numero(d, "dias");
            // O motivo gerado pelo sistema ("aceite verbal") repete o aceite.
            var motivo = p.Motivo != null && p.Motivo.StartsWith("aceite ", StringComparison.Ordinal) ? null : Palavra(p.Motivo);
            return Juntar(
                aceite == null ? null : "Aceite: " + Palavra(aceite),
                valor is > 0 ? Reais(valor.Value) + " por mês" : null,
                dias is > 0 ? $"+{dias:0} dias" : null,
                Palavra(Texto(d, "plano")) is { } plano ? "Plano " + plano : null,
                motivo);
        }

        private static (string Titulo, string? Detalhe, string Grupo) Relacionamento(RelacionamentoFonte r, IReadOnlyDictionary<int, string> nomes)
        {
            var d = Json(r.Detalhe);
            string? Campo(string nome) => Palavra(Texto(d, nome));
            string? Para() => Numero(d, "para") is { } id && nomes.TryGetValue((int)id, out var n) ? "Para " + n : null;
            return r.Tipo switch
            {
                "lead_criado" => ("Lead criado", Juntar(Campo("Origem"), Texto(d, "Decisor") is { } quem ? "Decide: " + quem : null), G.Marco),
                "proximo_passo" => ("Próximo passo marcado", Juntar(Campo("tipo"), Data(Texto(d, "data")), Texto(d, "nota")), G.Contato),
                "passo_concluido" => ("Próximo passo concluído", Juntar(Campo("tipo"), Campo("resultado"), Texto(d, "nota")), G.Contato),
                "marcou" => ("Loja sinalizada", Juntar(Campo("tipo"), Texto(d, "motivo")), G.Contato),
                "desmarcou" => ("Sinal tirado", Juntar(Campo("Tipo"), Texto(d, "motivo")), G.Contato),
                "cobrou_responsavel" => ("Responsável cobrado", Texto(d, "mensagem"), G.Contato),
                "assumiu" => ("Loja assumida", Texto(d, "motivo"), G.Contato),
                "passou" => ("Loja passada", Juntar(Para(), Texto(d, "motivo")), G.Contato),
                "retencao_registrada" => ("Pedido de saída tratado", Juntar(Campo("Resultado"), Campo("Canal")), G.Marco),
                "saida_registrada" => ("Saída registrada", Juntar(Campo("Canal"), Data(Texto(d, "SaidaEm"))), G.Marco),
                _ => (Palavra(r.Tipo) is { } t ? char.ToUpper(t[0], Br) + t[1..] : "Registro", Texto(d, "motivo") ?? Texto(d, "nota"), G.Contato),
            };
        }

        private static string? Data(string? iso) =>
            DateOnly.TryParse(iso, CultureInfo.InvariantCulture, out var d) ? d.ToString("dd/MM", Br) : null;

        private static JsonElement? Json(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            try
            {
                using var doc = JsonDocument.Parse(texto);
                return doc.RootElement.ValueKind == JsonValueKind.Object ? doc.RootElement.Clone() : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static JsonElement? Propriedade(JsonElement? d, string nome)
        {
            if (d is not { } objeto) return null;
            foreach (var p in objeto.EnumerateObject())
                if (string.Equals(p.Name, nome, StringComparison.OrdinalIgnoreCase)) return p.Value;
            return null;
        }

        private static string? Texto(JsonElement? d, string nome) =>
            Propriedade(d, nome) is { ValueKind: JsonValueKind.String } v && !string.IsNullOrWhiteSpace(v.GetString()) ? v.GetString() : null;

        private static decimal? Numero(JsonElement? d, string nome) =>
            Propriedade(d, nome) is { ValueKind: JsonValueKind.Number } v && v.TryGetDecimal(out var n) ? n : null;
    }
}

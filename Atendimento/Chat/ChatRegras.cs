using System;
using System.Collections.Generic;
using System.Linq;

namespace APIBack.Atendimento.Chat;

/// <summary>Quem falou. Mensagem nova traz o tipo gravado; a antiga é deduzida de criada_por (a função SQL chat_autor faz igual).</summary>
public static class AutorDaMensagem
{
    public const string Cliente = "cliente", Humano = "humano", Robo = "robo", Sistema = "sistema", Motoboy = "motoboy";

    public static string Inferir(bool entrada, string? criadaPor)
    {
        if (entrada) return Cliente;
        var nome = (criadaPor ?? string.Empty).Trim().ToLowerInvariant();
        if (nome is "bot" or "robo" or "robô" or "ia" or "assistente" || nome.StartsWith("ia:", StringComparison.Ordinal) || nome.StartsWith("ia_", StringComparison.Ordinal)) return Robo;
        if (nome is "" or "sistema" or "system") return Sistema;
        if (nome == "motoboy" || nome.StartsWith("motoboy ", StringComparison.Ordinal)) return Motoboy;
        return Humano;
    }
}

/// <summary>Uma mensagem, do jeito que a regra da espera precisa.</summary>
public readonly record struct FatoDaConversa(DateTime Em, string Autor, bool Falhou = false)
{
    public bool Entrada => Autor == AutorDaMensagem.Cliente;
}

/// <summary>
/// Desde quando o cliente espera uma pessoa. Regra única; a consulta da fila (<see cref="FilaDoChat"/>) é esta mesma regra em SQL e o teste
/// de integração compara as duas.
/// </summary>
/// <remarks>
/// Só em atendimento humano aberto. Só mensagem HUMANA que não falhou conta como resposta (robô, sistema, aviso e motoboy não contam).
/// Sem resposta humana desde que a conversa chegou à equipe: se o robô transferiu sem dono, a espera é desde a transferência (outra
/// mensagem do cliente não zera o relógio); se alguém assumiu, é a primeira mensagem que nem o robô respondeu, ou a primeira depois.
/// </remarks>
public static class EsperaRegras
{
    public static readonly IReadOnlyCollection<string> StatusHumanos = new[] { "em_andamento", "aguardando_cliente", "aguardando_interno" };

    public static DateTime? AguardandoDesde(string status, DateTime? humanoDesde, bool transferidaSemDono, IEnumerable<FatoDaConversa> mensagens)
    {
        if (!StatusHumanos.Contains(status)) return null;
        var lista = mensagens.OrderBy(m => m.Em).ToList();

        DateTime? ultimaHumana = null;
        foreach (var m in lista)
            if (m.Autor == AutorDaMensagem.Humano && !m.Falhou && (humanoDesde == null || m.Em >= humanoDesde)) ultimaHumana = m.Em;

        // A hora do WhatsApp vem em segundos cheios: uma entrada no mesmo segundo da resposta ainda conta como não respondida.
        if (ultimaHumana is { } resposta) return PrimeiraEntrada(lista, SegundoCheio(resposta));
        if (humanoDesde is not { } desde) return PrimeiraEntrada(lista, DateTime.MinValue);
        if (transferidaSemDono) return desde;

        DateTime? ultimaSaidaAntes = null;
        foreach (var m in lista)
            if (!m.Entrada && !m.Falhou && m.Em < desde) ultimaSaidaAntes = m.Em;
        return PrimeiraEntrada(lista, ultimaSaidaAntes is { } saida ? SegundoCheio(saida) : DateTime.MinValue);
    }

    public static DateTime SegundoCheio(DateTime valor) => new(valor.Ticks - valor.Ticks % TimeSpan.TicksPerSecond, valor.Kind);

    private static DateTime? PrimeiraEntrada(IEnumerable<FatoDaConversa> ordenadas, DateTime aPartir)
    {
        foreach (var m in ordenadas)
            if (m.Entrada && m.Em >= aPartir) return m.Em;
        return null;
    }
}

/// <summary>CONTRATO §4.4: a etapa do pedido, uma regra só. Cancelado e encerrado não têm etapa.</summary>
public static class EtapaDoPedido
{
    public const int Recebido = 0, Preparo = 1, Pronto = 2, NaRua = 3, Entregue = 4;

    /// <param name="status">Chave da API: rascunho, pendente, atribuido, aguardando_motoboy, em_rota, concluido, cancelado, encerrado_auto.</param>
    /// <param name="preparoIfood">awaiting_acceptance, accepted, preparing ou ready; nulo em pedido próprio.</param>
    public static int? Calcular(string status, DateTimeOffset? prontoEm, string? preparoIfood = null, string? situacaoIfood = null)
    {
        switch (status)
        {
            case "cancelado" or "encerrado_auto": return null;
            case "concluido": return Entregue;
            case "em_rota": return NaRua;
        }
        // Pedido do iFood fica "rascunho" aqui por dentro: quem diz a etapa é o iFood.
        if (preparoIfood != null)
        {
            switch (situacaoIfood?.Trim().ToUpperInvariant())
            {
                case "CANCELLED": return null;
                case "CONCLUDED": return Entregue;
                case "DISPATCHED": return NaRua;
            }
            return preparoIfood switch
            {
                "awaiting_acceptance" => Recebido,
                "ready" => Pronto,
                _ => Preparo,
            };
        }
        if (status == "rascunho") return Recebido;
        return prontoEm.HasValue ? Pronto : Preparo;
    }
}

/// <summary>Emoji de reação: um símbolo só, sem texto.</summary>
public static class ReacaoRegras
{
    public const int MaximoDeCaracteres = 32;

    /// <summary>Devolve o emoji limpo, vazio para tirar, ou nulo quando não é um emoji.</summary>
    public static string? Normalizar(string? emoji)
    {
        var valor = emoji?.Trim() ?? string.Empty;
        if (valor.Length == 0) return string.Empty;
        if (valor.Length > MaximoDeCaracteres) return null;
        var elementos = System.Globalization.StringInfo.ParseCombiningCharacters(valor);
        if (elementos.Length != 1) return null;
        foreach (var runa in valor.EnumerateRunes())
        {
            // Emoji "comuns" (❤, ☎, ©) ficam nos símbolos; os demais passam de U+1F000. Letras e pontuação não servem. Dígito só em keycap.
            var valorRuna = runa.Value;
            var keycap = valor.Contains('⃣') && (valorRuna is >= '0' and <= '9' or '#' or '*');
            if (!(keycap || valorRuna >= 0x1F000 || valorRuna is 0x200D or 0xFE0F or 0x20E3 or 0xA9 or 0xAE || valorRuna is >= 0x2190 and <= 0x2BFF or 0x3030 or 0x303D or 0x3297 or 0x3299))
                return null;
        }
        return valor;
    }
}

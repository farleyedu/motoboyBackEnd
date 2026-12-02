using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using APIBack.DTOs.Delivery;
using APIBack.Model.Delivery;
using APIBack.Service;

namespace APIBack.Atendimento.Chat;

/// <summary>Pronto em pedido próprio (CONTRATO §4.3/§4.4): um carimbo, nunca um status. Regras puras.</summary>
public static class ProntoRegras
{
    /// <summary>Marca só enquanto a loja ainda prepara: pendente, atribuído ou aguardando o motoboy aceitar.</summary>
    public static bool PodeMarcar(string status) => status is "pendente" or "atribuido" or "aguardando_motoboy";

    /// <summary>Desmarca enquanto não saiu: nem em rota, nem coletado pelo motoboy.</summary>
    public static bool PodeDesmarcar(string status, bool coletado) => PodeMarcar(status) && !coletado;
}

/// <summary>Endereço novo pedido pelo atendente (PATCH …/endereco).</summary>
public sealed class TrocaDeEnderecoRequest
{
    /// <summary>Versão lida no detalhe do pedido (<c>versao</c>). Obrigatória: sem ela não há como saber se o pedido mudou.</summary>
    public string? Versao { get; set; }
    public string? Rua { get; set; }
    public string? Numero { get; set; }
    public string? Complemento { get; set; }
    public string? Bairro { get; set; }
    public string? Cidade { get; set; }
    public string? Estado { get; set; }
    public string? Cep { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    /// <summary>Confirma a taxa nova depois do 409 TAXA_MUDA.</summary>
    public bool AceitarTaxa { get; set; }
    /// <summary>Confirma endereço fora da área depois do 409 FORA_DA_AREA.</summary>
    public bool AceitarForaDaArea { get; set; }
}

/// <summary>Endereço já validado, pronto para gravar.</summary>
public sealed record EnderecoValidado(string EnderecoEntrega, string Rua, string Numero, string? Complemento, string Bairro, string Cidade,
    string? Estado, string? Cep, double Latitude, double Longitude);

/// <summary>Distância, área e taxa do endereço novo, sempre calculadas aqui (o front nunca soma taxa).</summary>
public sealed record AvaliacaoDeEndereco(decimal TaxaNova, double? DistanciaKm, bool ForaDaArea, decimal? RaioKm);

/// <summary>O que fazer com a taxa: recusar pedindo confirmação, trocar, ou manter (pago ou Pix aberto).</summary>
public sealed record DecisaoDaTaxa(bool PedirConfirmacao, bool TrocaTaxa, string? Aviso);

public static class TrocaDeEnderecoRegras
{
    public const string AvisoTaxaMantida =
        "O pedido já foi pago ou tem cobrança aberta: a taxa e o total ficaram como estavam. Combine a diferença com o cliente.";
    public const string AvisoGanhoDoMotoboy =
        "O motoboy foi avisado da troca. O ganho dele nesta entrega não foi recalculado: confira se a distância mudou muito.";

    /// <summary>Pode trocar o endereço: antes de sair (nem em rota, nem coletado) e só em entrega.</summary>
    public static string? MotivoParaRecusar(string status, bool coletado, bool retirada)
    {
        if (retirada) return "RETIRADA_SEM_ENDERECO";
        if (status is "em_rota" || coletado) return "PEDIDO_JA_SAIU";
        if (status is not ("rascunho" or "pendente" or "atribuido" or "aguardando_motoboy")) return "PEDIDO_ENCERRADO";
        return null;
    }

    public static EnderecoValidado Validar(TrocaDeEnderecoRequest? r)
    {
        if (r == null) throw Invalido("Corpo da requisição obrigatório.");
        var rua = Obrigatorio(r.Rua, "rua", 200);
        var numero = Obrigatorio(r.Numero, "número", 20);
        var bairro = Obrigatorio(r.Bairro, "bairro", 100);
        var cidade = Obrigatorio(r.Cidade, "cidade", 100);
        var complemento = Opcional(r.Complemento, "complemento", 100);
        var estado = Opcional(r.Estado, "estado", 2)?.ToUpperInvariant();
        if (estado != null && (estado.Length != 2 || !estado.All(char.IsLetter))) throw Invalido("Estado deve ter 2 letras (ex.: MG).");
        string? cep = null;
        if (!string.IsNullOrWhiteSpace(r.Cep))
        {
            var digitos = new string(r.Cep.Where(char.IsDigit).ToArray());
            if (digitos.Length != 8) throw Invalido("CEP deve ter 8 dígitos.");
            cep = $"{digitos[..5]}-{digitos[5..]}";
        }
        if (r.Latitude is not { } lat || r.Longitude is not { } lng)
            throw new DeliveryDomainException(422, "COORDENADA_OBRIGATORIA", "Localização obrigatória: busque o endereço ou clique no mapa.");
        if (!double.IsFinite(lat) || lat is < -90 or > 90 || !double.IsFinite(lng) || lng is < -180 or > 180 || (lat == 0 && lng == 0))
            throw new DeliveryDomainException(422, "COORDENADA_OBRIGATORIA", "Localização inválida.");
        // Mesmo texto que a criação do pedido monta (ManualOrderRules), para a rota e a impressão lerem igual.
        var texto = complemento == null ? $"{rua}, {numero} – {bairro}" : $"{rua}, {numero} ({complemento}) – {bairro}";
        return new EnderecoValidado(texto, rua, numero, complemento, bairro, cidade, estado, cep, lat, lng);
    }

    /// <summary>
    /// Taxa pelo mesmo cálculo da criação (<see cref="OrderCoreRules.Evaluate"/> com as zonas, sem taxa informada). Fora da área: além do
    /// raio, ou, sem raio, nenhuma zona ativa cobre a distância.
    /// </summary>
    public static AvaliacaoDeEndereco Avaliar(RestaurantSettingsDto loja, IReadOnlyList<DeliveryZonaDto> zonas, decimal subtotal, double lat, double lng)
    {
        var regras = PedidoOrigem.Rules(PedidoOrigem.Atendente); // só avisos: aqui ninguém é barrado por pedido mínimo ou loja fechada
        var conta = OrderCoreRules.Evaluate(loja, subtotal, lat, lng, regras, feeOverride: null, zonas);
        var raio = loja.RaioEntregaKm is > 0 ? loja.RaioEntregaKm : null;
        var ativas = zonas.Where(z => z.Ativo).ToList();
        var fora = conta.DistanceKm is { } d && (raio is { } r ? d > (double)r : ativas.Count > 0 && OrderCoreRules.ResolveZone(ativas, d) == null);
        return new AvaliacaoDeEndereco(conta.DeliveryFee, conta.DistanceKm, fora, raio);
    }

    public static DecisaoDaTaxa Decidir(decimal taxaAntiga, decimal taxaNova, bool pagoOuPix, bool aceitarTaxa)
    {
        if (decimal.Round(taxaAntiga, 2) == decimal.Round(taxaNova, 2)) return new DecisaoDaTaxa(false, false, null);
        if (!aceitarTaxa) return new DecisaoDaTaxa(true, false, null);
        return pagoOuPix ? new DecisaoDaTaxa(false, false, AvisoTaxaMantida) : new DecisaoDaTaxa(false, true, null);
    }

    private static string Obrigatorio(string? valor, string campo, int max) =>
        Opcional(valor, campo, max) ?? throw Invalido($"Informe {campo}.");

    private static string? Opcional(string? valor, string campo, int max)
    {
        var v = valor?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        if (v.Length > max) throw Invalido($"{char.ToUpperInvariant(campo[0])}{campo[1..]} passa de {max} caracteres.");
        return v;
    }

    private static DeliveryDomainException Invalido(string mensagem) => new(422, "ENDERECO_INVALIDO", mensagem);
}

/// <summary>
/// Versão otimista do pedido para a troca de endereço: muda quando endereço, taxa, valor, status ou motoboy mudam. Calculada sobre o
/// texto que o banco devolve, então o detalhe e o PATCH sempre chegam ao mesmo valor.
/// </summary>
public static class VersaoDoPedido
{
    public static string Calcular(params string?[] campos)
    {
        var texto = string.Join('\u001f', campos.Select(c => c ?? "∅"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texto)), 0, 8).ToLowerInvariant();
    }
}

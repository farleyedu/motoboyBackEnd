namespace APIBack.Mesas.Conta;

// P14: entradas e saídas dos comandos de conta (CONTRATO-API §3.6). Chave = idempotência do mesa_comando (P07).

public sealed record ParteDivisaoReq(string? Rotulo, decimal? Valor, Guid? PessoaId, IReadOnlyList<Guid>? ItemIds);
public sealed record DividirContaRequest(Guid? Chave, Guid? MesaId, int? VersaoMesa, string? Modo, IReadOnlyList<ParteDivisaoReq>? Partes);

public sealed record ParteItemReq(Guid? ComandaId, decimal? Percentual, decimal? Valor);
public sealed record DividirItemRequest(Guid? Chave, Guid? ItemId, int? VersaoMesa, IReadOnlyList<ParteItemReq>? Partes);

public sealed record ContestarDivisaoRequest(Guid? Chave, Guid? ItemId, Guid? ComandaId, string? Motivo);

public sealed record PagarRequest(Guid? Chave, Guid? MesaId, int? VersaoMesa, decimal? Valor, string? Forma, Guid? PessoaId,
    Guid? ComandaId, Guid? ParteId, string? Excedente);

public sealed record PagamentoManualReq(decimal Valor, string? Forma);
public sealed record FecharComandaRequest(Guid? Chave, Guid? ComandaId, Guid? PessoaId, int? VersaoMesa, string? Compartilhados,
    IReadOnlyList<PagamentoManualReq>? Pagamentos, bool? Saiu, bool? Forcar, string? Motivo, string? Excedente);

public sealed record NovaComandaRequest(Guid? Chave, Guid? PessoaId);
public sealed record ReabrirComandaRequest(Guid? Chave, Guid? ComandaId, Guid? PessoaId, int? VersaoMesa, string? Motivo);

public sealed record DescontoRequest(Guid? Chave, Guid? MesaId, int? VersaoMesa, Guid? ComandaId, decimal? Percentual, decimal? Valor, string? Motivo);
public sealed record IsentarTaxaRequest(Guid? Chave, Guid? MesaId, int? VersaoMesa, Guid? ComandaId, string? TaxaId, string? Motivo);
public sealed record TaxaServicoRequest(Guid? Chave, Guid? MesaId, int? VersaoMesa, bool? Ativa, string? Motivo);
public sealed record RolhaRequest(Guid? Chave, Guid? MesaId, int? VersaoMesa, int? Qtd);
public sealed record EstornarRequest(Guid? Chave, Guid? PagamentoId, string? Motivo);

public sealed record EnviarMaquininhaRequest(Guid? Chave, Guid? MesaId, int? VersaoMesa, Guid? ComandaId, decimal? Valor);
public sealed record ConfirmarMaquininhaRequest(Guid? Chave, Guid? CobrancaId, string? Excedente);
public sealed record CancelarMaquininhaRequest(Guid? Chave, Guid? CobrancaId);
public sealed record EntregarDinheiroRequest(Guid? Chave, Guid? GarcomId, decimal? Valor);

// ---- saídas ----

public sealed record ComandoDinheiroDto(Guid EventoId, IReadOnlyDictionary<Guid, int> Versoes);

public sealed record AbateDto(Guid ComandaId, decimal Valor);

public sealed record PagamentoFeitoDto(Guid EventoId, IReadOnlyDictionary<Guid, int> Versoes, Guid? PagamentoId, Guid RecebimentoId,
    decimal Excedente, decimal Credito, decimal Gorjeta, decimal Troco, IReadOnlyList<AbateDto> Abatido, decimal Saldo);

public sealed record DivisaoFeitaDto(Guid EventoId, IReadOnlyDictionary<Guid, int> Versoes, Guid DivisaoId);
public sealed record DivisaoItemDto(Guid EventoId, IReadOnlyDictionary<Guid, int> Versoes, IReadOnlyList<ParteItemFeitaDto> Partes);
public sealed record ParteItemFeitaDto(Guid ComandaId, decimal Percentual, decimal Valor);
public sealed record ContestacaoDto(Guid EventoId, IReadOnlyDictionary<Guid, int> Versoes, Guid ChamadoId);
public sealed record NovaComandaDto(Guid EventoId, IReadOnlyDictionary<Guid, int> Versoes, Guid ComandaId, string Nome);
public sealed record DescontoFeitoDto(Guid EventoId, IReadOnlyDictionary<Guid, int> Versoes, Guid DescontoId);
public sealed record IsencaoFeitaDto(Guid EventoId, IReadOnlyDictionary<Guid, int> Versoes, Guid IsencaoId);
public sealed record EstornoFeitoDto(Guid EventoId, IReadOnlyDictionary<Guid, int> Versoes, Guid EstornoId);
public sealed record MaquininhaEnviadaDto(Guid EventoId, IReadOnlyDictionary<Guid, int> Versoes, Guid CobrancaId, string Provedor);
public sealed record EntregaDinheiroDto(Guid EventoId, IReadOnlyDictionary<Guid, int> Versoes, Guid EntregaId);
public sealed record FechamentoComandaDto(Guid EventoId, IReadOnlyDictionary<Guid, int> Versoes, Guid ComandaId, decimal Total,
    decimal Saldo, int EmPreparo, decimal Excedente, decimal Credito, decimal Gorjeta, decimal Troco, IReadOnlyList<AbateDto> Abatido);

// ---- leitura GET /conta/garcom/{id}/dinheiro ----

public sealed record DinheiroGarcomDto(Guid GarcomId, decimal Recebido, decimal Entregue, decimal EmMaos);

// ---- leitura GET /conta ----

public sealed record TaxaLeituraDto(string Id, string Tipo, string Rotulo, decimal Bruto, decimal Valor, bool Isenta, bool Parcial,
    string? Por, string? Motivo, bool PodeLiberar);

public sealed record ComandaLeituraDto(Guid Id, string Tipo, string Nome, Guid? PessoaId, bool Aberta, bool Fechada, string Situacao,
    decimal Subtotal, decimal Desconto, decimal Taxa, decimal Total, decimal Pago, decimal Abatido, decimal Saldo);

public sealed record ContaDto(Guid SessaoId, Guid MesaId, decimal Subtotal, decimal Desconto, decimal Taxa, decimal Rodizio,
    decimal Total, decimal Pago, decimal Falta, decimal Credito, int Pessoas, int Rolhas,
    IReadOnlyList<TaxaLeituraDto> Taxas, IReadOnlyList<ComandaLeituraDto> PorComanda, string? Divisao);

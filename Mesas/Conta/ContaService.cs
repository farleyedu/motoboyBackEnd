using System.Text.Json;
using System.Text.Json.Nodes;
using APIBack.Mesas.Nucleo;
using APIBack.Mesas.Sessao;
using Dapper;
using Npgsql;

namespace APIBack.Mesas.Conta;

/// <summary>
/// Conta da mesa (P14, CONTRATO-API §3.6): divisão, pagamentos manuais (dinheiro, maquininha, Pix, VR), desconto, isenção de taxa,
/// rolha, estorno, fechar/abrir comanda e a entrega do dinheiro do garçom ao Caixa. O dinheiro é calculado pelo <see cref="ContaRegras"/>;
/// a ponte para o Caixa (pedido salão) e o saldo ao encerrar ficam em <c>Mesas/Ponte</c>. Encerrar/reabrir a mesa são do P07.
/// </summary>
public sealed class ContaService(MesasComandos comandos, NpgsqlDataSource source) : IMesasAcaoExecutor
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ---------------------------------------------------------------- autorização (o gerente aprovou)

    public bool Atende(string comando) => comando is "aplicarDesconto" or "estornar" or "isentarTaxa";

    public async Task<object> Executar(MesasContexto ctx, string comando, JsonElement corpo, Guid chave, CancellationToken ct)
    {
        T Ler<T>() => JsonSerializer.Deserialize<T>(corpo.GetRawText(), MesasComandos.Json)
            ?? throw MesasException.Validacao("Pedido de autorização inválido.");
        return comando switch
        {
            "aplicarDesconto" => await AplicarDescontoAsync(ctx, Ler<DescontoRequest>() with { Chave = chave }, ct),
            "estornar" => await EstornarAsync(ctx, Ler<EstornarRequest>() with { Chave = chave }, ct),
            "isentarTaxa" => await IsentarTaxaAsync(ctx, Ler<IsentarTaxaRequest>() with { Chave = chave }, ct),
            _ => throw MesasException.Validacao("Comando desconhecido.")
        };
    }

    // ---------------------------------------------------------------- leitura

    public async Task<ContaDto> ContaAsync(MesasContexto ctx, Guid? mesaId, CancellationToken ct)
    {
        await using var c = await source.OpenConnectionAsync(ct);
        var id = mesaId ?? throw MesasException.Validacao("Escolha a mesa.");
        var sessaoId = await c.QueryFirstOrDefaultAsync<Guid?>(new CommandDefinition(
            "SELECT sessao_id FROM mesa_estado WHERE mesa_id = @id AND estabelecimento_id = @loja", new { id, loja = ctx.Loja }, cancellationToken: ct));
        if (sessaoId is null) throw MesasException.NaoEncontrado("A mesa não está aberta.");
        var snap = await Snapshot.Ler(c, null, ctx.Loja, sessaoId.Value, await ConfigTaxas(c, ctx.Loja, ct), ct);
        return snap.ParaDto(ctx.Papel);
    }

    private static async Task<JsonObject> ConfigEfetiva(NpgsqlConnection c, NpgsqlTransaction? tx, Guid loja, CancellationToken ct)
    {
        var dados = await c.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT dados::text FROM mesas_config WHERE estabelecimento_id = @loja", new { loja }, tx, cancellationToken: ct));
        return MesasConfigRegras.Efetiva(dados is null ? null : JsonNode.Parse(dados) as JsonObject);
    }

    private static async Task<IReadOnlyList<TaxaCfg>> ConfigTaxas(NpgsqlConnection c, Guid loja, CancellationToken ct) =>
        Snapshot.LerTaxas(await ConfigEfetiva(c, null, loja, ct));

    // ---------------------------------------------------------------- divisão

    public Task<DivisaoFeitaDto> DividirContaAsync(MesasContexto ctx, DividirContaRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "dividirConta", req.Chave, req, async op =>
        {
            var mesaId = req.MesaId ?? throw MesasException.Validacao("Escolha a mesa.");
            var modo = req.Modo;
            if (modo is not ("pessoas" or "itens" or "valor" or "coletivo")) throw MesasException.Validacao("Modo de divisão inválido.");
            await op.ExigirPontoSeGarcom();
            var (sessaoId, mesas, m) = await TravarMesa(op, mesaId, req.VersaoMesa);
            var snap = await Snapshot.Ler(op.C, op.Tx, ctx.Loja, sessaoId, Snapshot.LerTaxas(await op.Config()), op.Ct);
            if (snap.Mesa.Total <= 0) throw EstadoInvalido("A mesa não tem consumo para dividir.");
            if (modo == "valor" && req.Partes is { Count: > 0 })
            {
                var soma = ContaRegras.R2(req.Partes.Sum(p => p.Valor ?? 0m));
                if (Math.Abs(soma - snap.Mesa.Total) > 0.05m)
                    throw MesasException.Validacao($"As partes somam R$ {soma:0.00}, mas a conta é R$ {snap.Mesa.Total:0.00}.");
            }
            var partesJson = JsonSerializer.Serialize(req.Partes ?? new List<ParteDivisaoReq>(), Json);
            await op.C.ExecuteAsync(op.Sql("UPDATE mesa_divisao SET ativa = FALSE WHERE sessao_id = @s AND ativa", new { s = sessaoId }));
            var id = Guid.NewGuid();
            await op.C.ExecuteAsync(op.Sql("""
                INSERT INTO mesa_divisao (id, estabelecimento_id, sessao_id, modo, partes, ativa, por, criado_em)
                VALUES (@id, @loja, @s, @modo, CAST(@partes AS jsonb), TRUE, @por, @agora)
                """, new { id, loja = ctx.Loja, s = sessaoId, modo, partes = partesJson, por = op.AtorNome, agora = op.Agora }));
            await op.TocarTodas(mesas);
            var rotulo = modo switch { "pessoas" => "Por pessoa", "itens" => "Por itens", "valor" => "Por valor", _ => "Pagamento único" };
            var eventoId = await op.Evento("dividirConta", "mesa", m.MesaId, m.Rotulo, depois: $"{rotulo} ({(req.Partes?.Count ?? 0)} partes)",
                mesaId: m.MesaId, sessaoId: sessaoId);
            return new DivisaoFeitaDto(eventoId, op.Versoes, id);
        }, ct);

    public Task<DivisaoItemDto> DividirItemAsync(MesasContexto ctx, DividirItemRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "dividirItem", req.Chave, req, async op =>
        {
            var itemId = req.ItemId ?? throw MesasException.Validacao("Escolha o item.");
            if (req.Partes is not { Count: > 0 }) throw MesasException.Validacao("Escolha com quem dividir.");
            await op.ExigirPontoSeGarcom();
            var it = await op.C.QueryFirstOrDefaultAsync<ItemRow>(op.Sql(
                "SELECT id, sessao_id AS sessaoId, mesa_id AS mesaId, preco, qtd, estado FROM mesa_item WHERE id = @itemId AND estabelecimento_id = @loja",
                new { itemId, loja = ctx.Loja })) ?? throw MesasException.NaoEncontrado("Item não encontrado.");
            if (it.Estado == "cancelado") throw EstadoInvalido("Esse item foi cancelado.");
            var mesas = await op.TravarSessao(it.SessaoId);
            if (mesas.Count == 0) throw EstadoInvalido("A mesa desse item não está aberta.");
            var comandasAbertas = await Comandas(op, it.SessaoId);
            foreach (var pr in req.Partes)
            {
                var cid = pr.ComandaId ?? throw MesasException.Validacao("Escolha a comanda.");
                var cc = comandasAbertas.FirstOrDefault(x => x.Id == cid) ?? throw MesasException.Validacao("Essa comanda não é desta mesa.");
                if (cc.FechadaEm is not null) throw EstadoInvalido($"A conta de {cc.Nome} já foi fechada. Não dá para dividir esse item com ela.");
            }
            var total = ContaRegras.R2(it.Preco * it.Qtd);
            IReadOnlyList<ParteItem> partes;
            try
            {
                partes = ContaRegras.DividirItem(total, req.Partes.Select(p => (p.ComandaId!.Value, p.Percentual, p.Valor)).ToList());
            }
            catch (ContaRegraException ex) { throw ParaMesas(ex); }

            await op.C.ExecuteAsync(op.Sql("DELETE FROM mesa_item_parte WHERE item_id = @id", new { id = it.Id }));
            foreach (var p in partes)
                await op.C.ExecuteAsync(op.Sql("""
                    INSERT INTO mesa_item_parte (id, estabelecimento_id, item_id, comanda_id, percentual, valor)
                    VALUES (@id, @loja, @item, @comanda, @pct, @valor)
                    """, new { id = Guid.NewGuid(), loja = ctx.Loja, item = it.Id, comanda = p.ComandaId, pct = p.Percentual,
                    valor = ContaRegras.R2(total * p.Percentual / 100m) }));
            await op.TocarTodas(mesas);
            var eventoId = await op.Evento("dividirItem", "item", it.Id, null, depois: "Item dividido", mesaId: it.MesaId, sessaoId: it.SessaoId);
            return new DivisaoItemDto(eventoId, op.Versoes,
                partes.Select(p => new ParteItemFeitaDto(p.ComandaId, p.Percentual, ContaRegras.R2(total * p.Percentual / 100m))).ToList());
        }, ct);

    public Task<ContestacaoDto> ContestarDivisaoAsync(MesasContexto ctx, ContestarDivisaoRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "contestarDivisao", req.Chave, req, async op =>
        {
            var itemId = req.ItemId ?? throw MesasException.Validacao("Escolha o item.");
            var comandaId = req.ComandaId ?? throw MesasException.Validacao("Escolha a comanda.");
            var motivo = Texto(req.Motivo, 280, "Motivo") ?? throw new MesasException("EXIGE_MOTIVO", "Diga o que está errado.", 422);
            var it = await op.C.QueryFirstOrDefaultAsync<ItemRow>(op.Sql(
                "SELECT id, sessao_id AS sessaoId, mesa_id AS mesaId, preco, qtd, estado FROM mesa_item WHERE id = @itemId AND estabelecimento_id = @loja",
                new { itemId, loja = ctx.Loja })) ?? throw MesasException.NaoEncontrado("Item não encontrado.");
            var mesas = await op.TravarSessao(it.SessaoId);
            if (mesas.Count == 0) throw EstadoInvalido("A mesa desse item não está aberta.");
            var tem = await op.C.ExecuteScalarAsync<bool>(op.Sql(
                "SELECT EXISTS (SELECT 1 FROM mesa_item_parte WHERE item_id = @i AND comanda_id = @c)", new { i = it.Id, c = comandaId }));
            if (!tem) throw MesasException.Validacao("Essa comanda não tem parte nesse item.");
            var pessoaId = await op.C.QueryFirstOrDefaultAsync<Guid?>(op.Sql("SELECT pessoa_id FROM mesa_comanda WHERE id = @c", new { c = comandaId }));
            var aberto = await op.C.QueryFirstOrDefaultAsync<Guid?>(op.Sql("""
                SELECT id FROM mesa_chamado WHERE sessao_id = @s AND tipo = 'contestacao' AND estado IN ('aberto','a_caminho')
                  AND item_id = @i AND comanda_id = @c LIMIT 1
                """, new { s = it.SessaoId, i = it.Id, c = comandaId }));
            if (aberto is Guid ja) throw JaFeito("O garçom já foi avisado.", new { chamadoId = ja });
            var garcom = await op.C.QueryFirstOrDefaultAsync<Guid?>(op.Sql("SELECT garcom_id FROM mesa_sessao WHERE id = @s", new { s = it.SessaoId }));
            var id = Guid.NewGuid();
            await op.C.ExecuteAsync(op.Sql("""
                INSERT INTO mesa_chamado (id, estabelecimento_id, sessao_id, pessoa_id, tipo, motivo, garcom_id, item_id, comanda_id, criado_por, criado_em)
                VALUES (@id, @loja, @s, @pessoa, 'contestacao', @motivo, @g, @i, @c, @por, @agora)
                """, new { id, loja = ctx.Loja, s = it.SessaoId, pessoa = pessoaId, motivo, g = garcom, i = it.Id, c = comandaId, por = op.AtorNome, agora = op.Agora }));
            await op.TocarTodas(mesas);
            var eventoId = await op.Evento("contestarDivisao", "item", it.Id, null, depois: "Divisão contestada", motivo: motivo, mesaId: it.MesaId, sessaoId: it.SessaoId);
            var loja = ctx.Loja; var mid = it.MesaId;
            op.Avisar(t => t.Aviso(loja, "chamado", id, mid, garcom));
            return new ContestacaoDto(eventoId, op.Versoes, id);
        }, ct);

    // ---------------------------------------------------------------- pagar

    public Task<PagamentoFeitoDto> PagarAsync(MesasContexto ctx, PagarRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "pagar", req.Chave, req, async op =>
        {
            var mesaId = req.MesaId ?? throw MesasException.Validacao("Escolha a mesa.");
            var forma = Forma(req.Forma, ctx.Papel);
            await op.ExigirPontoSeGarcom();
            await op.Autonomia("receber", "recebido", mesaId, null, "Receber pagamento", req);
            var (sessaoId, mesas, _) = await TravarMesa(op, mesaId, req.VersaoMesa);
            var taxas = Snapshot.LerTaxas(await op.Config());
            var snap = await Snapshot.Ler(op.C, op.Tx, ctx.Loja, sessaoId, taxas, op.Ct);
            if (snap.Mesa.Total <= 0) throw EstadoInvalido("Não dá para pagar uma mesa sem conta.");
            Guid? comandaId = req.ComandaId;
            decimal saldoRef;
            if (comandaId is Guid cid)
            {
                var cc = snap.Comandas.FirstOrDefault(x => x.Row.Id == cid) ?? throw MesasException.NaoEncontrado("Comanda não encontrada.");
                if (cc.Row.Fechada) throw JaFeito($"A conta de {cc.Row.Nome} já foi fechada.", null);
                saldoRef = cc.Conta.Saldo;
            }
            else
            {
                if (snap.Mesa.Saldo <= 0.009m) throw JaFeito("A conta já está paga.", null);
                saldoRef = snap.Mesa.Saldo;
            }
            var v = ContaRegras.R2(req.Valor ?? saldoRef);
            if (v <= 0) throw MesasException.Validacao("Informe um valor.");
            var outras = snap.Comandas.Where(x => x.Row.Aberta && !x.Row.Fechada && x.Row.Id != comandaId && x.Conta.Saldo > 0.009m)
                .Select(x => new ComandaSaldo(x.Row.Id, x.Conta.Saldo)).ToList();
            Recebimento rc;
            try { rc = ContaRegras.Receber(new[] { (v, forma) }, saldoRef, req.Excedente, outras); }
            catch (ContaRegraException ex) { throw ParaMesas(ex); }

            var eu = ctx.Papel == MesasPermissoes.PapelGarcom ? await op.MinhaPessoa() : null;
            var (pagamentoId, recebimentoId) = await GravarRecebimento(op, sessaoId, comandaId, req.PessoaId, req.ParteId, rc, "manual", null, eu, forma);
            await op.TocarTodas(mesas);
            var eventoId = await op.Evento("pagar", "mesa", snap.MesaId, "Mesa", depois: $"R$ {v:0.00} em {RotuloForma(forma)}{DescExcedente(rc)}",
                mesaId: snap.MesaId, sessaoId: sessaoId);
            var saldo = (await Snapshot.Ler(op.C, op.Tx, ctx.Loja, sessaoId, taxas, op.Ct)).Mesa.Saldo;
            return new PagamentoFeitoDto(eventoId, op.Versoes, pagamentoId, recebimentoId,
                rc.Excesso, rc.Credito, rc.Gorjeta, rc.Troco, rc.Abatido.Select(a => new AbateDto(a.ComandaId, a.Valor)).ToList(), saldo);
        }, ct);

    // ---------------------------------------------------------------- fechar / reabrir comanda

    public Task<FechamentoComandaDto> FecharComandaAsync(MesasContexto ctx, FecharComandaRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "fecharComanda", req.Chave, req, async op =>
        {
            await op.ExigirPontoSeGarcom();
            var cmd = await AcharComanda(op, ctx.Loja, req.ComandaId, req.PessoaId);
            if (cmd.Tipo != "individual") throw MesasException.Validacao("Só dá para fechar a conta de um cliente. Para a mesa toda, use Pagar e Encerrar.");
            if (cmd.Fechada) throw JaFeito($"A conta de {cmd.Nome} já foi fechada.", null);
            var mesas = await op.TravarSessao(cmd.SessaoId);
            if (mesas.Count == 0) throw EstadoInvalido("A mesa não está aberta.");
            var taxas = Snapshot.LerTaxas(await op.Config());

            if (req.Compartilhados == "mesa")
                await SoltarCompartilhados(op, ctx.Loja, cmd.SessaoId, cmd.Id);

            var snap = await Snapshot.Ler(op.C, op.Tx, ctx.Loja, cmd.SessaoId, taxas, op.Ct);
            var cc = snap.Comandas.First(x => x.Row.Id == cmd.Id);
            var pags = (req.Pagamentos ?? new List<PagamentoManualReq>()).Where(x => x.Valor > 0)
                .Select(x => (ContaRegras.R2(x.Valor), Forma(x.Forma, ctx.Papel))).ToList();
            var outras = snap.Comandas.Where(x => x.Row.Aberta && !x.Row.Fechada && x.Row.Id != cmd.Id && x.Conta.Saldo > 0.009m)
                .Select(x => new ComandaSaldo(x.Row.Id, x.Conta.Saldo)).ToList();
            Recebimento rc;
            try { rc = ContaRegras.Receber(pags, cc.Conta.Saldo, req.Excedente, outras); }
            catch (ContaRegraException ex) { throw ParaMesas(ex); }
            var eu = ctx.Papel == MesasPermissoes.PapelGarcom ? await op.MinhaPessoa() : null;
            _ = await GravarRecebimento(op, cmd.SessaoId, cmd.Id, cmd.PessoaId, null, rc, "manual", null, eu, pags.Count > 0 ? pags[^1].Item2 : "dinheiro");

            var depois = await Snapshot.Ler(op.C, op.Tx, ctx.Loja, cmd.SessaoId, taxas, op.Ct);
            var ccDepois = depois.Comandas.First(x => x.Row.Id == cmd.Id);
            var saldo = ccDepois.Conta.Saldo;
            if (saldo > 0.009m && req.Forcar != true) throw EstadoInvalido($"Falta receber R$ {saldo:0.00} de {cmd.Nome}.");
            if (saldo > 0.009m && ctx.Papel is not (MesasPermissoes.PapelDono or MesasPermissoes.PapelGerente or MesasPermissoes.PapelCaixa))
                throw MesasException.SemPermissao("Fechar a conta com saldo em aberto precisa do gerente.");
            if (saldo < -0.009m) throw MesasException.Validacao($"Recebido mais do que a conta de {cmd.Nome} (R$ {ccDepois.Conta.Total:0.00}).");

            var fechamento = JsonSerializer.Serialize(new
            {
                subtotal = ccDepois.Conta.Subtotal, desconto = ccDepois.Conta.Desconto, taxa = ccDepois.Conta.Taxa,
                total = ccDepois.Conta.Total, compartilhados = req.Compartilhados ?? "pagar"
            }, Json);
            await op.C.ExecuteAsync(op.Sql("""
                UPDATE mesa_comanda SET aberta = FALSE, fechada_em = @agora, fechada_por = @por, fechamento = CAST(@f AS jsonb) WHERE id = @id
                """, new { agora = op.Agora, por = op.AtorNome, f = fechamento, id = cmd.Id }));
            if (req.Saiu == true && cmd.PessoaId is Guid pid)
                await op.C.ExecuteAsync(op.Sql("UPDATE mesa_pessoa SET saiu_em = @agora WHERE id = @pid AND saiu_em IS NULL", new { agora = op.Agora, pid }));
            await op.TocarTodas(mesas);
            var emPreparo = depois.EmPreparo(cmd.Id);
            var eventoId = await op.Evento("fecharComanda", "pessoa", cmd.PessoaId, cmd.Nome,
                depois: $"R$ {ccDepois.Conta.Total:0.00}" + (saldo > 0.009m ? $" (falta R$ {saldo:0.00})" : " pago") + (req.Saiu == true ? " · foi embora" : " · continua na mesa"),
                motivo: Texto(req.Motivo, 280, "Motivo"), mesaId: depois.MesaId, sessaoId: cmd.SessaoId);
            return new FechamentoComandaDto(eventoId, op.Versoes, cmd.Id, ccDepois.Conta.Total, saldo, emPreparo,
                rc.Excesso, rc.Credito, rc.Gorjeta, rc.Troco, rc.Abatido.Select(a => new AbateDto(a.ComandaId, a.Valor)).ToList());
        }, ct);

    public Task<NovaComandaDto> NovaComandaAsync(MesasContexto ctx, NovaComandaRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "novaComanda", req.Chave, req, async op =>
        {
            var pessoaId = req.PessoaId ?? throw MesasException.Validacao("Escolha o cliente.");
            await op.ExigirPontoSeGarcom();
            var pe = await op.C.QueryFirstOrDefaultAsync<PessoaMini>(op.Sql(
                "SELECT id, sessao_id AS sessaoId, nome, saiu_em AS saiuEm FROM mesa_pessoa WHERE id = @pessoaId AND estabelecimento_id = @loja",
                new { pessoaId, loja = ctx.Loja })) ?? throw MesasException.NaoEncontrado("Cliente não encontrado.");
            var mesas = await op.TravarSessao(pe.SessaoId);
            if (mesas.Count == 0) throw EstadoInvalido("A mesa não está aberta.");
            if (pe.SaiuEm is not null) throw EstadoInvalido($"{Primeiro(pe.Nome)} já foi embora. Sente de novo na mesa primeiro.");
            var abertas = (await op.C.QueryAsync<ComandaRow>(op.Sql(
                "SELECT id, tipo, aberta, pessoa_id AS pessoaId, nome, fechada_em AS fechadaEm, fechamento::text AS fechamentoTxt FROM mesa_comanda WHERE pessoa_id = @p",
                new { p = pessoaId }))).ToList();
            if (abertas.FirstOrDefault(x => x.Aberta) is { } ja) throw JaFeito($"{ja.Nome} já tem uma comanda aberta.", new { comandaId = ja.Id });
            var n = abertas.Count + 1;
            var nome = Primeiro(pe.Nome) + (n > 1 ? $" · {n}ª" : "");
            var cadeira = await op.C.QueryFirstOrDefaultAsync<string?>(op.Sql("SELECT cadeira_id FROM mesa_pessoa WHERE id = @p", new { p = pessoaId }));
            var id = Guid.NewGuid();
            await op.C.ExecuteAsync(op.Sql("""
                INSERT INTO mesa_comanda (id, estabelecimento_id, sessao_id, tipo, pessoa_id, nome, ordem, aberta, criado_em)
                VALUES (@id, @loja, @s, 'individual', @pessoa, @nome, @ordem, TRUE, @agora)
                """, new { id, loja = ctx.Loja, s = pe.SessaoId, pessoa = pessoaId, nome, ordem = n, agora = op.Agora }));
            await op.TocarTodas(mesas);
            var eventoId = await op.Evento("novaComanda", "pessoa", pessoaId, pe.Nome, depois: n > 1 ? $"{n}ª comanda" : "Comanda própria",
                mesaId: mesas[0].MesaId, sessaoId: pe.SessaoId);
            return new NovaComandaDto(eventoId, op.Versoes, id, nome);
        }, ct);

    public Task<ComandoDinheiroDto> ReabrirComandaAsync(MesasContexto ctx, ReabrirComandaRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "reabrirComanda", req.Chave, req, async op =>
        {
            SoGerente(ctx);
            var motivo = Texto(req.Motivo, 280, "Motivo") ?? throw new MesasException("EXIGE_MOTIVO", "Diga por que vai reabrir.", 422);
            var cmd = await AcharComanda(op, ctx.Loja, req.ComandaId, req.PessoaId);
            if (!cmd.Fechada) throw JaFeito($"A conta de {cmd.Nome} não está fechada.", null);
            if (cmd.Paga) throw EstadoInvalido($"A conta de {cmd.Nome} já foi paga. Não dá para reabrir.");
            var mesas = await op.TravarSessao(cmd.SessaoId);
            if (mesas.Count == 0) throw EstadoInvalido("A mesa não está aberta.");
            if (cmd.PessoaId is Guid pid)
            {
                var outra = await op.C.QueryFirstOrDefaultAsync<string?>(op.Sql(
                    "SELECT nome FROM mesa_comanda WHERE pessoa_id = @p AND aberta AND id <> @id LIMIT 1", new { p = pid, id = cmd.Id }));
                if (outra is not null) throw EstadoInvalido($"{Primeiro(cmd.Nome)} já tem outra comanda aberta ({outra}).");
            }
            await op.C.ExecuteAsync(op.Sql(
                "UPDATE mesa_comanda SET aberta = TRUE, fechada_em = NULL, fechada_por = NULL, fechamento = NULL WHERE id = @id", new { id = cmd.Id }));
            if (cmd.PessoaId is Guid pid2)
                await op.C.ExecuteAsync(op.Sql("UPDATE mesa_pessoa SET saiu_em = NULL WHERE id = @p AND saiu_em IS NOT NULL", new { p = pid2 }));
            await op.TocarTodas(mesas);
            var eventoId = await op.Evento("reabrirComanda", "pessoa", cmd.PessoaId, cmd.Nome, depois: "Comanda reaberta", motivo: motivo,
                mesaId: mesas[0].MesaId, sessaoId: cmd.SessaoId, ocorrencia: true);
            return new ComandoDinheiroDto(eventoId, op.Versoes);
        }, ct);

    // ---------------------------------------------------------------- desconto, taxa, rolha

    public Task<DescontoFeitoDto> AplicarDescontoAsync(MesasContexto ctx, DescontoRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "aplicarDesconto", req.Chave, req, async op =>
        {
            var mesaId = req.MesaId ?? throw MesasException.Validacao("Escolha a mesa.");
            SemCaixa(ctx, "desconto");
            var motivo = Texto(req.Motivo, 280, "Motivo") ?? throw new MesasException("EXIGE_MOTIVO", "Diga o motivo do desconto.", 422);
            await op.ExigirPontoSeGarcom();
            await op.Autonomia("desconto", motivo, mesaId, null, "Aplicar desconto", req);
            var (sessaoId, mesas, m) = await TravarMesa(op, mesaId, req.VersaoMesa);
            var snap = await Snapshot.Ler(op.C, op.Tx, ctx.Loja, sessaoId, Snapshot.LerTaxas(await op.Config()), op.Ct);
            decimal? pct = req.Percentual, val = req.Valor;
            if (pct is null && val is null) throw MesasException.Validacao("Informe percentual ou valor.");
            if (pct is not null && val is not null) throw MesasException.Validacao("Escolha percentual OU valor.");
            if (pct is { } p && (p <= 0 || p > 1)) throw MesasException.Validacao("Percentual entre 0 e 1 (0,1 = 10%).");
            if (val is { } vv && (vv <= 0 || vv > snap.Mesa.Subtotal)) throw MesasException.Validacao("Valor do desconto maior que a conta.");
            var id = Guid.NewGuid();
            await op.C.ExecuteAsync(op.Sql("""
                INSERT INTO mesa_desconto (id, estabelecimento_id, sessao_id, comanda_id, percentual, valor, por, motivo, criado_em)
                VALUES (@id, @loja, @s, @comanda, @pct, @valor, @por, @motivo, @agora)
                """, new { id, loja = ctx.Loja, s = sessaoId, comanda = req.ComandaId, pct, valor = val, por = op.AtorNome, motivo, agora = op.Agora }));
            await op.TocarTodas(mesas);
            var eventoId = await op.Evento("aplicarDesconto", "mesa", m.MesaId, m.Rotulo,
                depois: pct is { } pp ? $"{Math.Round(pp * 100)}%" : $"R$ {val:0.00}", motivo: motivo, mesaId: m.MesaId, sessaoId: sessaoId, ocorrencia: true);
            return new DescontoFeitoDto(eventoId, op.Versoes, id);
        }, ct);

    public Task<IsencaoFeitaDto> IsentarTaxaAsync(MesasContexto ctx, IsentarTaxaRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "isentarTaxa", req.Chave, req, async op =>
        {
            var mesaId = req.MesaId ?? throw MesasException.Validacao("Escolha a mesa.");
            var taxaId = req.TaxaId ?? throw MesasException.Validacao("Escolha a taxa.");
            var motivo = Texto(req.Motivo, 280, "Motivo") ?? throw new MesasException("EXIGE_MOTIVO", "Diga o motivo.", 422);
            var taxas = Snapshot.LerTaxas(await op.Config());
            var t = taxas.FirstOrDefault(x => x.Id == taxaId) ?? throw MesasException.NaoEncontrado("Taxa não encontrada.");
            var podeGarcom = t.QuemLibera == "garcom";
            if (ctx.Papel == MesasPermissoes.PapelGarcom && !podeGarcom)
                await op.Autonomia("taxa", null, mesaId, null, $"Liberar {t.Rotulo.ToLowerInvariant()}", req); // sem permissão própria → pede gerente via regra
            else if (ctx.Papel == MesasPermissoes.PapelGarcom)
                await op.Autonomia("taxa", motivo, mesaId, null, $"Liberar {t.Rotulo.ToLowerInvariant()}", req);
            else if (ctx.Papel == MesasPermissoes.PapelCaixa)
                throw MesasException.SemPermissao($"Só o gerente libera {t.Rotulo.ToLowerInvariant()}.");
            await op.ExigirPontoSeGarcom();
            var (sessaoId, mesas, m) = await TravarMesa(op, mesaId, req.VersaoMesa);
            var ja = await op.C.ExecuteScalarAsync<bool>(op.Sql("""
                SELECT EXISTS (SELECT 1 FROM mesa_isencao WHERE sessao_id = @s AND taxa_id = @t
                   AND COALESCE(comanda_id, '00000000-0000-0000-0000-000000000000'::uuid) = COALESCE(@comanda, '00000000-0000-0000-0000-000000000000'::uuid))
                """, new { s = sessaoId, t = taxaId, comanda = req.ComandaId }));
            if (ja) throw JaFeito($"{t.Rotulo} já foi liberada.", null);
            var id = Guid.NewGuid();
            await op.C.ExecuteAsync(op.Sql("""
                INSERT INTO mesa_isencao (id, estabelecimento_id, sessao_id, comanda_id, taxa_id, rotulo, motivo, por, criado_em)
                VALUES (@id, @loja, @s, @comanda, @t, @rotulo, @motivo, @por, @agora)
                """, new { id, loja = ctx.Loja, s = sessaoId, comanda = req.ComandaId, t = taxaId, rotulo = t.Rotulo, motivo, por = op.AtorNome, agora = op.Agora }));
            await op.TocarTodas(mesas);
            var eventoId = await op.Evento("isentarTaxa", "mesa", m.MesaId, m.Rotulo, antes: t.Rotulo, depois: "Liberada", motivo: motivo,
                mesaId: m.MesaId, sessaoId: sessaoId);
            return new IsencaoFeitaDto(eventoId, op.Versoes, id);
        }, ct);

    public Task<ComandoDinheiroDto> TaxaServicoAsync(MesasContexto ctx, TaxaServicoRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "taxaServico", req.Chave, req, async op =>
        {
            var mesaId = req.MesaId ?? throw MesasException.Validacao("Escolha a mesa.");
            var ativa = req.Ativa ?? true;
            var taxas = Snapshot.LerTaxas(await op.Config());
            var t = taxas.FirstOrDefault(x => x.Tipo == "servico");
            if (t is null) throw MesasException.NaoEncontrado("Esta loja não cobra serviço.");
            if (ctx.Papel == MesasPermissoes.PapelGarcom && t.QuemLibera != "garcom")
                await op.Autonomia("taxa", req.Motivo, mesaId, null, "Tirar o serviço", req);
            else if (ctx.Papel == MesasPermissoes.PapelCaixa) throw MesasException.SemPermissao("Só o gerente tira o serviço.");
            await op.ExigirPontoSeGarcom();
            var (sessaoId, mesas, m) = await TravarMesa(op, mesaId, req.VersaoMesa);
            if (ativa)
                await op.C.ExecuteAsync(op.Sql("DELETE FROM mesa_isencao WHERE sessao_id = @s AND taxa_id = @t AND comanda_id IS NULL", new { s = sessaoId, t = t.Id }));
            else
            {
                var ja = await op.C.ExecuteScalarAsync<bool>(op.Sql(
                    "SELECT EXISTS (SELECT 1 FROM mesa_isencao WHERE sessao_id = @s AND taxa_id = @t AND comanda_id IS NULL)", new { s = sessaoId, t = t.Id }));
                if (!ja)
                    await op.C.ExecuteAsync(op.Sql("""
                        INSERT INTO mesa_isencao (id, estabelecimento_id, sessao_id, comanda_id, taxa_id, rotulo, motivo, por, criado_em)
                        VALUES (@id, @loja, @s, NULL, @t, @rotulo, @motivo, @por, @agora)
                        """, new { id = Guid.NewGuid(), loja = ctx.Loja, s = sessaoId, t = t.Id, rotulo = t.Rotulo,
                        motivo = Texto(req.Motivo, 280, "Motivo") ?? "Serviço retirado", por = op.AtorNome, agora = op.Agora }));
            }
            await op.TocarTodas(mesas);
            var eventoId = await op.Evento("taxaServico", "mesa", m.MesaId, m.Rotulo, depois: ativa ? "Serviço cobrado" : "Serviço retirado",
                mesaId: m.MesaId, sessaoId: sessaoId);
            return new ComandoDinheiroDto(eventoId, op.Versoes);
        }, ct);

    public Task<ComandoDinheiroDto> RegistrarRolhaAsync(MesasContexto ctx, RolhaRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "registrarRolha", req.Chave, req, async op =>
        {
            var mesaId = req.MesaId ?? throw MesasException.Validacao("Escolha a mesa.");
            var qtd = Math.Max(0, req.Qtd ?? 0);
            await op.ExigirPontoSeGarcom();
            var (sessaoId, mesas, m) = await TravarMesa(op, mesaId, req.VersaoMesa);
            await op.C.ExecuteAsync(op.Sql("UPDATE mesa_sessao SET rolhas = @qtd WHERE id = @s", new { qtd = (short)Math.Min(qtd, short.MaxValue), s = sessaoId }));
            await op.TocarTodas(mesas);
            var eventoId = await op.Evento("registrarRolha", "mesa", m.MesaId, m.Rotulo, depois: $"{qtd} garrafas", mesaId: m.MesaId, sessaoId: sessaoId);
            return new ComandoDinheiroDto(eventoId, op.Versoes);
        }, ct);

    // ---------------------------------------------------------------- estorno

    public Task<EstornoFeitoDto> EstornarAsync(MesasContexto ctx, EstornarRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "estornar", req.Chave, req, async op =>
        {
            var pagamentoId = req.PagamentoId ?? throw MesasException.Validacao("Escolha o pagamento.");
            SemCaixa(ctx, "estorno");
            var motivo = Texto(req.Motivo, 280, "Motivo") ?? throw new MesasException("EXIGE_MOTIVO", "Diga o motivo do estorno.", 422);
            var pg = await op.C.QueryFirstOrDefaultAsync<PagamentoRow>(op.Sql("""
                SELECT id, sessao_id AS sessaoId, comanda_id AS comandaId, valor, forma, recebimento_id AS recebimentoId, estorna_id AS estornaId
                  FROM mesa_pagamento WHERE id = @id AND estabelecimento_id = @loja
                """, new { id = pagamentoId, loja = ctx.Loja })) ?? throw MesasException.NaoEncontrado("Pagamento não encontrado.");
            if (pg.EstornaId is not null) throw MesasException.Validacao("Isso já é uma linha de estorno.");
            var mesas = await op.TravarSessao(pg.SessaoId);
            await op.Autonomia("estorno", motivo, mesas.Count > 0 ? mesas[0].MesaId : null, pg.SessaoId, "Estornar pagamento", req);
            var jaEstornado = await op.C.ExecuteScalarAsync<bool>(op.Sql(
                "SELECT EXISTS (SELECT 1 FROM mesa_pagamento WHERE estorna_id = @id)", new { id = pagamentoId }));
            if (jaEstornado) throw JaFeito("Esse pagamento já foi estornado.", null);
            var id = Guid.NewGuid();
            await op.C.ExecuteAsync(op.Sql("""
                INSERT INTO mesa_pagamento (id, estabelecimento_id, sessao_id, comanda_id, forma, valor, recebimento_id, recebido_por, origem, estorna_id, motivo, quando)
                VALUES (@id, @loja, @s, @comanda, @forma, @valor, @rec, @por, 'manual', @estorna, @motivo, @agora)
                """, new { id, loja = ctx.Loja, s = pg.SessaoId, comanda = pg.ComandaId, forma = pg.Forma, valor = pg.Valor,
                rec = pg.RecebimentoId, por = op.AtorNome, estorna = pagamentoId, motivo, agora = op.Agora }));
            // Desfaz o crédito (pagar a mais) que saiu do mesmo recebimento.
            await op.C.ExecuteAsync(op.Sql("UPDATE mesa_credito SET estornado = TRUE WHERE recebimento_id = @rec AND NOT estornado", new { rec = pg.RecebimentoId }));
            if (mesas.Count > 0) await op.TocarTodas(mesas);
            var eventoId = await op.Evento("estornar", "pagamento", pagamentoId, $"R$ {pg.Valor:0.00}", motivo: motivo,
                mesaId: mesas.Count > 0 ? mesas[0].MesaId : null, sessaoId: pg.SessaoId, ocorrencia: true);
            return new EstornoFeitoDto(eventoId, op.Versoes, id);
        }, ct);

    // ---------------------------------------------------------------- maquininha

    public Task<MaquininhaEnviadaDto> EnviarMaquininhaAsync(MesasContexto ctx, EnviarMaquininhaRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "enviarMaquininha", req.Chave, req, async op =>
        {
            var mesaId = req.MesaId ?? throw MesasException.Validacao("Escolha a mesa.");
            var v = ContaRegras.R2(req.Valor ?? 0m);
            if (v <= 0) throw MesasException.Validacao("Informe um valor.");
            var provedor = (await op.ConfigTexto("maquininha.provedor")) ?? throw MesasException.Validacao("Configure a maquininha em Configurações.");
            await op.ExigirPontoSeGarcom();
            var (sessaoId, mesas, m) = await TravarMesa(op, mesaId, req.VersaoMesa);
            var ja = await op.C.QueryFirstOrDefaultAsync<decimal?>(op.Sql("""
                SELECT valor FROM mesa_cobranca_maquininha WHERE sessao_id = @s AND comanda_id IS NOT DISTINCT FROM @comanda AND estado = 'aguardando_maquininha' LIMIT 1
                """, new { s = sessaoId, comanda = req.ComandaId }));
            if (ja is decimal esperando) throw JaFeito($"Já tem R$ {esperando:0.00} esperando na maquininha.", null);
            var id = Guid.NewGuid();
            await op.C.ExecuteAsync(op.Sql("""
                INSERT INTO mesa_cobranca_maquininha (id, estabelecimento_id, sessao_id, comanda_id, valor, provedor, estado, por, criado_em, atualizado_em)
                VALUES (@id, @loja, @s, @comanda, @valor, @prov, 'aguardando_maquininha', @por, @agora, @agora)
                """, new { id, loja = ctx.Loja, s = sessaoId, comanda = req.ComandaId, valor = v, prov = provedor, por = op.AtorNome, agora = op.Agora }));
            await op.TocarTodas(mesas);
            var eventoId = await op.Evento("enviarMaquininha", "mesa", m.MesaId, m.Rotulo, depois: $"R$ {v:0.00} na maquininha", mesaId: m.MesaId, sessaoId: sessaoId);
            return new MaquininhaEnviadaDto(eventoId, op.Versoes, id, provedor);
        }, ct);

    public Task<PagamentoFeitoDto> ConfirmarMaquininhaAsync(MesasContexto ctx, ConfirmarMaquininhaRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "confirmarMaquininha", req.Chave, req, async op =>
        {
            var cobrancaId = req.CobrancaId ?? throw MesasException.Validacao("Escolha a cobrança.");
            await op.ExigirPontoSeGarcom();
            var cb = await op.C.QueryFirstOrDefaultAsync<CobrancaRow>(op.Sql("""
                SELECT id, sessao_id AS sessaoId, comanda_id AS comandaId, valor, provedor, estado, excedente
                  FROM mesa_cobranca_maquininha WHERE id = @id AND estabelecimento_id = @loja
                """, new { id = cobrancaId, loja = ctx.Loja })) ?? throw MesasException.NaoEncontrado("Cobrança não encontrada.");
            if (cb.Estado != "aguardando_maquininha") throw JaFeito($"Essa cobrança já está {(cb.Estado == "paga" ? "paga" : "cancelada")}.", null);
            var mesas = await op.TravarSessao(cb.SessaoId);
            if (mesas.Count == 0) throw EstadoInvalido("A mesa não está aberta.");
            var taxas = Snapshot.LerTaxas(await op.Config());
            var snap = await Snapshot.Ler(op.C, op.Tx, ctx.Loja, cb.SessaoId, taxas, op.Ct);
            decimal saldoRef = cb.ComandaId is Guid cid
                ? snap.Comandas.FirstOrDefault(x => x.Row.Id == cid)?.Conta.Saldo ?? snap.Mesa.Saldo
                : snap.Mesa.Saldo;
            var outras = snap.Comandas.Where(x => x.Row.Aberta && !x.Row.Fechada && x.Row.Id != cb.ComandaId && x.Conta.Saldo > 0.009m)
                .Select(x => new ComandaSaldo(x.Row.Id, x.Conta.Saldo)).ToList();
            Recebimento rc;
            try { rc = ContaRegras.Receber(new[] { (cb.Valor, "cartao") }, saldoRef, req.Excedente ?? cb.Excedente, outras); }
            catch (ContaRegraException ex) { throw ParaMesas(ex); }
            var eu = ctx.Papel == MesasPermissoes.PapelGarcom ? await op.MinhaPessoa() : null;
            var (pagamentoId, recebimentoId) = await GravarRecebimento(op, cb.SessaoId, cb.ComandaId, null, null, rc, "maquininha", cb.Provedor, eu, "cartao");
            await op.C.ExecuteAsync(op.Sql(
                "UPDATE mesa_cobranca_maquininha SET estado = 'paga', pagamento_id = @pg, atualizado_em = @agora WHERE id = @id",
                new { pg = pagamentoId, agora = op.Agora, id = cb.Id }));
            await op.TocarTodas(mesas);
            var eventoId = await op.Evento("confirmarMaquininha", "mesa", snap.MesaId, "Mesa", depois: $"R$ {cb.Valor:0.00} passou na maquininha{DescExcedente(rc)}",
                mesaId: snap.MesaId, sessaoId: cb.SessaoId);
            var saldo = (await Snapshot.Ler(op.C, op.Tx, ctx.Loja, cb.SessaoId, taxas, op.Ct)).Mesa.Saldo;
            return new PagamentoFeitoDto(eventoId, op.Versoes, pagamentoId, recebimentoId,
                rc.Excesso, rc.Credito, rc.Gorjeta, rc.Troco, rc.Abatido.Select(a => new AbateDto(a.ComandaId, a.Valor)).ToList(), saldo);
        }, ct);

    public Task<ComandoDinheiroDto> CancelarMaquininhaAsync(MesasContexto ctx, CancelarMaquininhaRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "cancelarMaquininha", req.Chave, req, async op =>
        {
            var cobrancaId = req.CobrancaId ?? throw MesasException.Validacao("Escolha a cobrança.");
            await op.ExigirPontoSeGarcom();
            var cb = await op.C.QueryFirstOrDefaultAsync<CobrancaRow>(op.Sql(
                "SELECT id, sessao_id AS sessaoId, comanda_id AS comandaId, valor, provedor, estado, excedente FROM mesa_cobranca_maquininha WHERE id = @id AND estabelecimento_id = @loja",
                new { id = cobrancaId, loja = ctx.Loja })) ?? throw MesasException.NaoEncontrado("Cobrança não encontrada.");
            if (cb.Estado != "aguardando_maquininha") throw JaFeito($"Essa cobrança já está {(cb.Estado == "paga" ? "paga" : "cancelada")}.", null);
            var mesas = await op.TravarSessao(cb.SessaoId);
            await op.C.ExecuteAsync(op.Sql("UPDATE mesa_cobranca_maquininha SET estado = 'cancelada', atualizado_em = @agora WHERE id = @id", new { agora = op.Agora, id = cb.Id }));
            if (mesas.Count > 0) await op.TocarTodas(mesas);
            var eventoId = await op.Evento("cancelarMaquininha", "mesa", mesas.Count > 0 ? mesas[0].MesaId : null, "Mesa",
                depois: $"R$ {cb.Valor:0.00} cancelado na maquininha", mesaId: mesas.Count > 0 ? mesas[0].MesaId : null, sessaoId: cb.SessaoId);
            return new ComandoDinheiroDto(eventoId, op.Versoes);
        }, ct);

    // ---------------------------------------------------------------- entrega do dinheiro ao caixa

    // A mesma conta serve à leitura e ao limite da entrega: o garçom vê exatamente o que pode entregar.
    private const string SqlEmMaos = """
        SELECT COALESCE((
            SELECT SUM(p.valor) FROM mesa_pagamento p
             WHERE p.estabelecimento_id = @loja AND p.garcom_id = @g AND p.forma = 'dinheiro' AND p.estorna_id IS NULL
               AND NOT EXISTS (SELECT 1 FROM mesa_pagamento e WHERE e.estorna_id = p.id)
        ), 0) - COALESCE((
            SELECT SUM(valor) FROM mesa_entrega_caixa WHERE estabelecimento_id = @loja AND garcom_id = @g
        ), 0)
        """;

    /// <summary>
    /// Dinheiro com o garçom (CONTRATO-API §4.1). <c>EmMaos</c> é tudo o que falta entregar, mesmo de outro dia; <c>Entregue</c> é o de hoje
    /// (dia da loja) e <c>Recebido</c> = em mãos + entregue hoje, para a conta sempre fechar. O garçom só vê o próprio.
    /// </summary>
    public async Task<DinheiroGarcomDto> DinheiroGarcomAsync(MesasContexto ctx, Guid garcomId, CancellationToken ct)
    {
        await using var c = await source.OpenConnectionAsync(ct);
        await MesasEscopo.ExigirProprio(c, null, ctx, garcomId, "Você só vê o seu dinheiro.", ct);
        // Uma consulta só, para uma entrega no meio da leitura não separar os dois valores.
        var d = await c.QueryFirstOrDefaultAsync<(decimal EmMaos, decimal Entregue)?>(new CommandDefinition($"""
            SELECT ({SqlEmMaos}) AS EmMaos,
                   COALESCE((SELECT SUM(e.valor) FROM mesa_entrega_caixa e
                              WHERE e.estabelecimento_id = @loja AND e.garcom_id = @g
                                AND (e.criado_em AT TIME ZONE l.tz)::date = (NOW() AT TIME ZONE l.tz)::date), 0) AS Entregue
              FROM gestao_pessoas g
              JOIN (SELECT id, COALESCE(NULLIF(timezone_iana, ''), 'America/Sao_Paulo') AS tz FROM estabelecimentos) l ON l.id = g.estabelecimento_id
             WHERE g.id = @g AND g.estabelecimento_id = @loja
            """, new { loja = ctx.Loja, g = garcomId }, cancellationToken: ct));
        if (d is null) throw MesasException.NaoEncontrado("Garçom não encontrado.");
        var (emMaos, entregue) = d.Value;
        return new DinheiroGarcomDto(garcomId, emMaos + entregue, entregue, emMaos);
    }

    public Task<EntregaDinheiroDto> EntregarDinheiroCaixaAsync(MesasContexto ctx, EntregarDinheiroRequest req, CancellationToken ct) =>
        comandos.Executar(ctx, "entregarDinheiroCaixa", req.Chave, req, async op =>
        {
            var garcomId = req.GarcomId ?? throw MesasException.Validacao("Escolha o garçom.");
            await MesasEscopo.ExigirProprio(op.C, op.Tx, ctx, garcomId, "Cada garçom entrega o próprio dinheiro.", op.Ct);
            var v = ContaRegras.R2(req.Valor ?? 0m);
            if (v <= 0) throw MesasException.Validacao("Informe um valor.");
            // Dinheiro em mãos do garçom = pagamentos em dinheiro (live) que ele recebeu e ainda não entregou.
            var emMaos = await op.C.ExecuteScalarAsync<decimal>(op.Sql(SqlEmMaos, new { loja = ctx.Loja, g = garcomId }));
            if (v > emMaos + 0.009m) throw MesasException.Validacao($"O garçom está com R$ {emMaos:0.00} em mãos.");
            var id = Guid.NewGuid();
            await op.C.ExecuteAsync(op.Sql("""
                INSERT INTO mesa_entrega_caixa (id, estabelecimento_id, garcom_id, valor, por, conferida, criado_em)
                VALUES (@id, @loja, @g, @valor, @por, FALSE, @agora)
                """, new { id, loja = ctx.Loja, g = garcomId, valor = v, por = op.AtorNome, agora = op.Agora }));
            var eventoId = await op.Evento("entregarDinheiroCaixa", "garcom", garcomId, "Garçom", depois: $"Entregou R$ {v:0.00} ao Caixa");
            return new EntregaDinheiroDto(eventoId, op.Versoes, id);
        }, ct);

    // ================================================================ helpers

    private async Task<(Guid SessaoId, IReadOnlyList<MesaTravada> Mesas, MesaTravada Mesa)> TravarMesa(MesasOperacao op, Guid mesaId, int? versao)
    {
        var sessaoId = await op.C.QueryFirstOrDefaultAsync<Guid?>(op.Sql(
            "SELECT sessao_id FROM mesa_estado WHERE mesa_id = @m AND estabelecimento_id = @loja", new { m = mesaId, loja = op.Ctx.Loja }));
        if (sessaoId is null) throw EstadoInvalido("A mesa não está aberta.");
        var mesas = await op.TravarSessao(sessaoId.Value);
        if (mesas.Count == 0) throw EstadoInvalido("A mesa não está aberta.");
        var m = mesas.FirstOrDefault(x => x.MesaId == mesaId) ?? mesas[0];
        if (versao is not null) await op.ConferirVersao(m, versao);
        return (sessaoId.Value, mesas, m);
    }

    private static async Task<IReadOnlyList<ComandaRow>> Comandas(MesasOperacao op, Guid sessaoId) =>
        (await op.C.QueryAsync<ComandaRow>(op.Sql(
            "SELECT id, tipo, aberta, pessoa_id AS pessoaId, nome, fechada_em AS fechadaEm, fechamento::text AS fechamentoTxt FROM mesa_comanda WHERE sessao_id = @s",
            new { s = sessaoId }))).ToList();

    private static async Task<ComandaAchada> AcharComanda(MesasOperacao op, Guid loja, Guid? comandaId, Guid? pessoaId)
    {
        ComandaRow? c = null;
        if (comandaId is Guid cid)
            c = await op.C.QueryFirstOrDefaultAsync<ComandaRow>(op.Sql(
                "SELECT id, sessao_id AS sessaoId, tipo, aberta, pessoa_id AS pessoaId, nome, fechada_em AS fechadaEm, fechamento::text AS fechamentoTxt FROM mesa_comanda WHERE id = @id AND estabelecimento_id = @loja",
                new { id = cid, loja }));
        else if (pessoaId is Guid pid)
            c = await op.C.QueryFirstOrDefaultAsync<ComandaRow>(op.Sql("""
                SELECT id, sessao_id AS sessaoId, tipo, aberta, pessoa_id AS pessoaId, nome, fechada_em AS fechadaEm, fechamento::text AS fechamentoTxt
                  FROM mesa_comanda WHERE pessoa_id = @p AND estabelecimento_id = @loja ORDER BY aberta DESC, ordem DESC LIMIT 1
                """, new { p = pid, loja }));
        if (c is null) throw MesasException.NaoEncontrado("Esse cliente não tem comanda.");
        return new ComandaAchada(c.Id, c.SessaoId, c.Tipo, c.Aberta, c.PessoaId, c.Nome, c.FechadaEm is not null, c.FechamentoTxt is not null);
    }

    private static async Task SoltarCompartilhados(MesasOperacao op, Guid loja, Guid sessaoId, Guid comandaId)
    {
        // Itens compartilhados desta comanda passam às outras abertas (ou à coletiva); mantém as frações já fechadas.
        var itens = (await op.C.QueryAsync<Guid>(op.Sql("""
            SELECT ip.item_id FROM mesa_item_parte ip WHERE ip.comanda_id = @c
              AND (SELECT COUNT(*) FROM mesa_item_parte x WHERE x.item_id = ip.item_id) > 1
            """, new { c = comandaId }))).ToList();
        if (itens.Count == 0) return;
        var coletiva = await op.C.ExecuteScalarAsync<Guid?>(op.Sql("SELECT id FROM mesa_comanda WHERE sessao_id = @s AND tipo = 'coletiva'", new { s = sessaoId }));
        foreach (var itemId in itens)
        {
            var partes = (await op.C.QueryAsync<(Guid ComandaId, decimal Percentual, bool Fechada)>(op.Sql("""
                SELECT ip.comanda_id AS ComandaId, ip.percentual AS Percentual, (c.fechada_em IS NOT NULL) AS Fechada
                  FROM mesa_item_parte ip JOIN mesa_comanda c ON c.id = ip.comanda_id WHERE ip.item_id = @i
                """, new { i = itemId }))).ToList();
            var fechadas = partes.Where(p => p.Fechada && p.ComandaId != comandaId).ToList();
            var resto = partes.Where(p => !p.Fechada && p.ComandaId != comandaId).Select(p => p.ComandaId).ToList();
            if (resto.Count == 0 && coletiva is Guid col && !fechadas.Any(f => f.ComandaId == col)) resto = new List<Guid> { col };
            if (resto.Count == 0) continue;
            var livre = 100m - fechadas.Sum(f => f.Percentual);
            var preco = await op.C.ExecuteScalarAsync<decimal>(op.Sql("SELECT preco * qtd FROM mesa_item WHERE id = @i", new { i = itemId }));
            await op.C.ExecuteAsync(op.Sql("DELETE FROM mesa_item_parte WHERE item_id = @i AND comanda_id = @c", new { i = itemId, c = comandaId }));
            var novas = ContaRegras.Repartir(resto);
            foreach (var p in novas)
            {
                var pct = ContaRegras.R2(p.Percentual * livre / 100m);
                await op.C.ExecuteAsync(op.Sql("""
                    INSERT INTO mesa_item_parte (id, estabelecimento_id, item_id, comanda_id, percentual, valor)
                    VALUES (@id, @loja, @i, @c, @pct, @valor)
                    ON CONFLICT (item_id, comanda_id) DO UPDATE SET percentual = mesa_item_parte.percentual + EXCLUDED.percentual,
                                                                     valor = mesa_item_parte.valor + EXCLUDED.valor
                    """, new { id = Guid.NewGuid(), loja, i = itemId, c = p.ComandaId, pct, valor = ContaRegras.R2(preco * pct / 100m) }));
            }
        }
    }

    /// <summary>Grava os pagamentos de um recebimento (e o crédito do pagar a mais). Devolve o id do primeiro pagamento e o do recebimento.</summary>
    private static async Task<(Guid? Primeiro, Guid RecebimentoId)> GravarRecebimento(MesasOperacao op, Guid sessaoId, Guid? comandaId, Guid? pessoaId, Guid? parteId,
        Recebimento rc, string origem, string? maquininha, Guid? garcomId, string forma)
    {
        var recebimentoId = Guid.NewGuid();
        Guid? primeiro = null;
        foreach (var p in rc.Pagamentos)
        {
            var id = Guid.NewGuid();
            primeiro ??= id;
            await op.C.ExecuteAsync(op.Sql("""
                INSERT INTO mesa_pagamento (id, estabelecimento_id, sessao_id, comanda_id, pessoa_id, parte_id, forma, valor, troco,
                                            recebimento_id, recebido_por, garcom_id, origem, maquininha, quando)
                VALUES (@id, @loja, @s, @comanda, @pessoa, @parte, @forma, @valor, @troco, @rec, @por, @garcom, @origem, @maq, @agora)
                """, new { id, loja = op.Ctx.Loja, s = sessaoId, comanda = comandaId, pessoa = pessoaId, parte = parteId,
                forma = p.Forma, valor = p.Valor, troco = p.Troco, rec = recebimentoId, por = op.AtorNome,
                garcom = p.Forma == "dinheiro" ? garcomId : null, origem, maq = maquininha, agora = op.Agora }));
        }
        if (rc.Credito > 0.009m && rc.Abatido.Count > 0)
            await op.C.ExecuteAsync(op.Sql("""
                INSERT INTO mesa_credito (id, estabelecimento_id, sessao_id, de_comanda_id, recebimento_id, valor, distribuicao, estornado, criado_em)
                VALUES (@id, @loja, @s, @de, @rec, @valor, CAST(@dist AS jsonb), FALSE, @agora)
                """, new { id = Guid.NewGuid(), loja = op.Ctx.Loja, s = sessaoId, de = comandaId, rec = recebimentoId, valor = rc.Credito,
                dist = JsonSerializer.Serialize(rc.Abatido.Select(a => new { comandaId = a.ComandaId, valor = a.Valor }), Json), agora = op.Agora }));
        return (primeiro, recebimentoId);
    }

    private static string Forma(string? forma, string papel)
    {
        var f = (forma ?? "pix").Trim().ToLowerInvariant();
        if (f is not ("pix" or "cartao" or "dinheiro" or "vr")) throw MesasException.Validacao("Forma de pagamento inválida.");
        if (f == "vr" && papel is not (MesasPermissoes.PapelGarcom or MesasPermissoes.PapelGerente or MesasPermissoes.PapelDono or MesasPermissoes.PapelCaixa))
            throw MesasException.Validacao("Vale-refeição só com o garçom ou o caixa.");
        return f;
    }

    private static string RotuloForma(string forma) => forma switch { "pix" => "Pix", "cartao" => "cartão", "dinheiro" => "dinheiro", "vr" => "vale-refeição", _ => forma };

    private static string DescExcedente(Recebimento rc)
    {
        if (rc.Excesso <= 0.009m) return "";
        var s = $" · a mais R$ {rc.Excesso:0.00}";
        if (rc.Credito > 0.009m) s += $" (abateu R$ {rc.Credito:0.00} de outras contas)";
        if (rc.Gorjeta > 0.009m) s += $" (gorjeta R$ {rc.Gorjeta:0.00})";
        if (rc.Troco > 0.009m) s += $" (troco R$ {rc.Troco:0.00})";
        return s;
    }

    private static void SoGerente(MesasContexto ctx)
    {
        if (ctx.Papel is not (MesasPermissoes.PapelDono or MesasPermissoes.PapelGerente)) throw MesasException.SemPermissao("Só o gerente faz isso.");
    }

    private static void SemCaixa(MesasContexto ctx, string oque)
    {
        if (ctx.Papel == MesasPermissoes.PapelCaixa) throw MesasException.SemPermissao($"Só o gerente aprova {oque}.");
    }

    private static string Primeiro(string? nome) => string.IsNullOrWhiteSpace(nome) ? "Cliente" : nome!.Split(' ')[0];

    private static string? Texto(string? texto, int limite, string campo)
    {
        var t = SessaoRegras.Texto(texto, limite, campo, out var erro);
        if (erro is not null) throw MesasException.Validacao(erro);
        return t;
    }

    private static MesasException EstadoInvalido(string mensagem) => new("ESTADO_INVALIDO", mensagem, 409);
    private static MesasException JaFeito(string mensagem, object? extra) => new("JA_FEITO", mensagem, 409) { Detalhes = new { conflito = true, extra } };
    private static MesasException ParaMesas(ContaRegraException ex) => new(ex.Codigo, ex.Message, ex.Status) { Detalhes = ex.Detalhes };

    // ---- rows ----
    private sealed class ItemRow { public Guid Id { get; set; } public Guid SessaoId { get; set; } public Guid MesaId { get; set; } public decimal Preco { get; set; } public decimal Qtd { get; set; } public string Estado { get; set; } = ""; }
    private sealed class ComandaRow { public Guid Id { get; set; } public Guid SessaoId { get; set; } public string Tipo { get; set; } = ""; public bool Aberta { get; set; } public Guid? PessoaId { get; set; } public string Nome { get; set; } = ""; public DateTime? FechadaEm { get; set; } public string? FechamentoTxt { get; set; } }
    private sealed record ComandaAchada(Guid Id, Guid SessaoId, string Tipo, bool Aberta, Guid? PessoaId, string Nome, bool Fechada, bool Paga);
    private sealed class PessoaMini { public Guid Id { get; set; } public Guid SessaoId { get; set; } public string? Nome { get; set; } public DateTime? SaiuEm { get; set; } }
    private sealed class PagamentoRow { public Guid Id { get; set; } public Guid SessaoId { get; set; } public Guid? ComandaId { get; set; } public decimal Valor { get; set; } public string Forma { get; set; } = ""; public Guid RecebimentoId { get; set; } public Guid? EstornaId { get; set; } }
    private sealed class CobrancaRow { public Guid Id { get; set; } public Guid SessaoId { get; set; } public Guid? ComandaId { get; set; } public decimal Valor { get; set; } public string Provedor { get; set; } = ""; public string Estado { get; set; } = ""; public string? Excedente { get; set; } }
}

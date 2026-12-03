using APIBack.DTOs.Delivery;
using APIBack.GestaoLogica.Caixa;
using APIBack.Repository;
using APIBack.Service;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>
/// Caixa atrasado, prorrogação, dia operacional e virada (unificar operação, prompt 1). Regras puras: nada aqui depende de banco.
/// 05/12/2026 é sábado; 06/12/2026, domingo.
/// </summary>
public sealed class CaixaAtrasoRegrasTests
{
    private static readonly DateOnly Sabado = new(2026, 12, 5);
    private static readonly TimeSpan Virada5h = TimeSpan.FromHours(5);

    private static DateTime Em(int dia, int hora, int minuto = 0) => new(2026, 12, dia, hora, minuto, 0);

    private static HorarioSemana Semana(params (DayOfWeek Dia, TimeSpan Abre, TimeSpan Fecha)[] dias) => new()
    {
        TemSemanal = true,
        Semanal = dias.ToDictionary(d => d.Dia, d => new HorarioDia(false, d.Abre, d.Fecha)),
    };

    private static TimeSpan H(int hora, int minuto = 0) => new(hora, minuto, 0);

    // ---------------------------------------------------------------- quando o Caixa deixa de ser o do expediente em curso

    [Fact]
    public void Turno_que_acaba_antes_da_virada_atrasa_na_virada_do_dia_seguinte()
    {
        var semana = Semana((DayOfWeek.Saturday, H(18), H(23)));

        Assert.Equal(Em(6, 5), CaixaAtrasoRegras.AtrasadoDesdeLocal(semana, Sabado, Virada5h, null));
        // 23:30 do sábado: o expediente acabou mas o dia ainda é o mesmo; o Caixa não é "atrasado" até a virada.
        Assert.False(CaixaAtrasoRegras.Atrasado(Em(5, 23, 30), Em(6, 5)));
        Assert.True(CaixaAtrasoRegras.Atrasado(Em(6, 5), Em(6, 5)));
    }

    [Fact]
    public void Turno_que_atravessa_a_meia_noite_continua_sendo_do_mesmo_dia_ate_o_fim()
    {
        // Fecha às 02:00 (antes da virada das 05:00): vale a virada.
        Assert.Equal(Em(6, 5), CaixaAtrasoRegras.AtrasadoDesdeLocal(Semana((DayOfWeek.Saturday, H(18), H(2))), Sabado, Virada5h, null));
        // Fecha às 06:30 (depois da virada): vale o fim real do turno, nunca a virada.
        Assert.Equal(Em(6, 6, 30), CaixaAtrasoRegras.AtrasadoDesdeLocal(Semana((DayOfWeek.Saturday, H(18), H(6, 30))), Sabado, Virada5h, null));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 3)]
    [InlineData(5, 5)]
    [InlineData(6, 6)]
    public void As_quatro_viradas_separam_o_dia_sem_horario_cadastrado(int hora, int esperadoHora)
    {
        var atrasadoDesde = CaixaAtrasoRegras.AtrasadoDesdeLocal(null, Sabado, H(hora), null);

        Assert.Equal(Em(6, esperadoHora), atrasadoDesde);
        Assert.True(ViradaOperacional.EhOpcao(H(hora)));
    }

    [Fact]
    public void Prorrogacao_adia_o_atraso_e_nunca_adianta()
    {
        var semana = Semana((DayOfWeek.Saturday, H(18), H(23)));

        Assert.Equal(Em(6, 7), CaixaAtrasoRegras.AtrasadoDesdeLocal(semana, Sabado, Virada5h, Em(6, 7)));
        // Prorrogação que acaba antes do fim previsto não encurta nada.
        Assert.Equal(Em(6, 5), CaixaAtrasoRegras.AtrasadoDesdeLocal(semana, Sabado, Virada5h, Em(5, 22)));
    }

    [Fact]
    public void Proximo_expediente_que_comeca_antes_da_virada_atrasa_o_Caixa_anterior()
    {
        // Sábado 18:00–01:00 e domingo 02:00–10:00: às 02:00 já é outro expediente, mesmo antes das 05:00.
        var semana = Semana((DayOfWeek.Saturday, H(18), H(1)), (DayOfWeek.Sunday, H(2), H(10)));

        Assert.Equal(Em(6, 2), CaixaAtrasoRegras.AtrasadoDesdeLocal(semana, Sabado, Virada5h, null));
    }

    // ---------------------------------------------------------------- dia operacional (expediente) e virada

    [Fact]
    public void Pedido_de_madrugada_pertence_ao_expediente_que_atravessa_a_meia_noite()
    {
        var semana = Semana((DayOfWeek.Saturday, H(18), H(3)));

        Assert.Equal(Sabado, ExpedienteRegras.DiaOperacional(semana, Em(6, 1, 30), Virada5h));   // dentro do turno
        Assert.Equal(Sabado, ExpedienteRegras.DiaOperacional(semana, Em(6, 3, 30), Virada5h));   // fora do turno, antes da virada
        Assert.Equal(new DateOnly(2026, 12, 6), ExpedienteRegras.DiaOperacional(semana, Em(6, 5, 30), Virada5h));
        // Virada à meia-noite: depois do fim do turno, já é o dia seguinte.
        Assert.Equal(new DateOnly(2026, 12, 6), ExpedienteRegras.DiaOperacional(semana, Em(6, 3, 30), TimeSpan.Zero));
    }

    [Fact]
    public void Virada_so_aceita_as_quatro_opcoes_e_preserva_o_valor_antigo()
    {
        foreach (var texto in new[] { "00:00", "03:00", "05:00", "06:00" })
            Assert.True(ViradaOperacional.TryEscolher(texto, Virada5h, out var v) && ViradaOperacional.Texto(v) == texto);

        Assert.False(ViradaOperacional.TryEscolher("04:00", Virada5h, out _));
        Assert.False(ViradaOperacional.TryEscolher("5h", Virada5h, out _));
        // Valor antigo fora das opções: reenviar o que está gravado é aceito (salvar outra configuração não mexe nele); trocar por outro fora, não.
        Assert.True(ViradaOperacional.TryEscolher("07:00", H(7), out var antigo) && antigo == H(7));
        Assert.False(ViradaOperacional.TryEscolher("07:30", H(7), out _));
    }

    // ---------------------------------------------------------------- prorrogação

    [Fact]
    public void Prorrogacao_valida_exige_prazo_definido_depois_do_fim_e_justificativa()
    {
        var fim = Em(5, 23);
        var atrasadoDesde = Em(6, 5);

        // Válida: 23:00 → 01:00 do domingo, com motivo.
        Assert.Null(CaixaAtrasoRegras.ValidarProrrogacao(Em(5, 22, 30), atrasadoDesde, fim, null, Em(6, 1), "Evento de aniversário na loja"));
        // Sem justificativa.
        Assert.Equal(CaixaAtrasoRegras.ProrrogacaoInvalida,
            CaixaAtrasoRegras.ValidarProrrogacao(Em(5, 22, 30), atrasadoDesde, fim, null, Em(6, 1), "  ab ")!.Value.Codigo);
        // Prazo no passado, antes do fim previsto, antes da prorrogação que já vale e além do limite (fim + 6 h).
        Assert.Equal(CaixaAtrasoRegras.ProrrogacaoInvalida, CaixaAtrasoRegras.ValidarProrrogacao(Em(5, 22, 30), atrasadoDesde, fim, null, Em(5, 22), "motivo ok")!.Value.Codigo);
        Assert.Equal(CaixaAtrasoRegras.ProrrogacaoInvalida, CaixaAtrasoRegras.ValidarProrrogacao(Em(5, 22, 30), atrasadoDesde, fim, null, Em(5, 23), "motivo ok")!.Value.Codigo);
        Assert.Equal(CaixaAtrasoRegras.ProrrogacaoInvalida, CaixaAtrasoRegras.ValidarProrrogacao(Em(5, 22, 30), atrasadoDesde, fim, Em(6, 2), Em(6, 1), "motivo ok")!.Value.Codigo);
        Assert.Equal(CaixaAtrasoRegras.ProrrogacaoInvalida, CaixaAtrasoRegras.ValidarProrrogacao(Em(5, 22, 30), atrasadoDesde, fim, null, Em(6, 5, 1), "motivo ok")!.Value.Codigo);
        // Estende a que já vale, dentro do limite.
        Assert.Null(CaixaAtrasoRegras.ValidarProrrogacao(Em(6, 1, 30), Em(6, 2), fim, Em(6, 2), Em(6, 4), "mais um pouco"));
    }

    [Fact]
    public void Prorrogacao_nao_contorna_Caixa_que_ja_atrasou()
    {
        // 06:00 do domingo: o expediente de sábado já passou (atrasado desde as 05:00).
        var erro = CaixaAtrasoRegras.ValidarProrrogacao(Em(6, 6), Em(6, 5), Em(5, 23), null, Em(6, 9), "motivo ok");

        Assert.Equal(CaixaAtrasoRegras.ProrrogacaoNaoPermitida, erro!.Value.Codigo);
        Assert.Equal(409, erro.Value.Status);
    }

    [Fact]
    public void Quatro_modos_de_abrir_tem_nomes_diferentes_e_codigos_sao_estaveis()
    {
        var modos = new[] { CaixaAtrasoRegras.NovoExpediente, CaixaAtrasoRegras.NovoTurno, CaixaAtrasoRegras.Reabertura, CaixaAtrasoRegras.Prorrogacao };

        Assert.Equal(4, modos.Distinct().Count());
        Assert.Equal("CAIXA_ATRASADO", CaixaAtrasoRegras.CaixaAtrasado);
        Assert.Equal("PRORROGACAO_NAO_PERMITIDA", CaixaAtrasoRegras.ProrrogacaoNaoPermitida);
        Assert.Equal("PRORROGACAO_INVALIDA", CaixaAtrasoRegras.ProrrogacaoInvalida);
        Assert.Equal("CAIXA_NAO_ATRASADO", CaixaAtrasoRegras.CaixaNaoAtrasado);
    }

    // ---------------------------------------------------------------- consulta de pedidos pelo dia operacional

    [Fact]
    public void Consulta_por_dia_operacional_usa_o_vinculo_e_cai_na_data_do_pedido_sem_ele()
    {
        var filtro = new PedidoFiltro { DiaOperacional = "2026-12-05", De = "2026-12-01", Ate = "2026-12-31" };

        var com = PedidoConsultaRepository.BuildWhere(Guid.NewGuid(), filtro, "p.origem", false, nativeDate: true, diaOperacionalColuna: true).Where;
        var sem = PedidoConsultaRepository.BuildWhere(Guid.NewGuid(), filtro, "p.origem", false, nativeDate: true, diaOperacionalColuna: false).Where;

        Assert.Contains("COALESCE(p.dia_operacional::text", com);
        Assert.DoesNotContain("@De", com);   // o dia operacional manda; De/Ate não se somam
        Assert.DoesNotContain("dia_operacional", sem);
        Assert.Contains("p.data_pedido >= CAST(@DiaOperacional AS date)", sem);
    }

    [Fact]
    public void Filtro_de_dia_operacional_valida_a_data()
    {
        Assert.Equal("2026-12-05", PedidoFiltro.From(new PedidoFiltroRequest { DiaOperacional = " 2026-12-05 " }).DiaOperacional);
        Assert.Throws<DeliveryDomainException>(() => PedidoFiltro.From(new PedidoFiltroRequest { DiaOperacional = "05/12/2026" }));
    }
}

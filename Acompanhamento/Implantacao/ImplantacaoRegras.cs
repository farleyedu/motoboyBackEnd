using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using APIBack.Acompanhamento.Fases;
using APIBack.Model.Enum;
using APIBack.Model.Gestao;
using I = APIBack.Acompanhamento.Implantacao.ItensImplantacao;

namespace APIBack.Acompanhamento.Implantacao
{
    public sealed record ItemDef(string Chave, string Titulo, string TituloFeito, bool Obrigatorio, string Quem, params string[] DependeDe);

    /// <summary>Regras puras da implantacao: checklist, pedido de teste e datas. Sem banco, para testar.</summary>
    public static class ImplantacaoRegras
    {
        public const int MetaDias = 7;
        private const string Zippy = "zippy", Loja = "loja";

        public static readonly IReadOnlyList<ItemDef> Itens = new[]
        {
            new ItemDef(I.Loja, "Criar a loja no sistema", "Loja criada", true, Zippy),
            new ItemDef(I.UsuarioDono, "Criar o usuário do dono", "Usuário do dono criado", true, Zippy, I.Loja),
            new ItemDef(I.DonoEntrou, "Dono entrar no painel", "Dono entrou no painel", true, Loja, I.UsuarioDono),
            new ItemDef(I.Cardapio, "Cardápio no ar", "Cardápio no ar", true, Zippy, I.Loja),
            new ItemDef(I.AreaEntrega, "Área e taxa de entrega", "Área de entrega salva", true, Zippy, I.Loja),
            new ItemDef(I.Whatsapp, "WhatsApp da loja conectado", "WhatsApp conectado", true, Loja, I.DonoEntrou),
            new ItemDef(I.PedidoTeste, "Pedido de teste do começo ao fim", "Pedido de teste entregue", true, Zippy, I.Cardapio, I.AreaEntrega, I.Whatsapp),
            new ItemDef(I.Motoboy, "Motoboys no ZippyBoy", "Motoboy cadastrado", false, Loja, I.Loja),
            new ItemDef(I.Impressora, "Impressora de pedidos", "Impressora ligada", false, Loja, I.Loja),
        };

        /// <summary>O que toda loja tem, venda ela o que vender.</summary>
        private static readonly string[] DeTodas = { I.Loja, I.UsuarioDono, I.DonoEntrou };

        private static readonly ItemDef Suporte = new(I.ZcSuporte, "Contato de suporte", "Contato de suporte salvo", true, Loja, I.DonoEntrou);

        private static readonly IReadOnlyList<ItemDef> ItensDoCheckout = new[]
        {
            Suporte,
            new ItemDef(I.ZcMercadoPago, "Mercado Pago conectado", "Mercado Pago conectado", true, Loja, I.DonoEntrou),
            new ItemDef(I.ZcProduto, "Produto publicado, com preço e entrega", "Produto publicado", true, Loja, I.DonoEntrou),
            new ItemDef(I.ZcCompraTeste, "Compra de teste do começo ao fim", "Compra de teste feita", true, Loja, I.ZcMercadoPago, I.ZcProduto),
        };

        private static readonly IReadOnlyList<ItemDef> ItensDaPagina = new[]
        {
            Suporte,
            new ItemDef(I.ZcPagina, "Página de vendas publicada", "Página de vendas publicada", true, Loja, I.DonoEntrou),
        };

        /// <summary>
        /// A lista da loja conforme os modulos dela: sem ZippyClick, a de sempre; so ZippyClick, a da venda pela internet; com entrega ou
        /// restaurante junto, as duas.
        /// </summary>
        public static IReadOnlyList<ItemDef> ItensDe(IReadOnlyCollection<string> modulos)
        {
            if (!ZippyClickModulos.Tem(modulos)) return Itens;
            var daInternet = modulos.Contains(ZippyClickModulos.Checkout, StringComparer.OrdinalIgnoreCase) ? ItensDoCheckout : ItensDaPagina;
            var comuns = ZippyClickModulos.SoZippyClick(modulos) ? Itens.Where(i => DeTodas.Contains(i.Chave)) : Itens;
            return comuns.Concat(daInternet).ToList();
        }

        public static IReadOnlyList<ItemImplantacaoDto> Avaliar(FatosImplantacao fatos, DateTimeOffset agora)
        {
            var lista = ItensDe(fatos.Modulos);
            var itens = new List<ItemImplantacaoDto>(lista.Count);
            foreach (var def in lista)
            {
                fatos.Registros.TryGetValue(def.Chave, out var registro);
                var faltam = def.DependeDe.Where(d => !fatos.Feitos.ContainsKey(d)).ToList();
                if (fatos.Feitos.TryGetValue(def.Chave, out var feito))
                {
                    itens.Add(new ItemImplantacaoDto(def.Chave, def.Titulo, def.Obrigatorio, EstadosItem.Feito, def.Quem,
                        registro?.FeitoEm ?? feito.Em ?? agora, registro?.FeitoEm != null ? registro.FeitoPor : feito.PorUsuarioId, feito.Resultado,
                        null, def.DependeDe, Array.Empty<string>()));
                    continue;
                }

                var estado = faltam.Count > 0 ? EstadosItem.Travado : def.Quem == Loja ? EstadosItem.EsperandoLoja : EstadosItem.Livre;
                var desde = estado == EstadosItem.Travado ? (DateTimeOffset?)null : registro?.EsperandoDesde ?? agora;
                itens.Add(new ItemImplantacaoDto(def.Chave, def.Titulo, def.Obrigatorio, estado, def.Quem, null, null, null, desde, def.DependeDe, faltam));
            }
            return itens;
        }

        public static int Pendentes(IEnumerable<ItemImplantacaoDto> itens) => itens.Count(i => i.Obrigatorio && i.Estado != EstadosItem.Feito);

        /// <summary>Item da implantacao que espelha um item da prontidao da loja (o estado vem de la).</summary>
        public static readonly IReadOnlyDictionary<string, string> EspelhoDaProntidao = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [I.Cardapio] = APIBack.Service.ProntidaoRegras.ProdutoVendavel,
            [I.AreaEntrega] = APIBack.Service.ProntidaoRegras.RaioEntrega,
            [I.Whatsapp] = APIBack.Service.ProntidaoRegras.WhatsappRecebendo,
            [I.ZcSuporte] = APIBack.Service.ProntidaoRegras.ZcSuporte,
            [I.ZcMercadoPago] = APIBack.Service.ProntidaoRegras.ZcMercadoPago,
            [I.ZcProduto] = APIBack.Service.ProntidaoRegras.ZcProduto,
            [I.ZcCompraTeste] = APIBack.Service.ProntidaoRegras.ZcCompraTeste,
            [I.ZcPagina] = APIBack.Service.ProntidaoRegras.ZcPagina,
        };

        /// <summary>
        /// P18: a prontidao da loja manda nos itens espelhados (feito = ok ou nao se aplica; senao, nao feito) e marca o que e so da
        /// Gestao. Chamar ANTES de <see cref="Avaliar"/>. Sem prontidao (loja ainda nao criada), nada muda.
        /// </summary>
        public static void AplicarProntidao(FatosImplantacao fatos, APIBack.Service.ProntidaoDto? prontidao)
        {
            if (prontidao == null) return;
            foreach (var (chave, codigo) in EspelhoDaProntidao)
            {
                var item = prontidao.Itens.FirstOrDefault(i => i.Codigo == codigo);
                if (item == null) continue;
                var ok = item.Status is APIBack.Service.ProntidaoRegras.Ok or APIBack.Service.ProntidaoRegras.NaoSeAplica;
                if (!ok) fatos.Feitos.Remove(chave);
                else if (!fatos.Feitos.ContainsKey(chave)) fatos.Feitos[chave] = new FatoItem(null, null, item.Status == APIBack.Service.ProntidaoRegras.NaoSeAplica ? "não se aplica" : null);
            }
        }

        /// <summary>Marca cada item: espelho da prontidao (codigo) ou so da Gestao.</summary>
        public static IReadOnlyList<ItemImplantacaoDto> Marcar(IReadOnlyList<ItemImplantacaoDto> itens) =>
            itens.Select(i => EspelhoDaProntidao.TryGetValue(i.Chave, out var codigo) ? i with { Prontidao = codigo } : i with { SoGestao = true }).ToList();

        /// <summary>
        /// O que mudou desde a ultima leitura: os registros a gravar e um evento para cada item que acabou de ficar pronto.
        /// A chave do evento leva o inicio da implantacao, entao reler (ou desfazer e refazer) nao repete o evento.
        /// </summary>
        public static (IReadOnlyList<RegistroItem> Registros, IReadOnlyList<EventoNovo> Eventos) Mudancas(
            FatosImplantacao fatos, IReadOnlyList<ItemImplantacaoDto> itens)
        {
            var registros = new List<RegistroItem>();
            var eventos = new List<EventoNovo>();
            var lista = ItensDe(fatos.Modulos);
            var ciclo = (fatos.Inicio ?? DateTimeOffset.UnixEpoch).UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            foreach (var item in itens)
            {
                fatos.Registros.TryGetValue(item.Chave, out var atual);
                var novo = new RegistroItem(item.Chave, item.EsperandoDesde, item.FeitoEm, item.FeitoPorUsuarioId);
                if (atual == novo || (atual == null && item.Estado == EstadosItem.Travado)) continue;
                registros.Add(novo);
                if (item.Estado != EstadosItem.Feito || atual?.FeitoEm != null) continue;
                var def = lista.First(d => d.Chave == item.Chave);
                eventos.Add(new EventoNovo(GruposHistorico.Implantacao, def.TituloFeito, item.Resultado, item.FeitoPorUsuarioId, item.FeitoEm!.Value,
                    $"item:{item.Chave}:{ciclo}"));
            }
            return (registros, eventos);
        }

        /// <summary>Dias inteiros em implantacao (ate sair dela, ou ate agora).</summary>
        public static int? Dias(DateTimeOffset? inicio, DateTimeOffset? fim, DateTimeOffset agora) =>
            inicio is { } i ? Math.Max(0, (int)((fim ?? agora) - i).TotalDays) : null;

        public static CaminhoDto Caminho(string fase, string caminho, bool jaOperou, bool temLoja, int pendentes)
        {
            var atual = jaOperou ? Caminhos.Direto : caminho;
            var implantacao = fase == FasesAcompanhamento.Implantacao;
            return new CaminhoDto(atual, implantacao && !jaOperou,
                atual == Caminhos.Direto ? FasesAcompanhamento.Operando : FasesAcompanhamento.Teste, implantacao && temLoja && pendentes == 0);
        }

        /// <summary>Primeiro vencimento depois de hoje (dia maior que o mes cai no ultimo dia).</summary>
        public static DateOnly ProximoVencimento(DateOnly hoje, int dia)
        {
            DateOnly NoMes(DateOnly mes) => new(mes.Year, mes.Month, Math.Min(Math.Max(dia, 1), DateTime.DaysInMonth(mes.Year, mes.Month)));
            var neste = NoMes(hoje);
            return neste > hoje ? neste : NoMes(hoje.AddMonths(1));
        }

        /// <summary>Etapas do pedido de teste: o que o pedido ja mostra (status, aviso enviado) mais o que a equipe confirmou.</summary>
        public static PedidoTesteDto PedidoTeste(PedidoTesteRegistro r, bool repetido = false)
        {
            var status = StatusPedidoExtensions.FromDbValue(r.StatusPedido);
            var saiu = status is StatusPedido.EmRota or StatusPedido.Concluido;
            var feitas = new Dictionary<string, (bool Feita, DateTimeOffset? Em)>
            {
                [EtapasPedidoTeste.Criado] = (r.PedidoId.HasValue, r.CriadoEm),
                [EtapasPedidoTeste.Aceito] = (r.AceitoEm.HasValue || saiu || status is StatusPedido.Atribuido or StatusPedido.AguardandoMotoboy, r.AceitoEm),
                [EtapasPedidoTeste.ClienteAvisado] = (r.AvisadoEm.HasValue || r.NotificadoEm.HasValue, r.AvisadoEm ?? r.NotificadoEm),
                [EtapasPedidoTeste.Saiu] = (r.SaiuEm.HasValue || saiu, r.SaiuEm),
                [EtapasPedidoTeste.Entregue] = (r.EntregueEm.HasValue || status == StatusPedido.Concluido, r.EntregueEm),
            };
            var etapas = EtapasPedidoTeste.Todas
                .Select(e => new EtapaPedidoTesteDto(e, feitas[e].Feita ? feitas[e].Em : null, feitas[e].Feita)).ToList();
            var atual = etapas.LastOrDefault(e => e.Feita)?.Chave ?? EtapasPedidoTeste.Criado;
            var entregue = feitas[EtapasPedidoTeste.Entregue].Feita;
            return new PedidoTesteDto(r.Id, r.PedidoId, atual, entregue ? null : etapas.FirstOrDefault(e => !e.Feita)?.Chave, entregue, etapas, repetido);
        }
    }
}

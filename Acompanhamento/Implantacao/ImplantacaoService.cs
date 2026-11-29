using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Acompanhamento.Fases;
using APIBack.Automation.Helpers;
using APIBack.Service;
using APIBack.Service.Interface;
using F = APIBack.Acompanhamento.Fases.FasesAcompanhamento;
using I = APIBack.Acompanhamento.Implantacao.ItensImplantacao;

namespace APIBack.Acompanhamento.Implantacao
{
    public interface IImplantacaoStore
    {
        Task<FatosImplantacao> FatosAsync(AcompanhamentoEstado estado, CancellationToken ct);
        /// <summary>Grava os registros do checklist e os eventos (evento com chave ja usada e ignorado).</summary>
        Task SalvarItensAsync(Guid acompanhamentoId, IReadOnlyList<RegistroItem> registros, IReadOnlyList<EventoNovo> eventos, CancellationToken ct);
        Task RegistrarEventoAsync(Guid acompanhamentoId, EventoNovo evento, CancellationToken ct);
        /// <summary>So grava com a fase ainda em implantacao (e o evento junto). Falso = a fase mudou no meio.</summary>
        Task<bool> DefinirCaminhoAsync(Guid acompanhamentoId, string caminho, EventoNovo evento, CancellationToken ct);
        /// <summary>Ate nulo = retomar. So em implantacao.</summary>
        Task<bool> PausarAsync(Guid acompanhamentoId, DateOnly? ate, string? motivo, EventoNovo evento, CancellationToken ct);
        /// <summary>Usuarios da loja (sem motoboy nem super admin), responsaveis primeiro.</summary>
        Task<IReadOnlyList<UsuarioLoja>> UsuariosAsync(Guid estabelecimentoId, CancellationToken ct);
        Task<PedidoTesteRegistro?> PedidoTesteAsync(Guid acompanhamentoId, DateTimeOffset? desde, CancellationToken ct);
        /// <summary>Reserva o pedido de teste. Nulo = ja ha um em andamento.</summary>
        Task<Guid?> ReservarPedidoTesteAsync(Guid acompanhamentoId, Guid estabelecimentoId, int usuarioId, CancellationToken ct);
        Task VincularPedidoTesteAsync(Guid id, int pedidoId, CancellationToken ct);
        Task MarcarEtapaAsync(Guid id, string etapa, DateTimeOffset em, CancellationToken ct);
        Task CancelarPedidoTesteAsync(Guid id, CancellationToken ct);
        Task<DadosLojaPedido?> DadosPedidoAsync(Guid estabelecimentoId, CancellationToken ct);
        Task<string?> PlanoAtualAsync(Guid estabelecimentoId, CancellationToken ct);
        /// <summary>Grava o desconto e o evento juntos. Falso = a chave ja foi usada.</summary>
        Task<bool> RegistrarDescontoAsync(Guid acompanhamentoId, decimal valor, int meses, string motivo, string chave, EventoNovo evento, CancellationToken ct);
    }

    /// <summary>O que a implantacao faz por servicos que ja existem (usuarios, convite, pedido, plano).</summary>
    public interface IImplantacaoAcoes
    {
        Task<AcessoLinkDto> CriarUsuarioAsync(Guid estabelecimentoId, string nome, string email, string telefone, string tipo, int actorUserId, CancellationToken ct);
        Task<AcessoLinkDto> GerarLinkAsync(Guid estabelecimentoId, int usuarioId, int actorUserId, CancellationToken ct);
        string? BaseDoPainel { get; }
        Task<int> CriarPedidoTesteAsync(Guid estabelecimentoId, int actorUserId, Guid testeId, DadosLojaPedido loja, string telefone, CancellationToken ct);
        Task SaiuAsync(Guid estabelecimentoId, int actorUserId, int pedidoId);
        Task EntregueAsync(Guid estabelecimentoId, int actorUserId, int pedidoId);
        Task MudarPlanoAsync(Guid estabelecimentoId, string plano, string motivo, int actorUserId, CancellationToken ct);
    }

    /// <summary>Quantos itens obrigatorios da implantacao faltam (o portao das passagens que saem dela).</summary>
    public interface IImplantacaoPendencias
    {
        Task<int> PendentesAsync(AcompanhamentoEstado estado, CancellationToken ct);
    }

    public interface IImplantacaoService : IImplantacaoPendencias
    {
        Task<ImplantacaoDto> ObterAsync(Guid id, CancellationToken ct = default);
        Task<LojaCriadaDto> CriarLojaAsync(Guid id, CriarLojaRequest r, int usuarioId, CancellationToken ct = default);
        Task<UsuarioDonoDto> CriarUsuarioDonoAsync(Guid id, CriarUsuarioDonoRequest r, int usuarioId, CancellationToken ct = default);
        Task<UsuarioDonoDto> ReenviarConviteAsync(Guid id, ReenviarConviteRequest? r, int usuarioId, CancellationToken ct = default);
        Task<PedidoTesteDto> CriarPedidoTesteAsync(Guid id, CriarPedidoTesteRequest? r, int usuarioId, CancellationToken ct = default);
        Task<PedidoTesteDto?> PedidoTesteAsync(Guid id, CancellationToken ct = default);
        Task<PedidoTesteDto> AvancarPedidoTesteAsync(Guid id, EtapaPedidoTesteRequest r, int usuarioId, CancellationToken ct = default);
        Task CancelarPedidoTesteAsync(Guid id, int usuarioId, CancellationToken ct = default);
        Task<ImplantacaoDto> DefinirCaminhoAsync(Guid id, CaminhoRequest r, int usuarioId, CancellationToken ct = default);
        Task<ImplantacaoDto> PausarAsync(Guid id, PausaImplantacaoRequest r, int usuarioId, CancellationToken ct = default);
        Task<ImplantacaoDto> RetomarAsync(Guid id, int usuarioId, CancellationToken ct = default);
        Task<bool> MudarPlanoAsync(Guid id, MudarPlanoRequest r, int usuarioId, CancellationToken ct = default);
        Task<DescontoDto> DarDescontoAsync(Guid id, DescontoRequest r, int usuarioId, CancellationToken ct = default);
    }

    public sealed class ImplantacaoService : IImplantacaoService
    {
        private static readonly Dictionary<string, string> Perfis = new()
        {
            ["dono"] = "empresa", ["gerente"] = "estabelecimento", ["pedidos"] = "atendente"
        };

        private readonly IAcompanhamentoStore _acompanhamento;
        private readonly IImplantacaoStore _store;
        private readonly IImplantacaoAcoes _acoes;
        private readonly ICrmService _crm;
        private readonly TimeProvider _clock;

        public ImplantacaoService(IAcompanhamentoStore acompanhamento, IImplantacaoStore store, IImplantacaoAcoes acoes, ICrmService crm, TimeProvider? clock = null)
        {
            _acompanhamento = acompanhamento;
            _store = store;
            _acoes = acoes;
            _crm = crm;
            _clock = clock ?? TimeProvider.System;
        }

        private DateTimeOffset Agora => _clock.GetUtcNow();

        // ---- checklist

        public async Task<ImplantacaoDto> ObterAsync(Guid id, CancellationToken ct = default) => await MontarAsync(await EstadoAsync(id, ct), ct);

        public async Task<int> PendentesAsync(AcompanhamentoEstado estado, CancellationToken ct) => (await MontarAsync(estado, ct)).Pendentes;

        private async Task<ImplantacaoDto> MontarAsync(AcompanhamentoEstado e, CancellationToken ct)
        {
            var agora = Agora;
            var fatos = await _store.FatosAsync(e, ct);
            var itens = ImplantacaoRegras.Avaliar(fatos, agora);
            // So a implantacao em andamento grava "desde quando" e os eventos dos itens.
            if (e.Fase == F.Implantacao)
            {
                var (registros, eventos) = ImplantacaoRegras.Mudancas(fatos, itens);
                if (registros.Count > 0 || eventos.Count > 0) await _store.SalvarItensAsync(e.Id, registros, eventos, ct);
            }

            var pendentes = ImplantacaoRegras.Pendentes(itens);
            var movimentos = itens.Where(i => i.FeitoEm.HasValue).Select(i => i.FeitoEm!.Value)
                .Concat(new[] { fatos.UltimoMovimento, fatos.Inicio }.Where(x => x.HasValue).Select(x => x!.Value)).ToList();
            var parada = e.Fase == F.Implantacao && movimentos.Count > 0 ? Math.Max(0, (int)(agora - movimentos.Max()).TotalDays) : (int?)null;
            var hoje = DateOnly.FromDateTime(agora.UtcDateTime);

            return new ImplantacaoDto(e.Id, e.OportunidadeId, e.EstabelecimentoId, e.Fase,
                ImplantacaoRegras.Caminho(e.Fase, e.Caminho, e.TesteConcluidoEm.HasValue, e.EstabelecimentoId.HasValue, pendentes),
                itens, itens.Count(i => i.Obrigatorio && i.Estado == EstadosItem.Feito), itens.Count(i => i.Obrigatorio), pendentes,
                itens.FirstOrDefault(i => i.Obrigatorio && i.Estado == EstadosItem.Livre)?.Chave,
                ImplantacaoRegras.Dias(fatos.Inicio, fatos.Fim, agora), ImplantacaoRegras.MetaDias, parada, fatos.FalhasNossas,
                fatos.PausaAte is { } ate && ate >= hoje ? new PausaImplantacaoDto(ate, fatos.PausaMotivo) : null);
        }

        // ---- loja e usuario

        public async Task<LojaCriadaDto> CriarLojaAsync(Guid id, CriarLojaRequest r, int usuarioId, CancellationToken ct = default)
        {
            var estado = await EstadoAsync(id, ct);
            ExigirImplantacao(estado, "A loja é criada durante a implantação: registre o aceite da proposta antes.");
            if (r.Cnpj != null && !DocumentoRegras.Valido(r.Cnpj)) throw Recusa("DOCUMENTO_INVALIDO", "Informe um CNPJ ou CPF válido.");
            if (!string.IsNullOrWhiteSpace(r.Telefone) && !TelefoneHelper.TryNormalizarE164(r.Telefone, out _))
                throw Recusa("TELEFONE_INVALIDO", "Telefone inválido. Use DDD + número.");
            ValidarHorario(r.Horario);

            if (!estado.EstabelecimentoId.HasValue && estado.OportunidadeId.HasValue)
            {
                // Mesma regra do fechamento: nunca liga por nome; CNPJ igual exige confirmar a empresa.
                var candidatos = await _crm.ListarCandidatosAssociacaoAsync(estado.OportunidadeId.Value, DocumentoRegras.Digitos(r.Cnpj ?? estado.Documento), null);
                var erro = CrmAssociacaoRegras.ValidarEscolha(
                    candidatos.Select(c => new CrmCandidatoAssociacao(c.EmpresaId, c.Nome, c.Cnpj, c.Motivo)).ToList(), r.EmpresaId);
                if (erro == null && r.EstabelecimentoId.HasValue &&
                    !candidatos.Any(c => c.EmpresaId == r.EmpresaId && c.Lojas.Any(l => l.Id == r.EstabelecimentoId && l.Situacao is null or SituacoesComerciais.Implantacao)))
                    erro = "A loja escolhida não é desta empresa ou já passou da implantação.";
                if (erro != null) throw new AcompanhamentoException(422, "EMPRESA_NAO_CONFIRMADA", erro, candidatos);
            }

            bool criada;
            Guid loja;
            await using (var tx = await _acompanhamento.AbrirAsync(estado.Id, ct))
            {
                // Dentro da trava: duas chamadas ao mesmo tempo criam uma loja so.
                ExigirImplantacao(tx.Estado, "A fase mudou. Atualize a ficha.");
                criada = !tx.Estado.EstabelecimentoId.HasValue;
                loja = await tx.CriarOuAtualizarLojaAsync(r, usuarioId, ct);
                await tx.CommitAsync(ct);
            }
            await ObterAsync(estado.Id, ct); // registra o item "loja" (um evento so)
            return new LojaCriadaDto(estado.Id, loja, criada);
        }

        public async Task<UsuarioDonoDto> CriarUsuarioDonoAsync(Guid id, CriarUsuarioDonoRequest r, int usuarioId, CancellationToken ct = default)
        {
            var estado = await EstadoAsync(id, ct);
            var loja = ExigirLoja(estado);
            var perfil = (r.Perfil ?? "dono").Trim().ToLowerInvariant();
            if (!Perfis.TryGetValue(perfil, out var tipo)) throw Recusa("PERFIL_INVALIDO", "Escolha o perfil: dono, gerente ou pedidos.");
            var nome = r.Nome?.Trim();
            if (string.IsNullOrEmpty(nome)) throw Recusa("NOME_OBRIGATORIO", "Informe o nome.");
            var email = r.Email?.Trim();
            if (string.IsNullOrEmpty(email) || !email.Contains('@')) throw Recusa("EMAIL_OBRIGATORIO", "Informe o e-mail: o acesso ao painel é por e-mail.");
            if (!TelefoneHelper.TryNormalizarE164(r.Whatsapp, out var telefone) || telefone == null)
                throw Recusa("TELEFONE_INVALIDO", "WhatsApp inválido. Use DDD + número.");

            var existente = (await _store.UsuariosAsync(loja, ct))
                .FirstOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase));
            if (existente != null)
                return new UsuarioDonoDto(existente.Id, existente.Nome, existente.Email, existente.Perfil, false, null, null, null, null, null);

            var link = await _acoes.CriarUsuarioAsync(loja, nome, email, telefone, tipo, usuarioId, ct);
            await ObterAsync(estado.Id, ct);
            return Convite(link, perfil, telefone, true);
        }

        public async Task<UsuarioDonoDto> ReenviarConviteAsync(Guid id, ReenviarConviteRequest? r, int usuarioId, CancellationToken ct = default)
        {
            var estado = await EstadoAsync(id, ct);
            var loja = ExigirLoja(estado);
            var usuarios = await _store.UsuariosAsync(loja, ct);
            var alvo = r?.UsuarioId is { } u ? usuarios.FirstOrDefault(x => x.Id == u) : usuarios.FirstOrDefault();
            if (alvo == null) throw Recusa("USUARIO_NAO_ENCONTRADO", "A loja ainda não tem esse usuário.");
            var link = await _acoes.GerarLinkAsync(loja, alvo.Id, usuarioId, ct);
            await _store.RegistrarEventoAsync(estado.Id,
                new EventoNovo(GruposHistorico.Contato, "Convite gerado de novo", $"Para {alvo.Nome}", usuarioId, Agora), ct);
            return Convite(link, alvo.Perfil, alvo.Telefone, false);
        }

        /// <summary>O servidor nao manda sozinho: devolve o link e o atalho do WhatsApp com o texto pronto.</summary>
        private UsuarioDonoDto Convite(AcessoLinkDto link, string perfil, string? telefone, bool criado)
        {
            var caminho = "/auth/definir-senha?token=" + Uri.EscapeDataString(link.Token);
            var url = _acoes.BaseDoPainel is { } b ? b + caminho : null;
            var whatsapp = url != null && !string.IsNullOrWhiteSpace(telefone)
                ? GestaoMensagens.GestaoMensagensRegras.LinkWhatsapp(telefone,
                    $"Oi {link.Nome}! Crie sua senha do ZippyGo por este link (vale por 7 dias): {url}\nDepois é só entrar com o e-mail {link.Email}.")
                : null;
            return new UsuarioDonoDto(link.UsuarioId, link.Nome, link.Email, perfil, criado, link.Token, caminho, url, whatsapp, link.ExpiraEm);
        }

        // ---- pedido de teste

        public async Task<PedidoTesteDto> CriarPedidoTesteAsync(Guid id, CriarPedidoTesteRequest? r, int usuarioId, CancellationToken ct = default)
        {
            var estado = await EstadoAsync(id, ct);
            ExigirImplantacao(estado, "O pedido de teste é feito durante a implantação.");
            var loja = ExigirLoja(estado);
            var implantacao = await MontarAsync(estado, ct);
            var item = implantacao.Itens.First(i => i.Chave == I.PedidoTeste);
            var atual = await _store.PedidoTesteAsync(estado.Id, await InicioAsync(estado, ct), ct);
            if (atual?.PedidoId != null) return ImplantacaoRegras.PedidoTeste(atual, repetido: true);
            if (item.Estado == EstadosItem.Travado)
                throw new AcompanhamentoException(422, "PEDIDO_TESTE_TRAVADO", "Falta preparar a loja antes do pedido de teste.", item.Faltam);

            var dados = await _store.DadosPedidoAsync(loja, ct) ?? throw Recusa("LOJA_SEM_DADOS", "Não foi possível ler os dados da loja.");
            var telefone = r?.Telefone ?? (await _store.UsuariosAsync(loja, ct)).Select(u => u.Telefone).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))
                ?? dados.Telefone ?? throw Recusa("TELEFONE_OBRIGATORIO", "Informe o WhatsApp que vai receber os avisos do teste.");

            var reservado = atual?.Id ?? await _store.ReservarPedidoTesteAsync(estado.Id, loja, usuarioId, ct)
                ?? throw new AcompanhamentoException(409, "PEDIDO_TESTE_EM_ANDAMENTO", "Já há um pedido de teste sendo criado. Atualize a ficha.");
            try
            {
                var pedidoId = await _acoes.CriarPedidoTesteAsync(loja, usuarioId, reservado, dados, telefone, ct);
                await _store.VincularPedidoTesteAsync(reservado, pedidoId, ct);
            }
            catch
            {
                await _store.CancelarPedidoTesteAsync(reservado, CancellationToken.None);
                throw;
            }
            await _store.RegistrarEventoAsync(estado.Id,
                new EventoNovo(GruposHistorico.Implantacao, "Pedido de teste criado", null, usuarioId, Agora, $"pedido_teste:{reservado:N}"), ct);
            return ImplantacaoRegras.PedidoTeste((await _store.PedidoTesteAsync(estado.Id, null, ct))!);
        }

        public async Task<PedidoTesteDto?> PedidoTesteAsync(Guid id, CancellationToken ct = default)
        {
            var estado = await EstadoAsync(id, ct);
            var registro = await _store.PedidoTesteAsync(estado.Id, await InicioAsync(estado, ct), ct);
            if (registro == null) return null;
            var dto = ImplantacaoRegras.PedidoTeste(registro);
            // Entregue pela propria loja (fora desta tela) tambem conclui o item.
            if (dto.Entregue && registro.EntregueEm == null)
            {
                await _store.MarcarEtapaAsync(registro.Id, EtapasPedidoTeste.Entregue, Agora, ct);
                await MontarAsync(estado, ct);
            }
            return dto;
        }

        public async Task<PedidoTesteDto> AvancarPedidoTesteAsync(Guid id, EtapaPedidoTesteRequest r, int usuarioId, CancellationToken ct = default)
        {
            var estado = await EstadoAsync(id, ct);
            ExigirImplantacao(estado, "O pedido de teste é feito durante a implantação.");
            var etapa = (r.Etapa ?? string.Empty).Trim().ToLowerInvariant();
            if (Array.IndexOf(EtapasPedidoTeste.Todas, etapa) < 1)
                throw Recusa("ETAPA_INVALIDA", "Etapas: aceito, cliente_avisado, saiu, entregue.");
            var inicio = await InicioAsync(estado, ct);
            var registro = await _store.PedidoTesteAsync(estado.Id, inicio, ct);
            if (registro?.PedidoId == null) throw new AcompanhamentoException(404, "PEDIDO_TESTE_NAO_ENCONTRADO", "Faça o pedido de teste antes.");

            var dto = ImplantacaoRegras.PedidoTeste(registro);
            if (dto.Etapas.First(e => e.Chave == etapa).Feita) return dto with { Repetido = true };
            if (dto.Proxima != etapa)
                throw new AcompanhamentoException(422, "ETAPA_FORA_DE_ORDEM", "Marque as etapas em ordem.", new { proxima = dto.Proxima });

            if (etapa == EtapasPedidoTeste.Saiu) await _acoes.SaiuAsync(registro.EstabelecimentoId, usuarioId, registro.PedidoId.Value);
            if (etapa == EtapasPedidoTeste.Entregue) await _acoes.EntregueAsync(registro.EstabelecimentoId, usuarioId, registro.PedidoId.Value);
            await _store.MarcarEtapaAsync(registro.Id, etapa, Agora, ct);
            if (etapa == EtapasPedidoTeste.Entregue) await MontarAsync(estado, ct);
            return ImplantacaoRegras.PedidoTeste((await _store.PedidoTesteAsync(estado.Id, inicio, ct))!);
        }

        public async Task CancelarPedidoTesteAsync(Guid id, int usuarioId, CancellationToken ct = default)
        {
            var estado = await EstadoAsync(id, ct);
            var registro = await _store.PedidoTesteAsync(estado.Id, await InicioAsync(estado, ct), ct);
            if (registro == null) return;
            if (ImplantacaoRegras.PedidoTeste(registro).Entregue) throw Recusa("PEDIDO_TESTE_ENTREGUE", "O pedido de teste já foi entregue.");
            await _store.CancelarPedidoTesteAsync(registro.Id, ct);
            await _store.RegistrarEventoAsync(estado.Id,
                new EventoNovo(GruposHistorico.Implantacao, "Pedido de teste cancelado", null, usuarioId, Agora, $"pedido_teste_cancelado:{registro.Id:N}"), ct);
        }

        private async Task<DateTimeOffset?> InicioAsync(AcompanhamentoEstado estado, CancellationToken ct) =>
            (await _store.FatosAsync(estado, ct)).Inicio;

        // ---- caminho, pausa, plano e desconto

        public async Task<ImplantacaoDto> DefinirCaminhoAsync(Guid id, CaminhoRequest r, int usuarioId, CancellationToken ct = default)
        {
            var estado = await EstadoAsync(id, ct);
            ExigirImplantacao(estado, "O caminho só muda durante a implantação.", "CAMINHO_SO_NA_IMPLANTACAO");
            var caminho = (r.Caminho ?? string.Empty).Trim().ToLowerInvariant();
            if (caminho is not (Caminhos.Teste or Caminhos.Direto)) throw Recusa("CAMINHO_INVALIDO", "Escolha o caminho: teste ou direto.");
            var motivo = Motivo(r.Motivo);
            if (estado.TesteConcluidoEm.HasValue && caminho == Caminhos.Teste)
                throw Recusa("TESTE_JA_FEITO", "A loja já passou pelo teste: ela volta direto para operar.");
            if (estado.Caminho != caminho)
            {
                var evento = new EventoNovo(GruposHistorico.Implantacao,
                    caminho == Caminhos.Teste ? "Teste incluído" : "Vai direto para operar", motivo, usuarioId, Agora);
                if (!await _store.DefinirCaminhoAsync(estado.Id, caminho, evento, ct))
                    throw new AcompanhamentoException(422, "CAMINHO_SO_NA_IMPLANTACAO", "O caminho só muda durante a implantação.");
            }
            return await ObterAsync(estado.Id, ct);
        }

        public async Task<ImplantacaoDto> PausarAsync(Guid id, PausaImplantacaoRequest r, int usuarioId, CancellationToken ct = default)
        {
            var estado = await EstadoAsync(id, ct);
            ExigirImplantacao(estado, "Só a implantação pode ser pausada aqui.");
            var motivo = Motivo(r.Motivo);
            if (r.Ate is not { } ate || ate <= DateOnly.FromDateTime(Agora.UtcDateTime))
                throw Recusa("DATA_INVALIDA", "Informe até quando, em uma data futura.");
            var fatos = await _store.FatosAsync(estado, ct);
            if (fatos.PausaAte != ate || fatos.PausaMotivo != motivo)
            {
                var evento = new EventoNovo(GruposHistorico.Implantacao, "Implantação pausada", $"Até {ate:dd/MM} · {motivo}", usuarioId, Agora);
                if (!await _store.PausarAsync(estado.Id, ate, motivo, evento, ct)) throw Recusa("FASE_MUDOU", "A fase mudou. Atualize a ficha.");
            }
            return await ObterAsync(estado.Id, ct);
        }

        public async Task<ImplantacaoDto> RetomarAsync(Guid id, int usuarioId, CancellationToken ct = default)
        {
            var estado = await EstadoAsync(id, ct);
            ExigirImplantacao(estado, "Só a implantação pode ser retomada aqui.");
            if ((await _store.FatosAsync(estado, ct)).PausaAte != null)
                await _store.PausarAsync(estado.Id, null, null,
                    new EventoNovo(GruposHistorico.Implantacao, "Implantação retomada", null, usuarioId, Agora), ct);
            return await ObterAsync(estado.Id, ct);
        }

        public async Task<bool> MudarPlanoAsync(Guid id, MudarPlanoRequest r, int usuarioId, CancellationToken ct = default)
        {
            var estado = await EstadoAsync(id, ct);
            ExigirOperando(estado);
            var loja = ExigirLoja(estado);
            var plano = (r.Plano ?? string.Empty).Trim().ToLowerInvariant();
            if (Array.IndexOf(SituacoesComerciais.Planos, plano) < 0) throw Recusa("PLANO_INVALIDO", "Escolha um plano do catálogo.");
            var motivo = Motivo(r.Motivo);
            if (string.Equals(await _store.PlanoAtualAsync(loja, ct), plano, StringComparison.OrdinalIgnoreCase)) return false;
            await _acoes.MudarPlanoAsync(loja, plano, motivo, usuarioId, ct);
            await _store.RegistrarEventoAsync(estado.Id,
                new EventoNovo(GruposHistorico.Marco, "Plano mudou", $"Plano {HistoricoRegras.Palavra(plano)} · {motivo}", usuarioId, Agora), ct);
            return true;
        }

        public async Task<DescontoDto> DarDescontoAsync(Guid id, DescontoRequest r, int usuarioId, CancellationToken ct = default)
        {
            var estado = await EstadoAsync(id, ct);
            ExigirOperando(estado);
            if (r.Valor is not > 0 or > 100_000) throw Recusa("VALOR_INVALIDO", "Informe quanto é o desconto.");
            if (r.Meses is not (>= 1 and <= 12)) throw Recusa("MESES_INVALIDOS", "Informe por quantos meses (1 a 12).");
            var motivo = Motivo(r.Motivo);
            var chave = r.ChaveIdempotencia?.Trim();
            if (string.IsNullOrEmpty(chave) || chave.Length > 120)
                throw Recusa("CHAVE_IDEMPOTENCIA_OBRIGATORIA", "Informe a chave de idempotência (até 120 caracteres).");
            var valor = decimal.Round(r.Valor.Value, 2);
            var meses = r.Meses.Value;
            var evento = new EventoNovo(GruposHistorico.Marco, "Desconto combinado",
                $"{HistoricoRegras.Reais(valor)} por {meses} {(meses == 1 ? "mês" : "meses")} · {motivo}", usuarioId, Agora);
            var novo = await _store.RegistrarDescontoAsync(estado.Id, valor, meses, motivo, chave, evento, ct);
            // So registra o combinado: a cobranca continua sendo alterada por uma pessoa.
            return new DescontoDto(estado.Id, valor, meses, motivo, !novo, false);
        }

        // ---- apoio

        /// <summary>Acompanhamento ja conciliado com a situacao da loja.</summary>
        private async Task<AcompanhamentoEstado> EstadoAsync(Guid id, CancellationToken ct)
        {
            var estado = await _acompanhamento.ResolverAsync(id, ct)
                ?? throw new AcompanhamentoException(404, CodigosAcompanhamento.NaoEncontrado, "Loja ou oportunidade não encontrada.");
            await using var tx = await _acompanhamento.AbrirAsync(estado.Id, ct);
            var atual = tx.Estado;
            await tx.CommitAsync(ct);
            return atual;
        }

        private static AcompanhamentoException Recusa(string codigo, string mensagem) => new(422, codigo, mensagem);

        private static string Motivo(string? motivo) =>
            string.IsNullOrWhiteSpace(motivo) ? throw Recusa("MOTIVO_OBRIGATORIO", "Informe o motivo.") : motivo.Trim();

        private static Guid ExigirLoja(AcompanhamentoEstado e) =>
            e.EstabelecimentoId ?? throw Recusa("LOJA_NAO_CRIADA", "A loja ainda não foi criada.");

        private static void ExigirImplantacao(AcompanhamentoEstado e, string mensagem, string codigo = "FORA_DA_IMPLANTACAO")
        {
            if (e.Fase != F.Implantacao) throw Recusa(codigo, mensagem);
        }

        private static void ExigirOperando(AcompanhamentoEstado e)
        {
            if (e.Fase != F.Operando) throw Recusa("FORA_DE_OPERANDO", "Essa ação é de loja operando.");
        }

        private static void ValidarHorario(IReadOnlyList<HorarioDiaRequest>? horario)
        {
            if (horario == null) return;
            var ok = horario.Select(h => h.DiaSemana).Distinct().Count() == horario.Count
                     && horario.All(h => h.DiaSemana is >= 0 and <= 6 && (h.Fechado || (Hora(h.Abre) && Hora(h.Fecha) && h.Abre != h.Fecha)));
            if (!ok) throw Recusa("HORARIO_INVALIDO", "Confira o horário: um dia por linha (0 = segunda), com hora de abrir e fechar (HH:mm).");
        }

        private static bool Hora(string? valor) => TimeOnly.TryParseExact(valor, "HH:mm", out _);
    }
}

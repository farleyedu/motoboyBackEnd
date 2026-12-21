using System;
using System.Collections.Generic;
using System.Text.Json;
using APIBack.DTOs.Gestao;

namespace APIBack.Service
{
    // Tudo o que a tela "App do motoboy" precisa saber, já lido. As regras (AppMotoboyRegras) não tocam no banco.

    /// <summary>Um campo anotado à mão: o valor, quando e por quem.</summary>
    public sealed record Anotacao(JsonElement Valor, DateTimeOffset Em, string? Quem);

    /// <summary>Uma fonte. Se <see cref="Falhou"/>, <see cref="Dados"/> é a última leitura boa (ou nulo, se nunca houve).</summary>
    public sealed record Leitura<T>(T? Dados, DateTimeOffset? LidoEm, bool Falhou) where T : class;

    public sealed class LinhaDeMotoboy
    {
        public int Id { get; set; }
        public string Nome { get; set; } = "";
        public string? Avatar { get; set; }
        public string? Loja { get; set; }
        public bool TurnoAberto { get; set; }
        public bool Pausado { get; set; }
        public string? TipoDeAparelho { get; set; }
        public DateTimeOffset? UltimoContato { get; set; }
        public bool EmRota { get; set; }
        public DateTimeOffset? UltimoTurnoEm { get; set; }
    }

    public sealed class LinhaDeTurnoAberto
    {
        public string? TipoDeAparelho { get; set; }
        public DateTimeOffset? UltimaPosicao { get; set; }
    }

    public sealed class LinhaDeTurnoCaido
    {
        public DateTimeOffset Data { get; set; }
        public string Motoboy { get; set; } = "";
        public string Loja { get; set; } = "";
        public string Motivo { get; set; } = "";
        public int Pedidos { get; set; }
        public string? Plataforma { get; set; }
    }

    public sealed class NumerosDaSaude
    {
        public int Motoboys { get; set; }
        public int Turnos { get; set; }
        public int CaidosComPedido { get; set; }
        public IReadOnlyList<LinhaDeTurnoCaido> UltimosCaidos { get; set; } = Array.Empty<LinhaDeTurnoCaido>();
        public int Enviadas { get; set; }
        public int Falharam { get; set; }
        public IReadOnlyList<LinhaDeTurnoAberto> TurnosAbertos { get; set; } = Array.Empty<LinhaDeTurnoAberto>();
    }

    /// <summary>O que o próprio servidor sabe de si. Das chaves, só se existem.</summary>
    public sealed record ServidorInfo(
        DateTimeOffset NoArDesde, string? Commit, bool ChaveMaps, bool ChavesDeNotificacao,
        bool TokenExpo, bool TokenGithub, bool TokenVercel, bool ContaGoogle);

    /// <summary>Mudanças que nenhuma versão gerada tem. Nulo nas leituras = ainda não se sabe (GitHub é a Parte B).</summary>
    public sealed record CodigoPendente(IReadOnlyList<MudancaNoCodigo> Mudancas);

    public sealed class AppMotoboyLeituras
    {
        public required DateTimeOffset Agora { get; init; }
        public required Leitura<IReadOnlyDictionary<string, Anotacao>> Manual { get; init; }
        public required Leitura<IReadOnlyList<EventoApp>> Historico { get; init; }
        public required Leitura<IReadOnlyList<LinhaDeMotoboy>> Motoboys { get; init; }
        public required Leitura<NumerosDaSaude> Saude { get; init; }
        public required ServidorInfo Servidor { get; init; }
        public CodigoPendente? Codigo { get; init; }
        /// <summary>Nulo até o app informar a própria versão (Etapa 1 do plano).</summary>
        public IReadOnlyList<MotoboysNaVersao>? MotoboysPorVersao { get; init; }
        /// <summary>Sem contato há mais que isto: sem sinal.</summary>
        public int PresencaSegundos { get; init; } = 720;
        /// <summary>Posição mais velha que isto: GPS atrasado.</summary>
        public int PosicaoRecenteSegundos { get; init; } = 120;
    }
}

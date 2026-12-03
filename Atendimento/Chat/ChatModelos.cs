using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace APIBack.Atendimento.Chat;

/// <summary>Mídia de uma mensagem. <see cref="Url"/> é sempre a rota autenticada do painel, nunca um endereço público.</summary>
public sealed class MidiaDto
{
    /// <summary>imagem, audio, video, arquivo ou figurinha.</summary>
    public string Tipo { get; set; } = TiposDeMidia.Arquivo;
    public string Url { get; set; } = string.Empty;
    public string? Mime { get; set; }
    public string? Nome { get; set; }
    public long? Bytes { get; set; }
    public int? DuracaoSegundos { get; set; }
    /// <summary>Falso quando o link da Meta venceu antes da cópia ou o arquivo passa do limite.</summary>
    public bool Disponivel { get; set; } = true;
}

public sealed record LocalDto(double Lat, double Lng, string? Nome, string? Endereco);
public sealed record ContatoDto(string? Nome, IReadOnlyList<string> Telefones);
/// <summary>autor: cliente, humano, robo, sistema ou motoboy.</summary>
public sealed record CitadaDto(Guid? Id, string? Autor, string Texto);
public sealed record ReacaoDto(string Emoji, string Autor);

/// <summary>
/// Acontecimento da conversa ou do pedido, entre as mensagens. Tipos da conversa: assumida, passada, devolvida, transferida, encerrada,
/// reaberta. Do pedido: pedido_criado, pedido_pronto, pedido_pronto_desfeito, pedido_saiu, pedido_entregue, pedido_cancelado,
/// pedido_endereco.
/// </summary>
public sealed class MarcoDto
{
    /// <summary>Estável: o mesmo acontecimento tem o mesmo id em qualquer página.</summary>
    public string Id { get; set; } = string.Empty;
    public string Tipo { get; set; } = string.Empty;
    public DateTime Em { get; set; }
    public string Texto { get; set; } = string.Empty;
    public string? Ator { get; set; }
    public int? PedidoId { get; set; }
}

public sealed class PedidoAtivoDto
{
    public int Id { get; set; }
    /// <summary>0 recebido, 1 preparo, 2 pronto, 3 na rua (<see cref="EtapaDoPedido"/>).</summary>
    public int Etapa { get; set; }
    public string Status { get; set; } = string.Empty;
    public decimal? Total { get; set; }
    public bool Pago { get; set; }
    public int? MotoboyId { get; set; }
    /// <summary>retirada ou delivery; nulo = desconhecida.</summary>
    public string? Modalidade { get; set; }
    public DateTimeOffset? ProntoEm { get; set; }
}

/// <summary>O que a fila precisa saber de uma conversa para se reordenar sem recarregar.</summary>
public sealed class ResumoDaFila
{
    public Guid Id { get; set; }
    public string Estado { get; set; } = string.Empty;
    public int? IdAgenteAtribuido { get; set; }
    public int? AgenteUsuarioId { get; set; }
    public string? AgenteNome { get; set; }
    public DateTime? AguardandoDesde { get; set; }
    public PedidoAtivoDto? PedidoAtivo { get; set; }
    public int PedidosAtivos { get; set; }
    /// <summary>Ultima mensagem recebida do cliente (relogio do servidor); a janela de 24 h conta daqui.</summary>
    public DateTime? JanelaFim { get; set; }
    public DateTime? UltimaEntrada { get; set; }
}

public sealed class MensagemEncontradaDto
{
    public Guid Id { get; set; }
    public Guid ConversaId { get; set; }
    public string Autor { get; set; } = string.Empty;
    public string CriadaPor { get; set; } = string.Empty;
    public string Tipo { get; set; } = "texto";
    public string Conteudo { get; set; } = string.Empty;
    public DateTime DataCriacao { get; set; }
}

public sealed class BuscaDeMensagensDto
{
    public IReadOnlyList<MensagemEncontradaDto> Itens { get; set; } = Array.Empty<MensagemEncontradaDto>();
    public bool HasMore { get; set; }
    /// <summary>Passe em <c>before</c> para a próxima página.</summary>
    public string? Cursor { get; set; }
}

public sealed class ReagirRequest
{
    /// <summary>Vazio ou nulo tira a reação.</summary>
    public string? Emoji { get; set; }
}

public static class TiposDeMidia
{
    public const string Imagem = "imagem", Audio = "audio", Video = "video", Arquivo = "arquivo", Figurinha = "figurinha", Local = "local", Contato = "contato";

    public static bool TemArquivo(string tipo) => tipo is not (Local or Contato);

    /// <summary>Texto curto que aparece na tela antiga, na prévia da lista e na citação.</summary>
    public static string Reserva(string tipo) => tipo switch
    {
        Imagem => "Foto",
        Audio => "Áudio",
        Video => "Vídeo",
        Figurinha => "Figurinha",
        Local => "Localização",
        Contato => "Contato",
        _ => "Documento",
    };
}

/// <summary>Linha de mídia guardada no banco, com o que o servidor precisa para abrir o arquivo (não vai para a tela).</summary>
public sealed class MidiaGuardada
{
    public Guid IdMensagem { get; set; }
    public Guid IdEstabelecimento { get; set; }
    public string Tipo { get; set; } = TiposDeMidia.Arquivo;
    public string? Mime { get; set; }
    public string? Nome { get; set; }
    public long? Bytes { get; set; }
    public int? DuracaoSegundos { get; set; }
    public string? Legenda { get; set; }
    public string? ProvedorMidiaId { get; set; }
    public string? PhoneNumberId { get; set; }
    public string? Dados { get; set; }
    public Guid? IdArquivo { get; set; }
    public string? Chave { get; set; }
    public string Situacao { get; set; } = SituacoesDeMidia.Guardada;
    public int Tentativas { get; set; }
}

public static class SituacoesDeMidia
{
    public const string Pendente = "pendente", Guardada = "guardada", Remota = "remota", Perdida = "perdida", Grande = "grande";
    public static bool Disponivel(string? situacao) => situacao is not (Perdida or Grande);
}

/// <summary>Arquivo enviado pela loja (tabela chat_arquivo).</summary>
public sealed class ArquivoDoChat
{
    public const string R2 = "r2", Disco = "disco";
    public Guid Id { get; set; }
    public Guid IdEstabelecimento { get; set; }
    public Guid IdConversa { get; set; }
    public string Armazenamento { get; set; } = Disco;
    public string Chave { get; set; } = string.Empty;
    public string Nome { get; set; } = string.Empty;
    public string Mime { get; set; } = "application/octet-stream";
    public long Bytes { get; set; }
    public int? CriadoPor { get; set; }
}

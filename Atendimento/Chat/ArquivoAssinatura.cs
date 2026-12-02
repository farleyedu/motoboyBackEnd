using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace APIBack.Atendimento.Chat;

/// <summary>Confere o conteúdo de verdade do arquivo (assinatura), não só a extensão nem o tipo que o navegador declarou.</summary>
public static class ArquivoAssinatura
{
    /// <summary>Tipo real, ou nulo quando o conteúdo não é um dos formatos aceitos pelo atendimento.</summary>
    /// <param name="audio">A pessoa gravou áudio: WebM e MP4 sem imagem contam como áudio.</param>
    public static string? Detectar(byte[] dados, string? extensao, bool audio = false)
    {
        var ext = (extensao ?? string.Empty).Trim().ToLowerInvariant();
        if (dados.Length < 4) return ext == ".txt" && TextoSimples(dados) ? "text/plain" : null;
        if (Comeca(dados, 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)) return "image/png";
        if (Comeca(dados, 0xFF, 0xD8, 0xFF)) return "image/jpeg";
        if (Ascii(dados, 0, "GIF87a") || Ascii(dados, 0, "GIF89a")) return "image/gif";
        if (Ascii(dados, 0, "RIFF") && Ascii(dados, 8, "WEBP")) return "image/webp";
        if (Ascii(dados, 0, "RIFF") && Ascii(dados, 8, "WAVE")) return "audio/wav";
        if (Ascii(dados, 0, "%PDF-")) return "application/pdf";
        if (Ascii(dados, 0, "OggS")) return "audio/ogg";
        if (Ascii(dados, 0, "#!AMR")) return "audio/amr";
        if (Comeca(dados, 0x1A, 0x45, 0xDF, 0xA3)) return audio || ext == ".weba" ? "audio/webm" : "video/webm";
        if (Ascii(dados, 4, "ftyp"))
        {
            var marca = Ascii(dados, 8, "M4A ") || Ascii(dados, 8, "M4B ");
            if (marca || audio || ext is ".m4a") return "audio/mp4";
            return Ascii(dados, 8, "heic") || Ascii(dados, 8, "heix") || Ascii(dados, 8, "mif1") || Ascii(dados, 8, "avif") ? null : "video/mp4";
        }
        if (Ascii(dados, 0, "ID3") || dados[0] == 0xFF && (dados[1] & 0xE0) == 0xE0)
            return (dados[1] & 0x06) == 0 && dados[0] == 0xFF ? "audio/aac" : "audio/mpeg";
        if (Comeca(dados, 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1))
            return ext == ".xls" ? "application/vnd.ms-excel" : ext == ".doc" ? "application/msword" : null;
        if (Comeca(dados, 0x50, 0x4B, 0x03, 0x04)) return Office(dados);
        return ext == ".txt" && TextoSimples(dados) ? "text/plain" : null;
    }

    /// <summary>imagem, audio, video ou arquivo.</summary>
    public static string TipoDeMidia(string? mime) =>
        mime == null ? TiposDeMidia.Arquivo
        : mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase) ? TiposDeMidia.Imagem
        : mime.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) ? TiposDeMidia.Audio
        : mime.StartsWith("video/", StringComparison.OrdinalIgnoreCase) ? TiposDeMidia.Video
        : TiposDeMidia.Arquivo;

    public static string Extensao(string? mime) => mime?.ToLowerInvariant() switch
    {
        "image/png" => ".png", "image/jpeg" => ".jpg", "image/gif" => ".gif", "image/webp" => ".webp",
        "audio/ogg" => ".ogg", "audio/mpeg" => ".mp3", "audio/mp4" => ".m4a", "audio/aac" => ".aac", "audio/amr" => ".amr", "audio/wav" => ".wav", "audio/webm" => ".weba",
        "video/mp4" => ".mp4", "video/webm" => ".webm", "video/3gpp" => ".3gp",
        "application/pdf" => ".pdf", "text/plain" => ".txt", "application/msword" => ".doc", "application/vnd.ms-excel" => ".xls",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => ".docx",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" => ".xlsx",
        "application/vnd.openxmlformats-officedocument.presentationml.presentation" => ".pptx",
        _ => ".bin",
    };

    /// <summary>Só estes abrem dentro do navegador; o resto é sempre download, para nenhum arquivo de cliente rodar como página.</summary>
    public static bool AbreNoNavegador(string? mime) => mime?.ToLowerInvariant() is
        "image/png" or "image/jpeg" or "image/gif" or "image/webp" or "audio/ogg" or "audio/mpeg" or "audio/mp4" or "audio/aac" or "audio/amr" or "audio/wav" or "audio/webm"
        or "video/mp4" or "video/webm" or "video/3gpp" or "application/pdf";

    private static string? Office(byte[] dados)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(dados, writable: false), ZipArchiveMode.Read);
            if (zip.GetEntry("[Content_Types].xml") == null) return null;
            // Macro embutida não entra.
            if (zip.Entries.Any(e => e.FullName.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase))) return null;
            if (zip.GetEntry("word/document.xml") != null) return "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
            if (zip.GetEntry("xl/workbook.xml") != null) return "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
            return zip.GetEntry("ppt/presentation.xml") != null ? "application/vnd.openxmlformats-officedocument.presentationml.presentation" : null;
        }
        catch (InvalidDataException) { return null; }
    }

    private static bool TextoSimples(byte[] dados)
    {
        if (dados.Length == 0 || dados.Any(b => b == 0 || b < 0x20 && b is not (0x09 or 0x0A or 0x0D or 0x0C or 0x1B))) return false;
        string inicio;
        try { inicio = new UTF8Encoding(false, true).GetString(dados); }
        catch (DecoderFallbackException) { inicio = Encoding.Latin1.GetString(dados); }
        var limpo = inicio.TrimStart('﻿', ' ', '\t', '\r', '\n');
        return !(limpo.StartsWith("<!doctype", StringComparison.OrdinalIgnoreCase) || limpo.StartsWith("<html", StringComparison.OrdinalIgnoreCase)
            || limpo.StartsWith("<script", StringComparison.OrdinalIgnoreCase) || limpo.StartsWith("<svg", StringComparison.OrdinalIgnoreCase) || limpo.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase));
    }

    private static bool Comeca(byte[] dados, params byte[] assinatura) => dados.Length >= assinatura.Length && dados.AsSpan(0, assinatura.Length).SequenceEqual(assinatura);

    private static bool Ascii(byte[] dados, int posicao, string texto) =>
        dados.Length >= posicao + texto.Length && dados.AsSpan(posicao, texto.Length).SequenceEqual(Encoding.ASCII.GetBytes(texto));
}

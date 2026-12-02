using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using APIBack.Atendimento.Chat;
using APIBack.Automation.Dtos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace APIBack.Automation.Services
{
    /// <summary>
    /// Anexo que a loja envia na conversa. Com o R2 do atendimento configurado (Chat__R2__*), o arquivo vai para lá, com chave da loja, e
    /// a tela abre pela rota autenticada; a Meta busca por um link assinado de vida curta. Sem R2, fica no disco como sempre (wwwroot/uploads).
    /// O conteúdo é conferido pela assinatura do arquivo, não pela extensão.
    /// </summary>
    public class ConversaAnexoService
    {
        private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".png", ".jpg", ".jpeg", ".webp", ".gif",
            ".doc", ".docx", ".xls", ".xlsx", ".txt", ".mp4", ".mp3", ".ogg",
            ".webm", ".weba", ".m4a", ".aac", ".amr", ".wav", ".pptx", ".oga", ".opus",
        };

        private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".webp", ".gif"
        };

        public const long MaxFileSizeBytes = 16 * 1024 * 1024;

        private readonly IWebHostEnvironment _environment;
        private readonly IConfiguration _configuration;
        private readonly IArmazenamentoDoAtendimento? _armazenamento;
        private readonly ArquivosDoChatRepositorio? _arquivos;
        private readonly APIBack.Service.CommunicationAudioConverter? _audio;

        public ConversaAnexoService(IWebHostEnvironment environment, IConfiguration configuration, IArmazenamentoDoAtendimento? armazenamento = null,
            ArquivosDoChatRepositorio? arquivos = null, APIBack.Service.CommunicationAudioConverter? audio = null)
        {
            _environment = environment;
            _configuration = configuration;
            _armazenamento = armazenamento;
            _arquivos = arquivos;
            _audio = audio;
        }

        /// <param name="audio">A pessoa gravou um áudio de voz: webm/ogg/wav do navegador viram m4a, que o WhatsApp aceita como áudio.</param>
        public async Task<ConversaAnexoResponseDto> SalvarAsync(Guid idConversa, IFormFile file, CancellationToken cancellationToken = default,
            Guid? idEstabelecimento = null, int? usuarioId = null, bool audio = false)
        {
            if (file == null || file.Length <= 0)
                throw new ConversationManagementException(422, "Arquivo invalido.");

            if (file.Length > MaxFileSizeBytes)
                throw new ConversationManagementException(422, "Arquivo excede o limite de 16 MB.");

            var extension = Path.GetExtension(file.FileName);
            if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
                throw new ConversationManagementException(422, "Tipo de arquivo nao permitido.");

            if (idEstabelecimento.HasValue && _arquivos != null && !await _arquivos.ConversaDaLojaAsync(idEstabelecimento.Value, idConversa))
                throw new ConversationManagementException(404, "Conversa nao encontrada.");

            byte[] conteudo;
            await using (var leitura = file.OpenReadStream())
            using (var memoria = new MemoryStream())
            {
                await leitura.CopyToAsync(memoria, cancellationToken);
                conteudo = memoria.ToArray();
            }

            var mime = ArquivoAssinatura.Detectar(conteudo, extension, audio)
                ?? throw new ConversationManagementException(422, "O conteudo do arquivo nao confere com um formato aceito.", "CHAT_FILE_INVALID");
            if (ImageExtensions.Contains(extension) && !mime.StartsWith("image/", StringComparison.Ordinal))
                throw new ConversationManagementException(422, "O conteudo do arquivo nao e uma imagem.", "CHAT_FILE_INVALID");

            var nome = Path.GetFileName(file.FileName);
            if (audio || mime.StartsWith("audio/", StringComparison.Ordinal))
            {
                if (!mime.StartsWith("audio/", StringComparison.Ordinal))
                    throw new ConversationManagementException(422, "O arquivo gravado nao e um audio.", "CHAT_AUDIO_INVALID");
                if (APIBack.Service.CommunicationAudioConverter.NeedsConversion(mime) || mime == "audio/webm")
                {
                    if (_audio == null) throw new ConversationManagementException(503, "O processamento de audio esta indisponivel.", "CHAT_AUDIO_PROCESSOR_UNAVAILABLE");
                    try { conteudo = await _audio.ConvertAsync(conteudo, cancellationToken); }
                    catch (APIBack.Service.DeliveryDomainException ex) { throw new ConversationManagementException(ex.StatusCode, ex.Message, ex.Code); }
                    mime = "audio/mp4";
                    nome = Path.ChangeExtension(nome, ".m4a");
                }
            }
            if (nome.Length > 160) nome = nome[^160..];

            var id = Guid.NewGuid();
            var usarR2 = _armazenamento is { Configurado: true } && idEstabelecimento.HasValue && _arquivos != null && await _arquivos.DisponivelAsync();
            string chave;
            string url;
            if (usarR2)
            {
                chave = _armazenamento!.Chave(idEstabelecimento!.Value, idConversa, id, ArquivoAssinatura.Extensao(mime));
                await _armazenamento.GuardarAsync(chave, conteudo, mime, cancellationToken);
                url = BuildPublicUrl($"conversas/{idConversa}/anexos/{id}");
            }
            else
            {
                var root = _environment.WebRootPath;
                if (string.IsNullOrWhiteSpace(root))
                    root = Path.Combine(AppContext.BaseDirectory, "wwwroot");

                var relativeFolder = Path.Combine("uploads", "conversas", idConversa.ToString("N"));
                var fullFolder = Path.Combine(root, relativeFolder);
                Directory.CreateDirectory(fullFolder);

                var storedName = $"{Guid.NewGuid():N}{ArquivoAssinatura.Extensao(mime)}";
                await File.WriteAllBytesAsync(Path.Combine(fullFolder, storedName), conteudo, cancellationToken);
                chave = Path.Combine(relativeFolder, storedName).Replace("\\", "/");
                url = BuildPublicUrl(chave);
            }

            if (idEstabelecimento.HasValue && _arquivos != null && await _arquivos.DisponivelAsync())
                await _arquivos.GravarAsync(new ArquivoDoChat
                {
                    Id = id, IdEstabelecimento = idEstabelecimento.Value, IdConversa = idConversa, Armazenamento = usarR2 ? ArquivoDoChat.R2 : ArquivoDoChat.Disco,
                    Chave = chave, Nome = nome, Mime = mime, Bytes = conteudo.LongLength, CriadoPor = usuarioId,
                });

            return new ConversaAnexoResponseDto
            {
                Id = id,
                Nome = nome,
                Url = url,
                ContentType = mime,
                Tamanho = conteudo.LongLength,
                Tipo = ArquivoAssinatura.TipoDeMidia(mime),
            };
        }

        public bool IsImage(string? contentType, string? url)
        {
            if (!string.IsNullOrWhiteSpace(contentType))
            {
                return contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
            }

            if (!string.IsNullOrWhiteSpace(url))
            {
                var ext = Path.GetExtension(new Uri(url).AbsolutePath);
                return ImageExtensions.Contains(ext);
            }

            return false;
        }

        /// <summary>Link que a Meta usa para buscar o arquivo: assinado e curto no R2; o endereço público de sempre no disco.</summary>
        public string LinkParaMeta(ArquivoDoChat arquivo) =>
            arquivo.Armazenamento == ArquivoDoChat.R2 && _armazenamento is { Configurado: true }
                ? _armazenamento.LinkParaMeta(arquivo.Chave)
                : BuildPublicUrl(arquivo.Chave);

        /// <summary>Bytes do arquivo para a rota autenticada. Nulo quando ele não existe mais.</summary>
        public async Task<byte[]?> LerAsync(ArquivoDoChat arquivo, CancellationToken ct)
        {
            if (arquivo.Armazenamento == ArquivoDoChat.R2)
            {
                if (_armazenamento == null || !_armazenamento.DaLoja(arquivo.IdEstabelecimento, arquivo.Chave)) return null;
                return await _armazenamento.LerAsync(arquivo.Chave, ct);
            }
            var root = _environment.WebRootPath;
            if (string.IsNullOrWhiteSpace(root)) root = Path.Combine(AppContext.BaseDirectory, "wwwroot");
            var pasta = Path.GetFullPath(Path.Combine(root, "uploads", "conversas"));
            var caminho = Path.GetFullPath(Path.Combine(root, arquivo.Chave));
            if (!caminho.StartsWith(pasta + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(caminho)) return null;
            return await File.ReadAllBytesAsync(caminho, ct);
        }

        private string BuildPublicUrl(string relativePath)
        {
            var baseUrl = _configuration["App:BaseUrl"]?.TrimEnd('/');
            if (string.IsNullOrWhiteSpace(baseUrl))
                baseUrl = _configuration["ASPNETCORE_URLS"]?.Split(';')[0].TrimEnd('/');

            if (!string.IsNullOrWhiteSpace(baseUrl))
                return $"{baseUrl}/{relativePath}";

            return "/" + relativePath;
        }
    }
}

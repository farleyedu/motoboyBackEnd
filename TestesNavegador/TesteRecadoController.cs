using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using APIBack.DTOs.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace APIBack.TestesNavegador;

/// <summary>
/// Recado do teste no navegador: o bloco <c>zippy_resultado</c> chega direto, sem login (decisão do dono em 10/12/2026),
/// e aparece em Gestão > Testes como "enviado sem login". Só grava resultado de teste: não lê, não apaga, não dá ok e
/// não mexe em caminho com o ok do dono. Quem envia: zippy-admin/scripts/enviar-resultado.mjs.
/// </summary>
[ApiController]
public sealed class TesteRecadoController : ControllerBase
{
    public const string Limite = "testes-recado";

    private readonly TesteResultadoStore _store;

    public TesteRecadoController(TesteResultadoStore store) => _store = store;

    // O filtro global de login (APIBack.Attributes.AuthorizeAttribute) respeita [AllowAnonymous].
    [AllowAnonymous]
    [HttpPost("api/testes/recado")]
    [EnableRateLimiting(Limite)]
    [RequestSizeLimit(TesteRecadoRegras.MaxBytes)]
    public async Task<IActionResult> Receber()
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            if (Request.ContentLength > TesteRecadoRegras.MaxBytes) throw new TesteResultadoException(Grande, 413);
            using var corpo = await LerAsync();
            var (itens, recusados) = TesteRecadoRegras.Ler(corpo.RootElement);
            var (gravados, recusadosNoBanco) = await _store.GravarRecadoAsync(itens, HttpContext.RequestAborted);
            recusados.AddRange(recusadosNoBanco);

            var resposta = new TesteRecadoResposta(gravados.Count, gravados, recusados);
            if (gravados.Count > 0) return Ok(ApiResponse<TesteRecadoResposta>.Ok(resposta));
            var status = recusados.Any(r => r.Status == 409) ? 409 : 400;
            return StatusCode(status, ApiResponse<TesteRecadoResposta>.Fail("Nenhum caminho foi gravado.", "NADA_GRAVADO", resposta));
        }
        catch (TesteResultadoException ex)
        {
            return StatusCode(ex.Status, ApiResponse<object>.Fail(ex.Message));
        }
    }

    private const string Grande = "O bloco passa de 256 KB.";

    /// <summary>Lê o corpo até o limite (também quando vem sem Content-Length) e confere que é JSON.</summary>
    private async Task<JsonDocument> LerAsync()
    {
        using var buffer = new MemoryStream();
        var pedaco = new byte[16 * 1024];
        int lidos;
        try
        {
            while ((lidos = await Request.Body.ReadAsync(pedaco, HttpContext.RequestAborted)) > 0)
            {
                if (buffer.Length + lidos > TesteRecadoRegras.MaxBytes) throw new TesteResultadoException(Grande, 413);
                buffer.Write(pedaco, 0, lidos);
            }
        }
        catch (BadHttpRequestException)
        {
            throw new TesteResultadoException(Grande, 413);
        }
        if (buffer.Length == 0) throw new TesteResultadoException("Corpo vazio: envie o bloco zippy_resultado.");
        try
        {
            return JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = 32 });
        }
        catch (JsonException)
        {
            throw new TesteResultadoException("O corpo não é um JSON válido.");
        }
    }
}

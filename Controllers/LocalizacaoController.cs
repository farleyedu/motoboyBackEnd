using System.Threading.Tasks;
using APIBack.Service.Endereco;
using APIBack.Service.Interface;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers
{
    /// <summary>
    /// Rota LEGADA de busca de ponto por texto livre. Continua respondendo com { latitude, longitude } enquanto os consumidores
    /// migram para /api/endereco (EnderecoController, a referencia canonica). Diferenca para quem ja a usava: 404 so quando o
    /// endereco realmente nao existe; mapa fora do ar, chave ausente ou limite do mes voltam 503 com <c>code</c> proprio.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    public class LocalizacaoController : Controller
    {
        private readonly ILocalizacaoService _service;

        public LocalizacaoController(ILocalizacaoService service)
        {
            _service = service;
        }

        // Buscar o ponto de um endereco e basico: basta estar logado, com qualquer plano ou fase.
        [HttpGet]
        [APIBack.Attributes.Authorize]
        public async Task<IActionResult> Get([FromQuery] string endereco)
        {
            if (string.IsNullOrWhiteSpace(endereco))
            {
                return BadRequest("Endereco e obrigatorio.");
            }

            var consulta = await _service.ConsultarEnderecoAsync(endereco);
            var achado = consulta.Resultado ?? await _service.BuscarAproximadoAsync(endereco);

            if (achado != null && CoordenadaRules.TentarLer(achado.Latitude, out var lat) && CoordenadaRules.TentarLer(achado.Longitude, out var lng)
                && CoordenadaRules.Valida(lat, lng))
            {
                return Ok(new
                {
                    latitude = achado.Latitude,
                    longitude = achado.Longitude,
                    // Campos novos (os antigos continuam iguais): quem nao confirma o ponto no mapa nao pode tratar "aproximado" como exato.
                    exata = achado.Exata,
                    status = achado.Exata ? ResultadoLocalizacao.Encontrado : ResultadoLocalizacao.Aproximado
                });
            }

            var status = consulta.Status == "unavailable"
                ? consulta.Causa switch
                {
                    GeocodeCausa.Configuracao => ResultadoLocalizacao.Configuracao,
                    GeocodeCausa.Quota => ResultadoLocalizacao.Quota,
                    _ => ResultadoLocalizacao.Indisponivel
                }
                : ResultadoLocalizacao.NaoEncontrado;
            var corpo = new { success = false, error = ResultadoLocalizacao.Mensagem(status), code = status };
            return status == ResultadoLocalizacao.NaoEncontrado ? NotFound(corpo) : StatusCode(503, corpo);
        }
    }
}

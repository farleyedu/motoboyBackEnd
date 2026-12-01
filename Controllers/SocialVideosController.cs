using APIBack.Attributes;
using APIBack.DTOs.Common;
using APIBack.Extensions;
using APIBack.Social.Nucleo;
using APIBack.Social.Processamento;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers;

[ApiController]
[Route("api/social/videos")]
[RequireModule(SocialPermissoes.Modulo)]
public sealed class SocialVideosController(ISocialProcessamentoService videos) : ControllerBase
{
    [HttpGet]
    [RequirePermission(SocialPermissoes.Modulo,SocialPermissoes.Visualizar)]
    public Task<IActionResult> Lista()=>Run((l,u,ct)=>videos.Listar(l,u,ct));
    [HttpGet("{id:long}")]
    [RequirePermission(SocialPermissoes.Modulo,SocialPermissoes.Visualizar)]
    public Task<IActionResult> Video(long id)=>Run((l,_,ct)=>videos.Obter(l,id,ct));
    [HttpGet("{id:long}/cortes")]
    [RequirePermission(SocialPermissoes.Modulo,SocialPermissoes.Visualizar)]
    public Task<IActionResult> Cortes(long id)=>Run((l,_,ct)=>videos.Cortes(l,id,ct));
    [HttpGet("{id:long}/transcricao")]
    [RequirePermission(SocialPermissoes.Modulo,SocialPermissoes.Visualizar)]
    public Task<IActionResult> Transcricao(long id)=>Run((l,_,ct)=>videos.Transcricao(l,id,ct));
    [HttpGet("{id:long}/transcricao.{formato:regex(^(srt|vtt|txt)$)}")]
    [RequirePermission(SocialPermissoes.Modulo,SocialPermissoes.Visualizar)]
    public async Task<IActionResult> Exportar(long id,string formato)
    {
        if(HttpContext.GetEstabelecimentoId() is not Guid loja)return Unauthorized(ApiResponse<object>.Fail("Entre de novo.","NAO_AUTENTICADO"));
        try { var texto=await videos.Exportar(loja,id,formato,HttpContext.RequestAborted); return Content(texto,formato=="vtt"?"text/vtt":"text/plain; charset=utf-8"); }
        catch(SocialException ex){return StatusCode(ex.Status,ApiResponse<object>.Fail(ex.Message,ex.Codigo,ex.Detalhes));}
    }
    [HttpPost]
    [RequirePermission(SocialPermissoes.Modulo,SocialPermissoes.Editar)]
    public Task<IActionResult> Criar([FromBody] NovoVideoRequest req)=>Run((l,u,ct)=>videos.Criar(l,u,req,ct));
    [HttpPost("{id:long}/reprocessar")]
    [RequirePermission(SocialPermissoes.Modulo,SocialPermissoes.Editar)]
    public Task<IActionResult> Reprocessar(long id,[FromBody] ReprocessarRequest req)=>Run(async(l,u,ct)=>{await videos.Reprocessar(l,u,id,req,ct);return new{ok=true};});

    private async Task<IActionResult> Run<T>(Func<Guid,int,CancellationToken,Task<T>> f)
    {
        if(HttpContext.GetEstabelecimentoId() is not Guid loja||HttpContext.GetUserId() is not int usuario)return Unauthorized(ApiResponse<object>.Fail("Entre de novo.","NAO_AUTENTICADO"));
        try{return Ok(ApiResponse<object>.Ok((await f(loja,usuario,HttpContext.RequestAborted))!));}
        catch(SocialException ex){return StatusCode(ex.Status,ApiResponse<object>.Fail(ex.Message,ex.Codigo,ex.Detalhes));}
    }
}

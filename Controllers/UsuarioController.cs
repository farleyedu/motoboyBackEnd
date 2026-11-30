using System.Collections.Generic;
using APIBack.Attributes;
using APIBack.Extensions;
using System.Linq;
using APIBack.Model;
using APIBack.Service;
using APIBack.Service.Interface;
using Microsoft.AspNetCore.Mvc;

namespace APIBack.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class UsuarioController : ApiControllerBase
    {
        private readonly IUsuarioService _usuarioService;

        public UsuarioController(IUsuarioService usuarioService)
        {
            _usuarioService = usuarioService;
        }

        // GET: api/usuarios
        [HttpGet]
        [RequirePermission("Configuracoes", "visualizar")]
        public ActionResult<IEnumerable<Usuario>> GetUsuarios()
        {
            // Legacy global endpoint has no tenant scope. Use the scoped management API for store users.
            if (!HttpContext.IsSuperAdmin()) return StatusCode(403);
            var usuarios = _usuarioService.GetUsuarios();
            return Ok(usuarios.Select(u => new { u.Id, u.Nome, u.Email }));
        }

        // GET: api/usuarios/1
        [HttpGet("{id}")]
        [RequirePermission("Configuracoes", "visualizar")]
        public ActionResult<Usuario> GetUsuario(int id)
        {
            // Legacy global endpoint has no tenant scope. Use the scoped management API for store users.
            if (!HttpContext.IsSuperAdmin()) return StatusCode(403);
            var usuario = _usuarioService.GetUsuario(id);
            if (usuario == null)
            {
                return NotFound();
            }

            return Ok(new { usuario.Id, usuario.Nome, usuario.Email });
        }

        // POST: api/usuarios
        [HttpPost]
        [RequirePermission("Configuracoes", "criar")]
        public ActionResult<Usuario> PostUsuario(Usuario usuario)
        {
            // Legacy global endpoint has no tenant scope. Use the scoped management API for store users.
            if (!HttpContext.IsSuperAdmin()) return StatusCode(403);
            try
            {
                _usuarioService.AddUsuario(usuario);
                return CreatedAtAction(nameof(GetUsuario), new { id = usuario.Id }, new { usuario.Id, usuario.Nome, usuario.Email });
            }
            catch (RequestValidationException ex)
            {
                return ValidationErrorResponse(ex);
            }
        }

        // PUT: api/usuarios/1
        [HttpPut("{id}")]
        [RequirePermission("Configuracoes", "editar")]
        public IActionResult PutUsuario(int id, Usuario usuario)
        {
            // Legacy global endpoint has no tenant scope. Use the scoped management API for store users.
            if (!HttpContext.IsSuperAdmin()) return StatusCode(403);
            var usuarioExistente = _usuarioService.GetUsuario(id);
            if (usuarioExistente == null)
            {
                return NotFoundErrorResponse("Usuario nao encontrado.");
            }

            try
            {
                _usuarioService.UpdateUsuario(id, usuario);
                return NoContent();
            }
            catch (RequestValidationException ex)
            {
                return ValidationErrorResponse(ex);
            }
        }

        // DELETE: api/usuarios/1
        [HttpDelete("{id}")]
        [RequirePermission("Configuracoes", "deletar")]
        public IActionResult DeleteUsuario(int id)
        {
            // Legacy global endpoint has no tenant scope. Use the scoped management API for store users.
            if (!HttpContext.IsSuperAdmin()) return StatusCode(403);
            var usuario = _usuarioService.GetUsuario(id);
            if (usuario == null)
            {
                return NotFoundErrorResponse("Usuario nao encontrado.");
            }

            _usuarioService.DeleteUsuario(id);
            return NoContent();
        }
    }
}

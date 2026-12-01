using System.Text.Json;
using Dapper;
using Npgsql;
using APIBack.Social.Arquivos;
using APIBack.Social.Fila;
using APIBack.Social.Nucleo;

namespace APIBack.Social.Processamento;

public sealed record VideoEncontradoRequest(string? Caminho, string? Nome, long Tamanho, string? HashParcial, decimal Duracao,
    string? Resolucao, decimal? Fps, JsonElement TrilhasAudio);
public sealed record UploadWorkerRequest(long VideoId, string? Tipo, long Bytes, string? Mime);
public sealed record NovoVideoRequest(string? Link, long MaquinaId, bool DireitosAceitos = false);
public sealed record ReprocessarRequest(string? Desde);
public sealed record VideoEncontradoDto(long VideoId, bool JaExistia);
public sealed record UploadWorkerDto(string Key, string UrlEnviar);

public interface ISocialProcessamentoService
{
    Task<VideoEncontradoDto> Encontrado(Maquina maquina, VideoEncontradoRequest req, CancellationToken ct);
    Task<UploadWorkerDto> Upload(Maquina maquina, UploadWorkerRequest req, CancellationToken ct);
    Task<object> Regras(Maquina maquina, string? perfil, CancellationToken ct);
    Task Concluir(Maquina maquina, Guid trabalhoId, JsonElement resultado, CancellationToken ct);
    Task Falhar(Maquina maquina, Guid trabalhoId, string erro, CancellationToken ct);
    Task<object> Listar(Guid loja, int usuario, CancellationToken ct);
    Task<object> Obter(Guid loja, long videoId, CancellationToken ct);
    Task<object> Cortes(Guid loja, long videoId, CancellationToken ct);
    Task<object> Transcricao(Guid loja, long videoId, CancellationToken ct);
    Task<string> Exportar(Guid loja, long videoId, string formato, CancellationToken ct);
    Task<object> Criar(Guid loja, int usuario, NovoVideoRequest req, CancellationToken ct);
    Task Reprocessar(Guid loja, int usuario, long videoId, ReprocessarRequest req, CancellationToken ct);
    Task Apagar(Guid loja, long videoId, CancellationToken ct);
}

public sealed class SocialProcessamentoService(NpgsqlDataSource fonte, IArmazenamento armazenamento) : ISocialProcessamentoService
{
    private static readonly string[] Fluxo = ["gerar_previa","transcrever","detectar_eventos","montar_candidatos","gerar_previas_cortes"];

    public Task<VideoEncontradoDto> Encontrado(Maquina m, VideoEncontradoRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.HashParcial) || req.HashParcial.Length > 200) throw SocialException.Validacao("hashParcial inválido.");
        if (req.Tamanho <= 0 || req.Duracao < 0) throw SocialException.Validacao("Dados do vídeo inválidos.");
        return SocialBanco.NaLoja(fonte, m.Loja, ct, async (c, tx) =>
        {
            var existente = await c.ExecuteScalarAsync<long?>(new CommandDefinition("SELECT id FROM social_videos WHERE estabelecimento_id=@loja AND hash_parcial=@hash", new { loja=m.Loja, hash=req.HashParcial.Trim() }, tx, cancellationToken:ct));
            if (existente is long id) return new VideoEncontradoDto(id, true);
            var trilhas = req.TrilhasAudio.ValueKind == JsonValueKind.Array ? req.TrilhasAudio.GetRawText() : "[]";
            var video = await c.ExecuteScalarAsync<long>(new CommandDefinition("""
                INSERT INTO social_videos(estabelecimento_id,titulo,duracao,resolucao,maquina_id,caminho_local,origem,hash_parcial,tamanho,fps,trilhas_audio,etapa,criado_por)
                VALUES(@loja,@nome,@duracao,@resolucao,@maquina,@caminho,'pasta_vigiada',@hash,@tamanho,@fps,CAST(@trilhas AS jsonb),'importado',@usuario) RETURNING id
                """, new { loja=m.Loja, nome=Nome(req.Nome), duracao=req.Duracao, resolucao=req.Resolucao, maquina=m.Id, caminho=req.Caminho, hash=req.HashParcial.Trim(), tamanho=req.Tamanho, fps=req.Fps, trilhas, usuario=m.Dono }, tx, cancellationToken:ct));
            await InserirTrabalho(c, tx, m.Loja, m.Id, m.Dono, video, "importar_arquivo", "{}", "concluido", ct);
            await Enfileirar(c, tx, m.Loja, m.Id, m.Dono, video, Fluxo[0], ct);
            return new VideoEncontradoDto(video, false);
        });
    }

    public async Task<UploadWorkerDto> Upload(Maquina m, UploadWorkerRequest req, CancellationToken ct)
    {
        if (!armazenamento.Configurado) throw SocialException.SemArmazenamento();
        var tipos = new HashSet<string>(["previa","miniatura","previa_corte","publicar"]);
        if (!tipos.Contains(req.Tipo ?? "") || req.Bytes is <= 0 or > 2_000_000_000) throw SocialException.Validacao("Upload inválido.");
        var existe = await SocialBanco.NaLoja(fonte,m.Loja,ct,(c,tx)=>c.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT EXISTS(SELECT 1 FROM social_videos WHERE id=@id AND estabelecimento_id=@loja)",new{id=req.VideoId,loja=m.Loja},tx,cancellationToken:ct)));
        if (!existe) throw SocialException.NaoEncontrado("Vídeo não encontrado.");
        var ext = (req.Mime ?? "").Contains("image") ? ".jpg" : ".mp4";
        var key = $"{ArmazenamentoChaves.Prefixo(m.Loja)}videos/{req.VideoId}/{req.Tipo}-{Guid.NewGuid():N}{ext}";
        return new UploadWorkerDto(key, armazenamento.UrlParaEnviar(key, req.Mime ?? "application/octet-stream", req.Bytes, TimeSpan.FromMinutes(15)));
    }

    public Task<object> Regras(Maquina m, string? perfil, CancellationToken ct) => Task.FromResult<object>(new
    {
        perfil = string.IsNullOrWhiteSpace(perfil) ? "gta6" : perfil, origem = "padrao",
        regras = new[] { new { k="boom", peso=1.0 }, new { k="riso", peso=1.0 }, new { k="grito", peso=1.0 }, new { k="tiros", peso=.8 }, new { k="wasted", peso=1.2 }, new { k="perseg", peso=.9 }, new { k="frase", peso=1.0 }, new { k="missao", peso=1.1 }, new { k="susto", peso=1.0 } },
        regioes = Array.Empty<object>()
    });

    public Task Concluir(Maquina m, Guid trabalhoId, JsonElement resultado, CancellationToken ct) => SocialBanco.NaLoja(fonte,m.Loja,ct,async(c,tx)=>
    {
        var t=await c.QuerySingleOrDefaultAsync<(string Tipo,long Video,int Usuario,string Status)>(new CommandDefinition("SELECT tipo,video_id,pedido_por_usuario_id,status FROM social_trabalhos WHERE id=@id AND maquina_id=@maquina AND estabelecimento_id=@loja FOR UPDATE",new{id=trabalhoId,maquina=m.Id,loja=m.Loja},tx,cancellationToken:ct));
        if(t==default) throw SocialException.NaoEncontrado("Esse trabalho não é desta máquina.");
        if(t.Status=="concluido") return 0; if(t.Status!="rodando") throw SocialException.Validacao("O trabalho não está em execução.");
        if(resultado.ValueKind!=JsonValueKind.Object) throw SocialException.Validacao("Resultado inválido.");
        if(t.Tipo=="transcrever") await GravarTranscricao(c,tx,m.Loja,t.Video,resultado,ct);
        else if(t.Tipo=="detectar_eventos") await GravarEventos(c,tx,m.Loja,t.Video,resultado,ct);
        else if(t.Tipo=="montar_candidatos") await GravarCortes(c,tx,m.Loja,t.Video,resultado,ct);
        else if(t.Tipo=="gerar_previa") await AtualizarArquivos(c,tx,m.Loja,t.Video,resultado,ct);
        else if(t.Tipo=="baixar") await AtualizarDownload(c,tx,m.Loja,t.Video,resultado,ct);
        else if(t.Tipo=="gerar_previas_cortes") await GravarPreviasCortes(c,tx,m.Loja,t.Video,resultado,ct);
        await c.ExecuteAsync(new CommandDefinition("UPDATE social_trabalhos SET status='concluido',progresso=100,resultado=CAST(@r AS jsonb),erro=NULL,concluido_em=NOW() WHERE id=@id",new{id=trabalhoId,r=resultado.GetRawText()},tx,cancellationToken:ct));
        var i=Array.IndexOf(Fluxo,t.Tipo); var proximo=t.Tipo is "baixar" or "importar_arquivo" ? Fluxo[0] : i>=0&&i+1<Fluxo.Length?Fluxo[i+1]:null;
        var etapa=t.Tipo switch { "gerar_previa"=>"transcrevendo", "transcrever" or "detectar_eventos" or "montar_candidatos"=>"analisando", "gerar_previas_cortes"=>"pronto", _=>"importado" };
        await c.ExecuteAsync(new CommandDefinition("UPDATE social_videos SET etapa=@etapa,erro=NULL WHERE id=@video AND estabelecimento_id=@loja",new{etapa,video=t.Video,loja=m.Loja},tx,cancellationToken:ct));
        if(proximo is not null) await Enfileirar(c,tx,m.Loja,m.Id,t.Usuario,t.Video,proximo,ct);
        return 0;
    });

    public Task Falhar(Maquina m, Guid trabalhoId, string erro, CancellationToken ct) => SocialBanco.NaLoja(fonte,m.Loja,ct,async(c,tx)=>
    { await c.ExecuteAsync(new CommandDefinition("UPDATE social_videos v SET etapa='falhou',erro=@erro FROM social_trabalhos t WHERE t.id=@id AND t.maquina_id=@maquina AND t.video_id=v.id AND v.estabelecimento_id=@loja",new{id=trabalhoId,maquina=m.Id,loja=m.Loja,erro=erro[..Math.Min(erro.Length,500)]},tx,cancellationToken:ct)); return 0; });

    public Task<object> Listar(Guid loja,int usuario,CancellationToken ct)=>SocialBanco.NaLoja(fonte,loja,ct,async(c,tx)=>(object)(await c.QueryAsync(new CommandDefinition("""
        SELECT v.id,v.titulo,v.etapa,v.duracao,v.miniatura_key AS "MiniaturaKey",m.nome AS maquina,
               (SELECT count(*) FROM social_cortes co WHERE co.video_id=v.id) AS cortes
          FROM social_videos v LEFT JOIN social_maquinas m ON m.id=v.maquina_id WHERE v.estabelecimento_id=@loja ORDER BY v.criado_em DESC
        """,new{loja},tx,cancellationToken:ct))).ToList());
    public Task<object> Obter(Guid loja,long id,CancellationToken ct)=>SocialBanco.NaLoja(fonte,loja,ct,async(c,tx)=>(object)(await c.QuerySingleOrDefaultAsync(new CommandDefinition("SELECT * FROM social_videos WHERE id=@id AND estabelecimento_id=@loja",new{id,loja},tx,cancellationToken:ct))??throw SocialException.NaoEncontrado("Vídeo não encontrado.")));
    public Task<object> Cortes(Guid loja,long id,CancellationToken ct)=>SocialBanco.NaLoja(fonte,loja,ct,async(c,tx)=>(object)(await c.QueryAsync(new CommandDefinition("SELECT id,video_id AS VideoId,ini,fim,titulo,nota_regras AS NotaRegras,decisao,momento_forte_s AS MomentoForte,dados::text AS Dados FROM social_cortes WHERE video_id=@id AND estabelecimento_id=@loja ORDER BY ordem,id",new{id,loja},tx,cancellationToken:ct))).ToList());
    public Task<object> Transcricao(Guid loja,long id,CancellationToken ct)=>SocialBanco.NaLoja(fonte,loja,ct,async(c,tx)=>(object)(await c.QueryAsync(new CommandDefinition("SELECT s.ini,s.fim,s.texto,s.falante,s.palavras::text AS palavras,s.forte FROM social_transcricao_segmentos s JOIN social_transcricoes t ON t.id=s.transcricao_id WHERE t.video_id=@id AND t.estabelecimento_id=@loja ORDER BY s.ini",new{id,loja},tx,cancellationToken:ct))).ToList());
    public async Task<string> Exportar(Guid loja,long id,string formato,CancellationToken ct)
    { var itens=(IEnumerable<dynamic>)await Transcricao(loja,id,ct); var l=itens.ToList(); if(formato=="txt") return string.Join("\n",l.Select(x=>(string)x.texto)); var vtt=formato=="vtt"; var sb=new System.Text.StringBuilder(vtt?"WEBVTT\n\n":""); for(var i=0;i<l.Count;i++){dynamic x=l[i]; if(!vtt)sb.AppendLine((i+1).ToString()); sb.AppendLine($"{Tempo((decimal)x.ini,vtt)} --> {Tempo((decimal)x.fim,vtt)}").AppendLine((string)x.texto).AppendLine();} return sb.ToString(); }

    public Task<object> Criar(Guid loja,int usuario,NovoVideoRequest req,CancellationToken ct)=>SocialBanco.NaLoja(fonte,loja,ct,async(c,tx)=>
    { if(!req.DireitosAceitos)throw SocialException.Validacao("Aceite o aviso de direitos antes de baixar.");if(!Uri.TryCreate(req.Link,UriKind.Absolute,out var u)||u.Scheme is not("http" or "https")) throw SocialException.Validacao("Link inválido."); await GarantirMaquina(c,tx,loja,usuario,req.MaquinaId,ct); var id=await c.ExecuteScalarAsync<long>(new CommandDefinition("INSERT INTO social_videos(estabelecimento_id,titulo,origem,origem_url,maquina_id,etapa,criado_por) VALUES(@loja,@titulo,'link',@link,@maquina,'importado',@usuario) RETURNING id",new{loja,titulo=u.Host,link=req.Link,maquina=req.MaquinaId,usuario},tx,cancellationToken:ct));await InserirTrabalho(c,tx,loja,req.MaquinaId,usuario,id,"baixar",JsonSerializer.Serialize(new{videoId=id,link=req.Link,direitosAceitos=true}),"pendente",ct);return (object)new{id}; });
    public Task Reprocessar(Guid loja,int usuario,long id,ReprocessarRequest req,CancellationToken ct)=>SocialBanco.NaLoja(fonte,loja,ct,async(c,tx)=>
    { var v=await c.QuerySingleOrDefaultAsync<(long Maquina,string Etapa)>(new CommandDefinition("SELECT maquina_id,etapa FROM social_videos WHERE id=@id AND estabelecimento_id=@loja FOR UPDATE",new{id,loja},tx,cancellationToken:ct)); if(v==default)throw SocialException.NaoEncontrado("Vídeo não encontrado."); await GarantirMaquina(c,tx,loja,usuario,v.Maquina,ct); var tipo=Desde(req.Desde); await c.ExecuteAsync(new CommandDefinition("UPDATE social_trabalhos SET status='cancelado',concluido_em=NOW() WHERE video_id=@id AND status IN ('pendente','rodando')",new{id},tx,cancellationToken:ct)); await c.ExecuteAsync(new CommandDefinition("UPDATE social_videos SET etapa='importado',erro=NULL WHERE id=@id",new{id},tx,cancellationToken:ct)); await Enfileirar(c,tx,loja,v.Maquina,usuario,id,tipo,ct); return 0; });
    public async Task Apagar(Guid loja,long id,CancellationToken ct)
    { var keys=await SocialBanco.NaLoja(fonte,loja,ct,async(c,tx)=>{var k=(await c.QueryAsync<string>(new CommandDefinition("SELECT x FROM social_videos v CROSS JOIN LATERAL unnest(ARRAY[v.previa_key,v.miniatura_key]) x WHERE v.id=@id AND v.estabelecimento_id=@loja AND x IS NOT NULL UNION SELECT previa_key FROM social_cortes WHERE video_id=@id AND estabelecimento_id=@loja AND previa_key IS NOT NULL",new{id,loja},tx,cancellationToken:ct))).ToList();var n=await c.ExecuteAsync(new CommandDefinition("DELETE FROM social_videos WHERE id=@id AND estabelecimento_id=@loja",new{id,loja},tx,cancellationToken:ct));if(n==0)throw SocialException.NaoEncontrado("Vídeo não encontrado.");return k;}); if(armazenamento.Configurado)foreach(var k in keys.Where(k=>ArmazenamentoChaves.DaLoja(loja,k)))await armazenamento.ApagarAsync(k,ct); }

    private static async Task GravarTranscricao(NpgsqlConnection c,NpgsqlTransaction tx,Guid loja,long video,JsonElement r,CancellationToken ct){if(!r.TryGetProperty("segmentos",out var seg)||seg.ValueKind!=JsonValueKind.Array)throw SocialException.Validacao("segmentos é obrigatório.");var id=await c.ExecuteScalarAsync<long>(new CommandDefinition("INSERT INTO social_transcricoes(estabelecimento_id,video_id,idioma,motor,modelo,status,duracao_audio) VALUES(@loja,@video,@idioma,@motor,@modelo,'pronta',@duracao) ON CONFLICT(video_id) DO UPDATE SET idioma=EXCLUDED.idioma,motor=EXCLUDED.motor,modelo=EXCLUDED.modelo,status='pronta',duracao_audio=EXCLUDED.duracao_audio,atualizado_em=NOW() RETURNING id",new{loja,video,idioma=S(r,"idioma")??"pt-BR",motor=S(r,"motor")??"worker",modelo=S(r,"modelo"),duracao=N(r,"duracaoAudio")},tx,cancellationToken:ct));await c.ExecuteAsync(new CommandDefinition("DELETE FROM social_transcricao_segmentos WHERE transcricao_id=@id",new{id},tx,cancellationToken:ct));foreach(var s in seg.EnumerateArray())await c.ExecuteAsync(new CommandDefinition("INSERT INTO social_transcricao_segmentos(estabelecimento_id,transcricao_id,ini,fim,texto,falante,palavras,forte) VALUES(@loja,@id,@ini,@fim,@texto,@falante,CAST(@palavras AS jsonb),@forte)",new{loja,id,ini=N(s,"ini")??0,fim=N(s,"fim")??0,texto=S(s,"texto")??"",falante=S(s,"falante"),palavras=s.TryGetProperty("palavras",out var p)?p.GetRawText():"[]",forte=s.TryGetProperty("forte",out var f)&&f.ValueKind==JsonValueKind.True},tx,cancellationToken:ct));}
    private static async Task GravarEventos(NpgsqlConnection c,NpgsqlTransaction tx,Guid loja,long video,JsonElement r,CancellationToken ct){if(!r.TryGetProperty("eventos",out var a)||a.ValueKind!=JsonValueKind.Array)throw SocialException.Validacao("eventos é obrigatório.");await c.ExecuteAsync(new CommandDefinition("DELETE FROM social_eventos WHERE video_id=@video",new{video},tx,cancellationToken:ct));foreach(var e in a.EnumerateArray())await c.ExecuteAsync(new CommandDefinition("INSERT INTO social_eventos(estabelecimento_id,video_id,k,tempo_ini,tempo_fim,valor,confianca,origem) VALUES(@loja,@video,@k,@ini,@fim,CAST(@valor AS jsonb),@confianca,@origem)",new{loja,video,k=S(e,"k")??throw SocialException.Validacao("evento.k é obrigatório."),ini=N(e,"tempoIni")??0,fim=N(e,"tempoFim")??0,valor=e.TryGetProperty("valor",out var v)?v.GetRawText():"null",confianca=N(e,"confianca"),origem=S(e,"origem")??"worker"},tx,cancellationToken:ct));}
    private static async Task GravarCortes(NpgsqlConnection c,NpgsqlTransaction tx,Guid loja,long video,JsonElement r,CancellationToken ct){if(!r.TryGetProperty("cortes",out var a)||a.ValueKind!=JsonValueKind.Array)throw SocialException.Validacao("cortes é obrigatório.");var preparados=new List<(JsonElement c,string d)>();foreach(var x in a.EnumerateArray()){if(!x.TryGetProperty("dados",out var d))throw SocialException.Validacao("corte.dados é obrigatório.");DadosCorteValidador.Validar(d);preparados.Add((x,d.GetRawText()));}await c.ExecuteAsync(new CommandDefinition("DELETE FROM social_cortes WHERE video_id=@video",new{video},tx,cancellationToken:ct));var ordem=0;foreach(var (x,d) in preparados)await c.ExecuteAsync(new CommandDefinition("INSERT INTO social_cortes(estabelecimento_id,video_id,ini,fim,titulo,nota_regras,momento_forte_s,decisao,ordem,dados) VALUES(@loja,@video,@ini,@fim,@titulo,@nota,@forte,'talvez',@ordem,CAST(@dados AS jsonb))",new{loja,video,ini=N(x,"ini")??0,fim=N(x,"fim")??throw SocialException.Validacao("corte.fim é obrigatório."),titulo=S(x,"titulo")??"",nota=N(x,"notaRegras"),forte=N(x,"momentoForteS"),ordem=ordem++,dados=d},tx,cancellationToken:ct));}
    private static async Task AtualizarArquivos(NpgsqlConnection c,NpgsqlTransaction tx,Guid loja,long video,JsonElement r,CancellationToken ct){var previa=S(r,"previaKey");var mini=S(r,"miniaturaKey");if(previa is not null&&!ArmazenamentoChaves.DaLoja(loja,previa))throw SocialException.SemPermissao();if(mini is not null&&!ArmazenamentoChaves.DaLoja(loja,mini))throw SocialException.SemPermissao();await c.ExecuteAsync(new CommandDefinition("UPDATE social_videos SET previa_key=COALESCE(@previa,previa_key),miniatura_key=COALESCE(@mini,miniatura_key) WHERE id=@video AND estabelecimento_id=@loja",new{previa,mini,video,loja},tx,cancellationToken:ct));}
    private static async Task AtualizarDownload(NpgsqlConnection c,NpgsqlTransaction tx,Guid loja,long video,JsonElement r,CancellationToken ct)=>await c.ExecuteAsync(new CommandDefinition("UPDATE social_videos SET caminho_local=COALESCE(@caminho,caminho_local),duracao=COALESCE(@duracao,duracao),resolucao=COALESCE(@resolucao,resolucao),tamanho=COALESCE(@tamanho,tamanho),hash_parcial=COALESCE(@hash,hash_parcial),fps=COALESCE(@fps,fps),trilhas_audio=CASE WHEN @trilhas IS NULL THEN trilhas_audio ELSE CAST(@trilhas AS jsonb) END WHERE id=@video AND estabelecimento_id=@loja",new{caminho=S(r,"caminhoLocal"),duracao=N(r,"duracao"),resolucao=S(r,"resolucao"),tamanho=N(r,"tamanho"),hash=S(r,"hashParcial"),fps=N(r,"fps"),trilhas=r.TryGetProperty("trilhasAudio",out var a)?a.GetRawText():null,video,loja},tx,cancellationToken:ct));
    private static async Task GravarPreviasCortes(NpgsqlConnection c,NpgsqlTransaction tx,Guid loja,long video,JsonElement r,CancellationToken ct){if(!r.TryGetProperty("cortes",out var a)||a.ValueKind!=JsonValueKind.Array)return;foreach(var x in a.EnumerateArray()){var id=(long)(N(x,"corteId")??0);var previa=S(x,"previaKey");var mini=S(x,"miniaturaKey");if(id<=0||previa is null)continue;if(!ArmazenamentoChaves.DaLoja(loja,previa)||(mini is not null&&!ArmazenamentoChaves.DaLoja(loja,mini)))throw SocialException.SemPermissao();await c.ExecuteAsync(new CommandDefinition("UPDATE social_cortes SET previa_key=@previa,miniatura_key=COALESCE(@mini,miniatura_key),atualizado_em=NOW() WHERE id=@id AND video_id=@video AND estabelecimento_id=@loja",new{previa,mini,id,video,loja},tx,cancellationToken:ct));}}
    private static Task InserirTrabalho(NpgsqlConnection c,NpgsqlTransaction tx,Guid loja,long maquina,int usuario,long video,string tipo,string payload,string status,CancellationToken ct)=>c.ExecuteAsync(new CommandDefinition("INSERT INTO social_trabalhos(estabelecimento_id,tipo,maquina_id,pedido_por_usuario_id,alvo_tipo,video_id,payload,status,chave_idempotencia,concluido_em) VALUES(@loja,@tipo,@maquina,@usuario,'video',@video,CAST(@payload AS jsonb),@status,@chave,CASE WHEN @status='concluido' THEN NOW() END)",new{loja,tipo,maquina,usuario,video,payload,status,chave=$"video:{video}:{tipo}:{Guid.NewGuid():N}"},tx,cancellationToken:ct));
    private static Task Enfileirar(NpgsqlConnection c,NpgsqlTransaction tx,Guid loja,long maquina,int usuario,long video,string tipo,CancellationToken ct)=>InserirTrabalho(c,tx,loja,maquina,usuario,video,tipo,JsonSerializer.Serialize(new{videoId=video}),"pendente",ct);
    private static async Task GarantirMaquina(NpgsqlConnection c,NpgsqlTransaction tx,Guid loja,int usuario,long maquina,CancellationToken ct){var ok=await c.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT EXISTS(SELECT 1 FROM social_maquinas WHERE id=@maquina AND estabelecimento_id=@loja AND removida_em IS NULL AND ativa AND NOT pausada_por_plano AND (usuario_id=@usuario OR compartilhada_equipe))",new{maquina,loja,usuario},tx,cancellationToken:ct));if(!ok)throw SocialException.SemPermissao("Máquina indisponível ou sem acesso.");}
    private static string Desde(string? x)=>x switch{"transcrevendo"=>"transcrever","analisando"=>"detectar_eventos","pronto"=>"gerar_previas_cortes",_=>"gerar_previa"};
    private static string Nome(string? x)=>string.IsNullOrWhiteSpace(x)?"Vídeo sem nome":Path.GetFileName(x.Trim())[..Math.Min(Path.GetFileName(x.Trim()).Length,200)];
    private static string? S(JsonElement x,string n)=>x.TryGetProperty(n,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
    private static decimal? N(JsonElement x,string n)=>x.TryGetProperty(n,out var v)&&v.TryGetDecimal(out var d)?d:null;
    private static string Tempo(decimal s,bool vtt){var t=TimeSpan.FromSeconds((double)s);return $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}{(vtt?'.':',')}{t.Milliseconds:000}";}
}

using System.Text.Json;
using APIBack.Model.Tracking;
using APIBack.Options;
using APIBack.Repository;
using Npgsql;
using Xunit;

namespace APIBack.Tests.Unit;

/// <summary>Motoboy que entra online depois de a tela aberta só chega pelo evento: sem o nome nele, aparecia "Motoboy 123".</summary>
public class EventoDePresencaTests
{
    private static JsonElement Evento(string nome, string? avatar)
    {
        using var source = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=x;Username=x;Pooling=false");
        var repository = new OperationalSessionRepository(source,
            Microsoft.Extensions.Options.Options.Create(new DeliveryTrackingOptions()));
        var data = repository.PresenceEventData(new OperationalSessionRecord
        {
            Nome = nome, Avatar = avatar, Origin = "simulator", DeviceType = "web",
            LastHeartbeatAtUtc = DateTimeOffset.UtcNow
        });
        return JsonSerializer.SerializeToElement(data);
    }

    [Fact]
    public void Evento_de_presenca_leva_nome_e_foto()
    {
        var evento = Evento("Carlos Rocha", "/uploads/carlos.jpg");
        Assert.Equal("Carlos Rocha", evento.GetProperty("nome").GetString());
        Assert.Equal("/uploads/carlos.jpg", evento.GetProperty("avatar").GetString());
    }

    [Fact]
    public void Nome_vazio_vai_nulo_para_nao_apagar_o_que_a_tela_sabe() =>
        Assert.Equal(JsonValueKind.Null, Evento("  ", null).GetProperty("nome").ValueKind);
}

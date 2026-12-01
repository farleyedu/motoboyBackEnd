using System;

namespace APIBack.Security;

/// <summary>A ZippyGo é a única central administrativa da plataforma.</summary>
public static class PlatformAdministration
{
    public static readonly Guid EstablishmentId = Guid.Parse("c8e5e622-ae35-43af-b196-653d48b3bc05");

    public static bool IsCentral(Guid? establishmentId) => establishmentId == EstablishmentId;

    public static bool IsAuthorized(Guid? establishmentId, bool isSuperAdmin) =>
        isSuperAdmin && IsCentral(establishmentId);
}

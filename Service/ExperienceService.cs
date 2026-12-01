using System.ComponentModel.DataAnnotations;
using APIBack.Security;
using APIBack.DTOs.Experience;
using APIBack.Repository.Interface;

namespace APIBack.Service;

public sealed class ExperienceService(IExperienceRepository repository)
{
    public Task<ExperienceLocationDto?> GetLocationAsync(CancellationToken cancellationToken) =>
        repository.GetLocationAsync(cancellationToken);

    public Task<ExperienceLocationDto> SaveLocationAsync(ExperienceLocationDto location, int userId,
        bool isSuperAdmin, Guid? establishmentId,
        CancellationToken cancellationToken)
    {
        if (userId <= 0 || !CanConfigure(isSuperAdmin, establishmentId))
            throw new UnauthorizedAccessException("Somente quem tem acesso à Gestão pode alterar a localização do Zippy Experience.");

        if (!location.Latitude.HasValue || !double.IsFinite(location.Latitude.Value) ||
            !location.Longitude.HasValue || !double.IsFinite(location.Longitude.Value))
            throw new ValidationException("Informe uma localização válida no mapa.");
        Validator.ValidateObject(location, new ValidationContext(location), validateAllProperties: true);

        location.Cidade = string.IsNullOrWhiteSpace(location.Cidade) ? null : location.Cidade.Trim();
        location.Uf = string.IsNullOrWhiteSpace(location.Uf) ? null : location.Uf.Trim().ToUpperInvariant();
        return repository.SaveLocationAsync(location, userId, cancellationToken);
    }

    public static bool CanConfigure(bool isSuperAdmin, Guid? establishmentId) =>
        PlatformAdministration.IsAuthorized(establishmentId, isSuperAdmin);
}

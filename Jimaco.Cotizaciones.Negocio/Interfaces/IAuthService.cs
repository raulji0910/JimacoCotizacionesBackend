using Jimaco.Cotizaciones.Negocio.DTOs;

namespace Jimaco.Cotizaciones.Negocio.Interfaces;

public interface IAuthService
{
    Task<LoginResponseDto?> LoginAsync(string email, string password, CancellationToken ct = default);
}

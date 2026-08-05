using Jimaco.Cotizaciones.Modelo.Entidades;

namespace Jimaco.Cotizaciones.Negocio.Interfaces;

public interface IJwtGenerador
{
    string GenerarToken(Usuario usuario);
}

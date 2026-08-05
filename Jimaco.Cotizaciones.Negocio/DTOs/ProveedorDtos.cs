namespace Jimaco.Cotizaciones.Negocio.DTOs;

public record ProveedorDto(int Id, string Nombre, string? Contacto, string? Telefono, string? Email, bool Activo);

public record ProveedorCrearDto(string Nombre, string? Contacto, string? Telefono, string? Email);

public record ProveedorActualizarDto(string Nombre, string? Contacto, string? Telefono, string? Email, bool Activo);

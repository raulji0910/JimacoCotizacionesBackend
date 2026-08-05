namespace Jimaco.Cotizaciones.Negocio.DTOs;

public record ProductoDto(int Id, string Codigo, string Nombre, string? Descripcion, string? UnidadMedida, bool Activo);

public record ProductoCrearDto(string Codigo, string Nombre, string? Descripcion, string? UnidadMedida);

public record ProductoActualizarDto(string Nombre, string? Descripcion, string? UnidadMedida, bool Activo);

namespace Jimaco.Cotizaciones.Negocio.DTOs;

public record PrecioProveedorDto(
    int PrecioId,
    int ProveedorId,
    string ProveedorNombre,
    decimal Costo,
    DateOnly FechaCotizacion,
    int DiasDesdeCotizacion,
    bool Vencido,
    bool EsMejorPrecio);

public record RegistrarPrecioDto(
    int ProveedorId,
    decimal Costo,
    DateOnly FechaCotizacion,
    string? Observaciones,
    string? CreadoPor);

public record AlertaPrecioDto(
    int ProductoId,
    string ProductoCodigo,
    string ProductoNombre,
    int ProveedorId,
    string ProveedorNombre,
    decimal Costo,
    DateOnly FechaCotizacion,
    int DiasDesdeCotizacion);

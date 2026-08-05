using Jimaco.Cotizaciones.Modelo;
using Jimaco.Cotizaciones.Modelo.Entidades;
using Jimaco.Cotizaciones.Negocio.DTOs;
using Jimaco.Cotizaciones.Negocio.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Jimaco.Cotizaciones.Negocio.Servicios;

public class ProveedorService(AppDbContext db) : IProveedorService
{
    public async Task<PaginaResultado<ProveedorDto>> BuscarAsync(string? texto, int pagina, int tamanoPagina, CancellationToken ct = default)
    {
        pagina = Math.Max(1, pagina);
        tamanoPagina = Math.Clamp(tamanoPagina, 1, 100);

        var query = db.Proveedores.AsQueryable();

        if (!string.IsNullOrWhiteSpace(texto))
        {
            var patron = $"%{texto.Trim()}%";
            query = query.Where(p => EF.Functions.Like(p.Nombre, patron));
        }

        query = query.OrderBy(p => p.Nombre);

        var total = await query.CountAsync(ct);
        var items = await query
            .Skip((pagina - 1) * tamanoPagina)
            .Take(tamanoPagina)
            .Select(p => new ProveedorDto(p.Id, p.Nombre, p.Contacto, p.Telefono, p.Email, p.Activo))
            .ToListAsync(ct);

        return new PaginaResultado<ProveedorDto>(items, total, pagina, tamanoPagina);
    }

    public async Task<IReadOnlyList<ProveedorDto>> ListarActivosAsync(CancellationToken ct = default)
    {
        return await db.Proveedores
            .Where(p => p.Activo)
            .OrderBy(p => p.Nombre)
            .Select(p => new ProveedorDto(p.Id, p.Nombre, p.Contacto, p.Telefono, p.Email, p.Activo))
            .ToListAsync(ct);
    }

    public async Task<ProveedorDto?> ObtenerPorIdAsync(int id, CancellationToken ct = default)
    {
        return await db.Proveedores
            .Where(p => p.Id == id)
            .Select(p => new ProveedorDto(p.Id, p.Nombre, p.Contacto, p.Telefono, p.Email, p.Activo))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<ProveedorDto> CrearAsync(ProveedorCrearDto dto, CancellationToken ct = default)
    {
        var yaExiste = await db.Proveedores.AnyAsync(p => p.Nombre == dto.Nombre, ct);
        if (yaExiste)
            throw new InvalidOperationException($"Ya existe un proveedor con el nombre '{dto.Nombre}'.");

        var proveedor = new Proveedor
        {
            Nombre = dto.Nombre.Trim(),
            Contacto = dto.Contacto?.Trim(),
            Telefono = dto.Telefono?.Trim(),
            Email = dto.Email?.Trim(),
            Activo = true
        };

        db.Proveedores.Add(proveedor);
        await db.SaveChangesAsync(ct);

        return new ProveedorDto(proveedor.Id, proveedor.Nombre, proveedor.Contacto, proveedor.Telefono, proveedor.Email, proveedor.Activo);
    }

    public async Task<ProveedorDto?> ActualizarAsync(int id, ProveedorActualizarDto dto, CancellationToken ct = default)
    {
        var proveedor = await db.Proveedores.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (proveedor is null)
            return null;

        proveedor.Nombre = dto.Nombre.Trim();
        proveedor.Contacto = dto.Contacto?.Trim();
        proveedor.Telefono = dto.Telefono?.Trim();
        proveedor.Email = dto.Email?.Trim();
        proveedor.Activo = dto.Activo;

        await db.SaveChangesAsync(ct);

        return new ProveedorDto(proveedor.Id, proveedor.Nombre, proveedor.Contacto, proveedor.Telefono, proveedor.Email, proveedor.Activo);
    }
}

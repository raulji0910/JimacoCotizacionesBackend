FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Jimaco.Cotizaciones.slnx .
COPY Jimaco.Cotizaciones.Modelo/Jimaco.Cotizaciones.Modelo.csproj Jimaco.Cotizaciones.Modelo/
COPY Jimaco.Cotizaciones.Negocio/Jimaco.Cotizaciones.Negocio.csproj Jimaco.Cotizaciones.Negocio/
COPY Jimaco.Cotizaciones.Api/Jimaco.Cotizaciones.Api.csproj Jimaco.Cotizaciones.Api/
COPY Jimaco.Cotizaciones.MigracionExcel/Jimaco.Cotizaciones.MigracionExcel.csproj Jimaco.Cotizaciones.MigracionExcel/
COPY Jimaco.Cotizaciones.TestUnitarios/Jimaco.Cotizaciones.TestUnitarios.csproj Jimaco.Cotizaciones.TestUnitarios/
RUN dotnet restore Jimaco.Cotizaciones.Api/Jimaco.Cotizaciones.Api.csproj

COPY Jimaco.Cotizaciones.Modelo/ Jimaco.Cotizaciones.Modelo/
COPY Jimaco.Cotizaciones.Negocio/ Jimaco.Cotizaciones.Negocio/
COPY Jimaco.Cotizaciones.Api/ Jimaco.Cotizaciones.Api/

RUN dotnet publish Jimaco.Cotizaciones.Api/Jimaco.Cotizaciones.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

USER $APP_UID
ENTRYPOINT ["dotnet", "Jimaco.Cotizaciones.Api.dll"]

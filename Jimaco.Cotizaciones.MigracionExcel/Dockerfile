FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Jimaco.Cotizaciones.slnx .
COPY Jimaco.Cotizaciones.Modelo/Jimaco.Cotizaciones.Modelo.csproj Jimaco.Cotizaciones.Modelo/
COPY Jimaco.Cotizaciones.MigracionExcel/Jimaco.Cotizaciones.MigracionExcel.csproj Jimaco.Cotizaciones.MigracionExcel/
RUN dotnet restore Jimaco.Cotizaciones.MigracionExcel/Jimaco.Cotizaciones.MigracionExcel.csproj

COPY Jimaco.Cotizaciones.Modelo/ Jimaco.Cotizaciones.Modelo/
COPY Jimaco.Cotizaciones.MigracionExcel/ Jimaco.Cotizaciones.MigracionExcel/

RUN dotnet publish Jimaco.Cotizaciones.MigracionExcel/Jimaco.Cotizaciones.MigracionExcel.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .

USER $APP_UID
ENTRYPOINT ["dotnet", "Jimaco.Cotizaciones.MigracionExcel.dll"]

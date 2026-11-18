FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY Directory.Build.props global.json ./
COPY src/QuettaRide.Core/QuettaRide.Core.csproj src/QuettaRide.Core/
COPY src/QuettaRide.Api/QuettaRide.Api.csproj src/QuettaRide.Api/
RUN dotnet restore src/QuettaRide.Api
COPY src/QuettaRide.Core/ src/QuettaRide.Core/
COPY src/QuettaRide.Api/ src/QuettaRide.Api/
RUN dotnet publish src/QuettaRide.Api -c Release --no-restore -o /publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
RUN install -d -m 0700 -o app -g app /var/lib/quetta-ride
COPY --from=build /publish/ ./
USER app
ENV DataDirectory=/var/lib/quetta-ride ASPNETCORE_HTTP_PORTS=8080
ENTRYPOINT ["dotnet", "QuettaRide.Api.dll"]

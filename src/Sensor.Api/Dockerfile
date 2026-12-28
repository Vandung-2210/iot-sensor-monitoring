FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/Shared.Contracts/Shared.Contracts.csproj src/Shared.Contracts/
COPY src/Sensor.Api/Sensor.Api.csproj src/Sensor.Api/
RUN dotnet restore src/Sensor.Api/Sensor.Api.csproj

COPY src/Shared.Contracts/ src/Shared.Contracts/
COPY src/Sensor.Api/ src/Sensor.Api/
RUN dotnet publish src/Sensor.Api/Sensor.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Sensor.Api.dll"]
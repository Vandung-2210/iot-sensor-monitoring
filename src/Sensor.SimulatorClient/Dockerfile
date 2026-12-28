FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/Shared.Contracts/Shared.Contracts.csproj src/Shared.Contracts/
COPY src/Sensor.SimulatorClient/Sensor.SimulatorClient.csproj src/Sensor.SimulatorClient/
RUN dotnet restore src/Sensor.SimulatorClient/Sensor.SimulatorClient.csproj

COPY src/Shared.Contracts/ src/Shared.Contracts/
COPY src/Sensor.SimulatorClient/ src/Sensor.SimulatorClient/
RUN dotnet publish src/Sensor.SimulatorClient/Sensor.SimulatorClient.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Sensor.SimulatorClient.dll"]
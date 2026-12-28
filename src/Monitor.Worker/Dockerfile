FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/Shared.Contracts/Shared.Contracts.csproj src/Shared.Contracts/
COPY src/Monitor.Worker/Monitor.Worker.csproj src/Monitor.Worker/
RUN dotnet restore src/Monitor.Worker/Monitor.Worker.csproj

COPY src/Shared.Contracts/ src/Shared.Contracts/
COPY src/Monitor.Worker/ src/Monitor.Worker/
RUN dotnet publish src/Monitor.Worker/Monitor.Worker.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Monitor.Worker.dll"]
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/Clinic.Contracts/Clinic.Contracts.csproj src/Clinic.Contracts/
COPY src/Queue.Worker/Queue.Worker.csproj src/Queue.Worker/
RUN dotnet restore src/Queue.Worker/Queue.Worker.csproj

COPY src/Clinic.Contracts/ src/Clinic.Contracts/
COPY src/Queue.Worker/ src/Queue.Worker/
RUN dotnet publish src/Queue.Worker/Queue.Worker.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Queue.Worker.dll"]

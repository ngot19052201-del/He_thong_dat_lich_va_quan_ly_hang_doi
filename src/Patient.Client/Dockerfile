FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/Clinic.Contracts/Clinic.Contracts.csproj src/Clinic.Contracts/
COPY src/Patient.Client/Patient.Client.csproj src/Patient.Client/
RUN dotnet restore src/Patient.Client/Patient.Client.csproj

COPY src/Clinic.Contracts/ src/Clinic.Contracts/
COPY src/Patient.Client/ src/Patient.Client/
RUN dotnet publish src/Patient.Client/Patient.Client.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
EXPOSE 5002
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Patient.Client.dll"]

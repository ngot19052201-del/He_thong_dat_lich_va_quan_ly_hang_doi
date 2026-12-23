FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/Clinic.Contracts/Clinic.Contracts.csproj src/Clinic.Contracts/
COPY src/Appointment.API/Appointment.API.csproj src/Appointment.API/
RUN dotnet restore src/Appointment.API/Appointment.API.csproj

COPY src/Clinic.Contracts/ src/Clinic.Contracts/
COPY src/Appointment.API/ src/Appointment.API/
RUN dotnet publish src/Appointment.API/Appointment.API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
EXPOSE 5000
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Appointment.API.dll"]

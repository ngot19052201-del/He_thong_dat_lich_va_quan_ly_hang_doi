FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/Clinic.Contracts/Clinic.Contracts.csproj src/Clinic.Contracts/
COPY src/Notification.Service/Notification.Service.csproj src/Notification.Service/
RUN dotnet restore src/Notification.Service/Notification.Service.csproj

COPY src/Clinic.Contracts/ src/Clinic.Contracts/
COPY src/Notification.Service/ src/Notification.Service/
RUN dotnet publish src/Notification.Service/Notification.Service.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
EXPOSE 5001
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Notification.Service.dll"]

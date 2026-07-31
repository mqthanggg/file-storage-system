FROM mcr.microsoft.com/dotnet/sdk:10.0-preview AS build
WORKDIR /src

COPY ["FileStorageApi.SyncClient.csproj", "./"]
RUN dotnet restore "FileStorageApi.SyncClient.csproj"

COPY . .
RUN dotnet publish "FileStorageApi.SyncClient.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0-preview AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "FileStorageApi.SyncClient.dll"]

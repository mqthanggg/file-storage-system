FROM mcr.microsoft.com/dotnet/sdk:10.0-preview AS build
WORKDIR /src

# Copy csproj files and restore
COPY ["src/FileStorageApi.Domain/FileStorageApi.Domain.csproj", "src/FileStorageApi.Domain/"]
COPY ["src/FileStorageApi.Application/FileStorageApi.Application.csproj", "src/FileStorageApi.Application/"]
COPY ["src/FileStorageApi.Infrastructure/FileStorageApi.Infrastructure.csproj", "src/FileStorageApi.Infrastructure/"]
COPY ["src/FileStorageApi.API/FileStorageApi.API.csproj", "src/FileStorageApi.API/"]
COPY ["FileStorageApi.slnx", "./"]

RUN dotnet restore "src/FileStorageApi.API/FileStorageApi.API.csproj"

# Copy remaining source code and publish
COPY . .
WORKDIR "/src/src/FileStorageApi.API"
RUN dotnet publish "FileStorageApi.API.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-preview AS final
WORKDIR /app
EXPOSE 5057
ENV ASPNETCORE_HTTP_PORTS=5057

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "FileStorageApi.API.dll"]

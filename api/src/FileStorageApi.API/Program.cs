using FileStorageApi.API.Middleware;
using FileStorageApi.Application.Interfaces;
using FileStorageApi.Application.Services;
using FileStorageApi.Domain.Interfaces;
using FileStorageApi.Infrastructure.Auth;
using FileStorageApi.Infrastructure.BlobStorage;
using FileStorageApi.Infrastructure.Caching;
using FileStorageApi.Infrastructure.Data;
using FileStorageApi.Infrastructure.Data.Repositories;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

// 1. Load .env
DotNetEnv.Env.Load();

// 2. Add Controllers
builder.Services.AddControllers();

// 3. Infrastructure - DB Context
var dbConnectionString = Environment.GetEnvironmentVariable("DATABASE_CONNECTION_STRING")
                         ?? "Host=localhost;Port=5432;Database=filestorage;Username=postgres;Password=postgres";
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(dbConnectionString));

// 4. Infrastructure - Redis
var redisConnectionString = Environment.GetEnvironmentVariable("REDIS_CONNECTION_STRING") ?? "localhost:6379";
builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConnectionString));

// 5. Infrastructure - Azure Blob & SAS Services
var azureConnString = Environment.GetEnvironmentVariable("AZURE_STORAGE_CONNECTION_STRING")
    ?? "UseDevelopmentStorage=true";
builder.Services.AddSingleton(_ => new Azure.Storage.Blobs.BlobServiceClient(azureConnString));
builder.Services.AddSingleton<IBlobStorageService, BlobStorageService>();
builder.Services.AddSingleton<ISasTokenService, SasTokenService>();

// 6. Infrastructure - Auth, Password Hasher & Cache
builder.Services.AddSingleton<IJwtService, JwtService>();
builder.Services.AddSingleton<ICacheService, RedisCacheService>();
builder.Services.AddSingleton<IPasswordHasher, PasswordHasher>();

// 7. Repositories & Unit of Work
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IContainerRepository, ContainerRepository>();
builder.Services.AddScoped<IDirectoryRepository, DirectoryRepository>();
builder.Services.AddScoped<IFileRepository, FileRepository>();
builder.Services.AddScoped<IBlockRepository, BlockRepository>();
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddScoped<DbSeeder>();

// 8. Application Services
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ContainerService>();
builder.Services.AddScoped<DirectoryService>();
builder.Services.AddScoped<FileService>();
builder.Services.AddScoped<CallbackService>();
builder.Services.AddSingleton<IExtensionService, ExtensionService>();

// 9. CORS
builder.Services.AddCors(options => options.AddDefaultPolicy(
    policy => policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));

var app = builder.Build();

// 10. Automatic DB migration & dev seeding & Azurite CORS setup
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var seeder = scope.ServiceProvider.GetRequiredService<DbSeeder>();
    try
    {
        await seeder.SeedAsync();
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "Failed to run DB Seeder during startup.");
    }
}

// 11. Middleware Pipeline
app.UseCors();
app.UseMiddleware<ErrorHandlingMiddleware>();
app.UseMiddleware<JwtMiddleware>();

var uiPath = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "../../../ui"));
if (Directory.Exists(uiPath))
{
    var fileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(uiPath);
    app.UseFileServer(new FileServerOptions { FileProvider = fileProvider, EnableDefaultFiles = true });
}

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

app.Run();

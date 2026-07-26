using FileStorageApi.Application.Interfaces;
using FileStorageApi.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FileStorageApi.Infrastructure.Data;

public class DbSeeder
{
    private readonly AppDbContext _dbContext;
    private readonly IPasswordHasher _passwordHasher;

    public DbSeeder(AppDbContext dbContext, IPasswordHasher passwordHasher)
    {
        _dbContext = dbContext;
        _passwordHasher = passwordHasher;
    }

    public async Task SeedAsync()
    {
        await _dbContext.Database.MigrateAsync();

        if (!await _dbContext.Users.AnyAsync(u => u.Username == "admin"))
        {
            var adminUser = new User
            {
                Id = Guid.CreateVersion7(),
                Username = "admin",
                PasswordHash = _passwordHasher.HashPassword("admin123"),
                CreatedAt = DateTime.UtcNow
            };
            await _dbContext.Users.AddAsync(adminUser);
        }

        if (!await _dbContext.Users.AnyAsync(u => u.Username == "testuser"))
        {
            var testUser = new User
            {
                Id = Guid.CreateVersion7(),
                Username = "testuser",
                PasswordHash = _passwordHasher.HashPassword("test123"),
                CreatedAt = DateTime.UtcNow
            };
            await _dbContext.Users.AddAsync(testUser);
        }

        await _dbContext.SaveChangesAsync();
    }
}

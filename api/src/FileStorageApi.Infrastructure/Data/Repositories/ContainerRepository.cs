using FileStorageApi.Domain.Entities;
using FileStorageApi.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FileStorageApi.Infrastructure.Data.Repositories;

public class ContainerRepository : IContainerRepository
{
    private readonly AppDbContext _context;

    public ContainerRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<Container?> GetByUserIdAsync(Guid userId)
    {
        return await _context.Containers.FirstOrDefaultAsync(c => c.UserId == userId);
    }

    public async Task<Container> CreateAsync(Container container)
    {
        await _context.Containers.AddAsync(container);
        return container;
    }
}

using FileStorageApi.Domain.Entities;

namespace FileStorageApi.Domain.Interfaces;

public interface IContainerRepository
{
    Task<Container?> GetByUserIdAsync(Guid userId);
    Task<Container> CreateAsync(Container container);
}

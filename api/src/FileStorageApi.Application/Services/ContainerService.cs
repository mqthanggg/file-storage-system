using FileStorageApi.Application.Interfaces;
using FileStorageApi.Domain.Entities;
using FileStorageApi.Domain.Exceptions;
using FileStorageApi.Domain.Interfaces;

namespace FileStorageApi.Application.Services;

public class ContainerService
{
    private readonly IContainerRepository _containerRepository;
    private readonly IDirectoryRepository _directoryRepository;
    private readonly IBlobStorageService _blobStorageService;
    private readonly IUnitOfWork _unitOfWork;

    public ContainerService(
        IContainerRepository containerRepository,
        IDirectoryRepository directoryRepository,
        IBlobStorageService blobStorageService,
        IUnitOfWork unitOfWork)
    {
        _containerRepository = containerRepository;
        _directoryRepository = directoryRepository;
        _blobStorageService = blobStorageService;
        _unitOfWork = unitOfWork;
    }

    public async Task InitAsync(Guid userId)
    {
        var existing = await _containerRepository.GetByUserIdAsync(userId);
        if (existing != null)
        {
            throw new ConflictException("User container is already initialized.");
        }

        var containerId = Guid.CreateVersion7();
        var containerName = $"$root-{userId}";

        await _blobStorageService.CreateContainerAsync(containerName);

        var container = new Container
        {
            Id = containerId,
            UserId = userId,
            ContainerName = containerName,
            CreatedAt = DateTime.UtcNow
        };

        await _containerRepository.CreateAsync(container);

        var rootDirectory = new DirectoryItem
        {
            Id = Guid.CreateVersion7(),
            ContainerId = containerId,
            OwnerId = userId,
            ParentDirectoryId = null,
            Path = "/",
            Name = "root",
            BlobPrefix = string.Empty,
            Version = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        await _directoryRepository.CreateAsync(rootDirectory);
        await _unitOfWork.SaveChangesAsync();
    }
}

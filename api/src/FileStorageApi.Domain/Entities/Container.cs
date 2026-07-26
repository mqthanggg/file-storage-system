namespace FileStorageApi.Domain.Entities;

public class Container
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string ContainerName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    public User User { get; set; } = null!;
}

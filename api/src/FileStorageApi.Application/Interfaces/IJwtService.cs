namespace FileStorageApi.Application.Interfaces;

public interface IJwtService
{
    string GenerateToken(Guid userId, string username);
    Guid? ValidateToken(string token);
}

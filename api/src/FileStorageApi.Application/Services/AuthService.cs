using FileStorageApi.Application.DTOs.Auth;
using FileStorageApi.Application.Interfaces;
using FileStorageApi.Domain.Interfaces;
using FileStorageApi.Domain.Exceptions;

namespace FileStorageApi.Application.Services;

public class AuthService
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtService _jwtService;

    public AuthService(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IJwtService jwtService)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _jwtService = jwtService;
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request)
    {
        var user = await _userRepository.GetByUsernameAsync(request.Username);
        if (user == null)
        {
            throw new NotFoundException("Invalid username or password.");
        }

        bool valid = _passwordHasher.VerifyPassword(request.Password, user.PasswordHash);
        if (!valid)
        {
            throw new UnauthorizedAccessException("Invalid username or password.");
        }

        var token = _jwtService.GenerateToken(user.Id, user.Username);
        return new LoginResponse(token);
    }
}

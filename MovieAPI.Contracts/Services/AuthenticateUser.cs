namespace MovieAPI.Contracts.Services;

/// <summary>Returns a signed token on success or null for invalid credentials.</summary>
public delegate Task<string?> AuthenticateUser(string username, string password, CancellationToken cancellationToken);

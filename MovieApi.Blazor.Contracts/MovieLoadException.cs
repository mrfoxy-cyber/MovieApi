namespace MovieApi.Blazor.Contracts;

public sealed class MovieLoadException(string message, Exception? inner = null) : Exception(message, inner);

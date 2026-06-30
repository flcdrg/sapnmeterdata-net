namespace SapnMeterData;

/// <summary>Raised when login fails.</summary>
public sealed class LoginException : Exception
{
    public LoginException(string message) : base(message) { }
}

/// <summary>Raised when failing to retrieve the csrf token and/or authorization.</summary>
public sealed class AuthException : Exception
{
    public AuthException(string message) : base(message) { }
}

/// <summary>Raised when failing to retrieve meter data.</summary>
public sealed class FetchException : Exception
{
    public FetchException(string message) : base(message) { }
}

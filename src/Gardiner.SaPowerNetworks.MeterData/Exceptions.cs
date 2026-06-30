namespace Gardiner.SaPowerNetworks.MeterData;

/// <summary>Thrown when the portal login handshake fails.</summary>
public sealed class LoginException(string message) : Exception(message);

/// <summary>Thrown when the CSRF token and/or authorization context cannot be retrieved.</summary>
public sealed class AuthException(string message) : Exception(message);

/// <summary>Thrown when meter data cannot be retrieved.</summary>
public sealed class FetchException(string message) : Exception(message);

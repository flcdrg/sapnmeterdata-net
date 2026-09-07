namespace Gardiner.SaPowerNetworks.MeterData;

/// <summary>Thrown when the portal login handshake fails.</summary>
public sealed class LoginException(string message) : Exception(message);

/// <summary>Thrown when the CSRF token and/or authorization context cannot be retrieved.</summary>
public sealed class AuthException(string message) : Exception(message);

/// <summary>Thrown when meter data cannot be retrieved.</summary>
public sealed class FetchException(string message) : Exception(message);

/// <summary>
/// Thrown when the portal redirects to its "Change Password" interstitial instead of the
/// requested page. The account must have its password changed via the portal website before
/// this library can be used.
/// </summary>
public sealed class PasswordChangeRequiredException(string message) : Exception(message);


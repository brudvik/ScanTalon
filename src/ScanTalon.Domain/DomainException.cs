namespace ScanTalon.Domain;

/// <summary>A rule of the domain was broken. The message is meant for the user.</summary>
public sealed class DomainException(string message) : Exception(message);

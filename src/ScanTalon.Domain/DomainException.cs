namespace ScanTalon.Domain;

/// <summary>
/// An expected failure the user can do something about (empty feeder, scanner busy, …), as opposed
/// to a bug. The user interface shows it as a warning rather than an error, in the user's language.
/// </summary>
/// <remarks>
/// <see cref="Exception.Message"/> is a short English description meant for the log only, e.g.
/// <c>SettingsRejected (409)</c>. The text shown to the user comes from <see cref="Code"/> and
/// <see cref="Arguments"/>; see <see cref="ErrorCode"/>.
/// </remarks>
public sealed class DomainException : Exception
{
    /// <summary>Creates the exception for <paramref name="code"/>.</summary>
    /// <param name="code">What went wrong.</param>
    /// <param name="arguments">Values the user-facing text refers to as {0}, {1}, … (see the code's documentation).</param>
    public DomainException(ErrorCode code, params object[] arguments)
        : base(arguments.Length == 0 ? code.ToString() : $"{code} ({string.Join(", ", arguments)})")
    {
        Code = code;
        Arguments = arguments;
    }

    /// <summary>What went wrong.</summary>
    public ErrorCode Code { get; }

    /// <summary>Values for the placeholders in the user-facing text.</summary>
    public IReadOnlyList<object> Arguments { get; }
}

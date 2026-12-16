namespace Jellyfin.Plugin.GoveeLights.Govee;

/// <summary>
/// A failure returned by Govee's official Developer API or its transport.
/// The exception never contains the API key.
/// </summary>
public sealed class GoveeCloudException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GoveeCloudException"/> class.
    /// </summary>
    /// <param name="errorCode">Stable machine-readable error code.</param>
    /// <param name="message">Human-readable description.</param>
    /// <param name="retryAfter">Optional server-requested retry delay.</param>
    /// <param name="innerException">Optional inner exception.</param>
    public GoveeCloudException(
        string errorCode,
        string message,
        TimeSpan? retryAfter = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
        RetryAfter = retryAfter;
    }

    /// <summary>
    /// Gets the stable machine-readable error code.
    /// </summary>
    public string ErrorCode { get; }

    /// <summary>
    /// Gets the server-requested retry delay, when available.
    /// </summary>
    public TimeSpan? RetryAfter { get; }
}

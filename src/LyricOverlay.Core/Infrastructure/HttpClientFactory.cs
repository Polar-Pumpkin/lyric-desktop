namespace LyricOverlay.Core.Infrastructure;

/// <summary>
/// Creates the application's shared <see cref="HttpClient"/> with the base address and
/// timeout policy applied exactly once. Clients are deliberately kept free of ctor
/// hardening so no two classes fight over the same instance's mutable settings.
/// </summary>
public static class HttpClientFactory
{
    public static HttpClient Create(string baseAddress) => Create(new Uri(baseAddress));

    public static HttpClient Create(Uri baseAddress) => new()
    {
        BaseAddress = baseAddress,
        Timeout = TimeSpan.FromSeconds(10),
    };
}

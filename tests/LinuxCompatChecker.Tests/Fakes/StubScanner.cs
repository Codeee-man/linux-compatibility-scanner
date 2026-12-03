using LinuxCompatChecker.Core.Scanning;

namespace LinuxCompatChecker.Tests.Fakes;

internal sealed class StubScanner(string name, Func<CancellationToken, Task<IReadOnlyList<ScannedApp>>> scan) : IAppScanner
{
    public string Name => name;

    public static StubScanner Returning(string name, params ScannedApp[] apps) =>
        new(name, _ => Task.FromResult<IReadOnlyList<ScannedApp>>(apps));

    public static StubScanner Failing(string name, Exception exception) =>
        new(name, _ => Task.FromException<IReadOnlyList<ScannedApp>>(exception));

    public Task<IReadOnlyList<ScannedApp>> ScanAsync(CancellationToken cancellationToken) => scan(cancellationToken);
}

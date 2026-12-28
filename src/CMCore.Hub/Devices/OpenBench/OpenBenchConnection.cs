using CMCore.Hub.Infrastructure.Networking;

namespace CMCore.Hub.Devices.OpenBench;

public sealed class OpenBenchConnection(IConfiguration configuration, SshCommandService ssh)
{
    public string? Host { get; } = configuration["Devices:OpenBench:Host"];
    private readonly string? user = configuration["Devices:OpenBench:User"];

    private readonly string identityFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh", "cmcore_openbench");

    public Task<string?> RunAsync(string command, CancellationToken cancellationToken) =>
        string.IsNullOrWhiteSpace(Host) || string.IsNullOrWhiteSpace(user)
            ? Task.FromResult<string?>(null)
            : ssh.RunAsync(Host, user, identityFile, command, cancellationToken);
}
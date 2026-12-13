namespace Contracts.Tests;

/// <summary>
/// Minimal approval testing: compares text with a committed <c>Snapshots/*.verified.txt</c> file
/// (copied next to the test assembly). On mismatch a <c>*.received.txt</c> is written beside it;
/// review it and copy it over the verified file to accept the change.
/// </summary>
internal static class Snapshot
{
    public static void Match(string actual, string name)
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "Snapshots");
        var verified = Path.Combine(directory, $"{name}.verified.txt");
        var received = Path.Combine(directory, $"{name}.received.txt");
        var normalized = actual.ReplaceLineEndings("\n").TrimEnd() + "\n";

        if (File.Exists(verified) && File.ReadAllText(verified).ReplaceLineEndings("\n") == normalized)
        {
            File.Delete(received);
            return;
        }

        Directory.CreateDirectory(directory);
        File.WriteAllText(received, normalized);
        Assert.Fail($"Snapshot '{name}' changed. Review {received} and copy it to tests/Contracts.Tests/Snapshots/{name}.verified.txt to accept.");
    }
}

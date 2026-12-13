using System.Runtime.CompilerServices;

namespace Contracts.Tests;

/// <summary>
/// Minimal approval testing: compares text with a committed <c>*.verified.txt</c> file next to the test.
/// On mismatch a <c>*.received.txt</c> is written; review it and rename it to accept the change.
/// </summary>
internal static class Snapshot
{
    public static void Match(string actual, string name, [CallerFilePath] string callerFile = "")
    {
        var directory = Path.Combine(Path.GetDirectoryName(callerFile)!, "Snapshots");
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
        Assert.Fail($"Snapshot '{name}' changed. Review {received} and rename it to {Path.GetFileName(verified)} to accept.");
    }
}

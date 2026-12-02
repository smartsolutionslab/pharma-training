using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The machine's memory at one moment (#580), read from <c>/proc</c>: the megabytes still available, the kernel's
/// memory pressure (<c>/proc/pressure/memory</c>, where the kernel has it) and the processes holding the most resident
/// memory, as "<c>{MB} MB {name} (pid {pid})</c>". A host that is ended by a signal logs nothing itself, and the memory at
/// the end of a job says nothing about the moment it ended; this does. Off Linux, or where a file cannot be read, a part
/// is empty rather than failing the run.
/// </summary>
public sealed record MemorySnapshot(long? AvailableMegabytes, string? Pressure, IReadOnlyList<string> Largest)
{
    private const int LargestCount = 5;

    public static MemorySnapshot Take() => new(AvailableMegabytesNow(), PressureNow(), LargestNow());

    public override string ToString() =>
        $"available {AvailableMegabytes?.ToString(CultureInfo.InvariantCulture) ?? "unknown"} MB; pressure {Pressure ?? "unknown"}; largest: {(Largest.Count == 0 ? "unknown" : string.Join(", ", Largest))}";

    private static long? AvailableMegabytesNow()
    {
        var kilobytes = KilobytesOf(ReadOrNull("/proc/meminfo"), "MemAvailable:");
        return kilobytes / 1024;
    }

    private static string? PressureNow()
    {
        var pressure = ReadOrNull("/proc/pressure/memory");
        return pressure is null ? null : string.Join("; ", pressure.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static List<string> LargestNow()
    {
        if (!Directory.Exists("/proc"))
        {
            return [];
        }

        List<(long Kilobytes, string Name, string Pid)> processes = [];
        foreach (var directory in Directory.EnumerateDirectories("/proc"))
        {
            var pid = Path.GetFileName(directory);
            if (!pid.All(char.IsAsciiDigit))
            {
                continue;
            }

            var status = ReadOrNull(Path.Combine(directory, "status"));
            if (KilobytesOf(status, "VmRSS:") is { } kilobytes)
            {
                processes.Add((kilobytes, ValueOf(status, "Name:") ?? "?", pid));
            }
        }

        return [.. processes
            .OrderByDescending(process => process.Kilobytes)
            .Take(LargestCount)
            .Select(process => $"{(process.Kilobytes / 1024).ToString(CultureInfo.InvariantCulture)} MB {process.Name} (pid {process.Pid})")];
    }

    private static long? KilobytesOf(string? text, string key) =>
        ValueOf(text, key)?.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var number, ..]
            && long.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out var kilobytes)
            ? kilobytes
            : null;

    private static string? ValueOf(string? text, string key) =>
        text?.Split('\n').FirstOrDefault(line => line.StartsWith(key, StringComparison.Ordinal))?[key.Length..].Trim();

    private static string? ReadOrNull(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}

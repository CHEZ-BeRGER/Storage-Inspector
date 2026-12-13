using System.Diagnostics;
using System.IO.Enumeration;

namespace StorageInspector;

internal static class StorageScanner
{
    private const int CpuSampleMilliseconds = 1000;
    private const long MinimumFileSize = 1L << 30;
    private const long HeavyProcessMemoryBytes = 1L << 30;
    private const double HeavyProcessCpuPercent = 5.0;

    public static ScanResult Scan(
        string? root,
        int topCount,
        IProgress<string> progress,
        CancellationToken cancellationToken,
        long minimumFileSize = MinimumFileSize)
    {
        if (minimumFileSize < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumFileSize), "Minimum file size must be at least one byte.");
        }

        var roots = string.IsNullOrWhiteSpace(root)
            ? OperatingSystem.IsLinux() ? new[] { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) } : GetFixedDriveRoots()
            : new[] { root };
        if (roots.Length == 0)
        {
            throw new InvalidOperationException("No storage locations were found to scan.");
        }

        var stopwatch = Stopwatch.StartNew();
        var largestFiles = FindLargestFiles(
            roots,
            topCount,
            minimumFileSize,
            progress,
            cancellationToken,
            out var skippedEntries);

        progress.Report("Checking current process memory and CPU usage...");
        var processes = SampleProcesses(cancellationToken);
        largestFiles.AddRange(FindResourceHeavyExecutables(processes, minimumFileSize, ref skippedEntries));
        largestFiles = largestFiles
            .OrderByDescending(file => file.Size)
            .ToList();
        stopwatch.Stop();

        return new ScanResult(largestFiles, processes, skippedEntries, stopwatch.Elapsed, roots);
    }

    private static string[] GetFixedDriveRoots()
    {
        var roots = new List<string>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                {
                    roots.Add(drive.RootDirectory.FullName);
                }
            }
            catch (IOException)
            {
                // A drive can disappear or become unavailable during discovery.
            }
            catch (UnauthorizedAccessException)
            {
                // Some drives may not be accessible to the current user.
            }
        }

        return roots.ToArray();
    }

    private static List<FileEntry> FindLargestFiles(
        string[] roots,
        int topCount,
        long minimumFileSize,
        IProgress<string> progress,
        CancellationToken cancellationToken,
        out int skippedEntries)
    {
        var largest = new PriorityQueue<FileEntry, long>();
        skippedEntries = 0;
        var statusTimer = Stopwatch.StartNew();

        foreach (var root in roots)
        {
            progress.Report($"Scanning {root}...");
            var directories = new Stack<string>();
            directories.Push(root);

            while (directories.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var directory = directories.Pop();
                if (statusTimer.ElapsedMilliseconds >= 500)
                {
                    progress.Report($"Scanning {directory}");
                    statusTimer.Restart();
                }

                try
                {
                    var entries = new FileSystemEnumerable<DirectoryEntry>(
                        directory,
                        static (ref FileSystemEntry entry) => new DirectoryEntry(
                            entry.ToFullPath(),
                            (entry.Attributes & FileAttributes.Directory) != 0,
                            (entry.Attributes & FileAttributes.Directory) == 0 ? entry.Length : 0),
                        new EnumerationOptions
                        {
                            AttributesToSkip = FileAttributes.ReparsePoint,
                            IgnoreInaccessible = false,
                            RecurseSubdirectories = false
                        });

                    foreach (var entry in entries)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (entry.IsDirectory)
                        {
                            directories.Push(entry.Path);
                        }
                        else if (entry.Size >= minimumFileSize)
                        {
                            var item = new FileEntry(
                                entry.Path,
                                entry.Size,
                                $"At least {FormatBytes(minimumFileSize)}");
                            if (largest.Count < topCount)
                            {
                                largest.Enqueue(item, item.Size);
                            }
                            else if (item.Size > largest.Peek().Size)
                            {
                                largest.Dequeue();
                                largest.Enqueue(item, item.Size);
                            }
                        }
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    skippedEntries++;
                }
                catch (IOException)
                {
                    skippedEntries++;
                }
                catch (System.Security.SecurityException)
                {
                    skippedEntries++;
                }
            }
        }

        return largest.UnorderedItems
            .Select(item => item.Element)
            .OrderByDescending(file => file.Size)
            .ToList();
    }

    private static List<ProcessStats> SampleProcesses(CancellationToken cancellationToken)
    {
        var before = CaptureProcesses();
        var stopwatch = Stopwatch.StartNew();
        if (cancellationToken.WaitHandle.WaitOne(CpuSampleMilliseconds))
        {
            cancellationToken.ThrowIfCancellationRequested();
        }
        stopwatch.Stop();

        var after = CaptureProcesses();
        var elapsedSeconds = stopwatch.Elapsed.TotalSeconds;
        var processorCount = Math.Max(1, Environment.ProcessorCount);
        var results = new List<ProcessStats>();

        foreach (var current in after.Values)
        {
            var cpuPercent = 0.0;
            if (before.TryGetValue(current.Id, out var previous))
            {
                var cpuDelta = current.CpuTime - previous.CpuTime;
                cpuPercent = Math.Max(0, cpuDelta.TotalSeconds / elapsedSeconds / processorCount * 100.0);
            }

            results.Add(new ProcessStats(
                current.Id,
                current.Name,
                current.WorkingSetBytes,
                cpuPercent,
                current.ExecutablePath));
        }

        return results;
    }

    private static Dictionary<int, ProcessSnapshot> CaptureProcesses()
    {
        var processes = new Dictionary<int, ProcessSnapshot>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    processes[process.Id] = new ProcessSnapshot(
                        process.Id,
                        process.ProcessName,
                        process.WorkingSet64,
                        process.TotalProcessorTime,
                        TryGetExecutablePath(process));
                }
                catch (InvalidOperationException)
                {
                    // The process may exit while it is being sampled.
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    // The operating system may deny access to process details.
                }
                catch (NotSupportedException)
                {
                    // Some process properties may not be available on every platform.
                }
            }
        }

        return processes;
    }

    private static string? TryGetExecutablePath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private static List<FileEntry> FindResourceHeavyExecutables(
        IEnumerable<ProcessStats> processes,
        long minimumFileSize,
        ref int skippedEntries)
    {
        var results = new List<FileEntry>();
        var pathComparer = OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;
        var seenPaths = new HashSet<string>(pathComparer);

        foreach (var process in processes)
        {
            if (process.CpuPercent < HeavyProcessCpuPercent
                && process.WorkingSetBytes < HeavyProcessMemoryBytes)
            {
                continue;
            }

            var path = process.ExecutablePath;
            if (string.IsNullOrWhiteSpace(path) || !seenPaths.Add(path))
            {
                continue;
            }

            try
            {
                var file = new FileInfo(path);
                if (file.Exists && file.Length < minimumFileSize)
                {
                    results.Add(new FileEntry(
                        file.FullName,
                        file.Length,
                        $"Active process: {process.Name} (high CPU or memory)"));
                }
            }
            catch (UnauthorizedAccessException)
            {
                skippedEntries++;
            }
            catch (IOException)
            {
                skippedEntries++;
            }
            catch (System.Security.SecurityException)
            {
                skippedEntries++;
            }
        }

        return results;
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB", "PB"];
        var size = (double)bytes;
        var unitIndex = 0;
        while (size >= 1024 && unitIndex < units.Length - 1)
        {
            size /= 1024;
            unitIndex++;
        }

        return $"{size:0.##} {units[unitIndex]}";
    }
}

internal readonly record struct DirectoryEntry(string Path, bool IsDirectory, long Size);
internal sealed record FileEntry(string Path, long Size, string Reason);
internal sealed record ProcessSnapshot(
    int Id,
    string Name,
    long WorkingSetBytes,
    TimeSpan CpuTime,
    string? ExecutablePath);
internal sealed record ProcessStats(
    int Id,
    string Name,
    long WorkingSetBytes,
    double CpuPercent,
    string? ExecutablePath);
internal sealed record ScanResult(
    List<FileEntry> LargestFiles,
    List<ProcessStats> Processes,
    int SkippedEntries,
    TimeSpan Duration,
    string[] Roots);

using System.Globalization;
using StorageInspector;

const int defaultTopCount = 20;
const long defaultMinimumFileSize = 1L << 30;

if (args.Contains("--help", StringComparer.Ordinal))
{
    PrintUsage();
    return 0;
}

string? root = null;
var topCount = defaultTopCount;
var minimumFileSize = defaultMinimumFileSize;
var showDetails = false;
try
{
    for (var index = 0; index < args.Length; index++)
    {
        switch (args[index])
        {
            case "--root" when index + 1 < args.Length:
                root = Path.GetFullPath(args[++index]);
                if (!Directory.Exists(root))
                {
                    throw new ArgumentException($"Directory does not exist: {root}");
                }
                break;
            case "--top" when index + 1 < args.Length:
                if (!int.TryParse(args[++index], NumberStyles.Integer, CultureInfo.InvariantCulture, out topCount)
                    || topCount is < 1 or > 1000)
                {
                    throw new ArgumentException("--top must be a number from 1 to 1000.");
                }
                break;
            case "--min-size" when index + 1 < args.Length:
                minimumFileSize = ParseMinimumFileSize(args[++index]);
                break;
            case "--details":
                showDetails = true;
                break;
            default:
                throw new ArgumentException($"Unknown or incomplete option: {args[index]}");
        }
    }
}
catch (ArgumentException exception)
{
    Console.Error.WriteLine(exception.Message);
    PrintUsage();
    return 2;
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

var scanRoot = root ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
WriteHolidayLine("Merry Christmas! Storage Inspector — Linux terminal edition", ConsoleColor.Green);
Console.WriteLine(
    $"Files at least {StorageScanner.FormatBytes(minimumFileSize)}, plus smaller executables of resource-heavy processes.");
Console.WriteLine($"Scanning: {GetCompactPath(scanRoot)}");
Console.WriteLine("Press Ctrl+C to cancel.");

try
{
    var progress = new TerminalProgress();
    var result = await Task.Run(
        () => StorageScanner.Scan(root, topCount, progress, cancellation.Token, minimumFileSize),
        cancellation.Token);
    progress.Clear();

    Console.WriteLine();
    WriteHolidayLine($"Largest files ({result.LargestFiles.Count})", ConsoleColor.Red);
    for (var index = 0; index < result.LargestFiles.Count; index++)
    {
        var file = result.LargestFiles[index];
        var fileName = Path.GetFileName(file.Path);
        Console.WriteLine($"  {index + 1}. {StorageScanner.FormatBytes(file.Size),8}  {fileName}");
        if (showDetails)
        {
            Console.WriteLine($"     Path: {file.Path}");
            Console.WriteLine($"     Why: {file.Reason}");
        }
        else
        {
            var directory = GetCompactPath(Path.GetDirectoryName(file.Path) ?? string.Empty);
            if (!string.IsNullOrEmpty(directory))
            {
                Console.WriteLine($"     {directory}");
            }
        }
    }
    if (result.LargestFiles.Count == 0)
    {
        Console.WriteLine("No qualifying files found.");
    }

    Console.WriteLine();
    WriteHolidayLine("Processes by memory (working set)", ConsoleColor.Green);
    Console.WriteLine($"{ "MEMORY",10}  { "PID",8}  PROCESS");
    foreach (var process in result.Processes
                 .OrderByDescending(process => process.WorkingSetBytes)
                 .Take(10))
    {
        Console.WriteLine(
            $"{StorageScanner.FormatBytes(process.WorkingSetBytes),10}  {process.Id,8}  {process.Name}");
    }

    Console.WriteLine();
    WriteHolidayLine("Processes by CPU (one-second sample)", ConsoleColor.Red);
    Console.WriteLine($"{ "CPU",10}  { "PID",8}  PROCESS");
    foreach (var process in result.Processes
                 .OrderByDescending(process => process.CpuPercent)
                 .Take(10))
    {
        Console.WriteLine($"{process.CpuPercent,9:0.0}%  {process.Id,8}  {process.Name}");
    }

    Console.WriteLine();
    WriteHolidayLine(
        $"Finished in {result.Duration.TotalSeconds:0.0}s; skipped {result.SkippedEntries} inaccessible or changed entries.",
        ConsoleColor.Green);
    return 0;
}
catch (OperationCanceledException)
{
    Console.WriteLine();
    Console.WriteLine("Scan cancelled.");
    return 130;
}
catch (Exception exception) when (exception is IOException
                                  or UnauthorizedAccessException
                                  or InvalidOperationException)
{
    Console.Error.WriteLine();
    Console.Error.WriteLine($"Scan failed: {exception.Message}");
    return 1;
}

static void PrintUsage()
{
    Console.WriteLine("Usage: storage-inspector [--root DIRECTORY] [--top COUNT] [--min-size SIZE] [--details]");
    Console.WriteLine("Default: scan your home directory and list the top 20 qualifying files at least 1 GB.");
    Console.WriteLine("--min-size accepts an integer followed by MB, GB, or TB (example: 500MB).");
    Console.WriteLine("--details shows each file's full path and why it was listed.");
}

static string GetCompactPath(string path)
{
    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    if (!string.IsNullOrEmpty(home)
        && (string.Equals(path, home, StringComparison.Ordinal)
            || path.StartsWith(
                home + Path.DirectorySeparatorChar,
                StringComparison.Ordinal)))
    {
        path = "~" + path[home.Length..];
    }

    const int maxLength = 64;
    return path.Length > maxLength
        ? $"…{path[^(maxLength - 1)..]}"
        : path;
}

static long ParseMinimumFileSize(string value)
{
    var trimmedValue = value.Trim();
    var (number, bytesPerUnit) = trimmedValue.EndsWith("MB", StringComparison.OrdinalIgnoreCase)
        ? (trimmedValue[..^2], 1L << 20)
        : trimmedValue.EndsWith("GB", StringComparison.OrdinalIgnoreCase)
            ? (trimmedValue[..^2], 1L << 30)
            : trimmedValue.EndsWith("TB", StringComparison.OrdinalIgnoreCase)
                ? (trimmedValue[..^2], 1L << 40)
                : throw new ArgumentException("--min-size must include a unit: MB, GB, or TB (for example, 500MB).");

    if (!long.TryParse(number.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
        || amount < 1)
    {
        throw new ArgumentException("--min-size must be a positive whole number followed by MB, GB, or TB.");
    }

    try
    {
        return checked(amount * bytesPerUnit);
    }
    catch (OverflowException)
    {
        throw new ArgumentException("--min-size is too large.");
    }
}

static void WriteHolidayLine(string value, ConsoleColor color)
{
    if (Console.IsOutputRedirected)
    {
        Console.WriteLine(value);
        return;
    }

    var previousColor = Console.ForegroundColor;
    try
    {
        Console.ForegroundColor = color;
        Console.WriteLine(value);
    }
    finally
    {
        Console.ForegroundColor = previousColor;
    }
}

sealed class TerminalProgress : IProgress<string>
{
    private int _previousLength;
    private bool _reportedScanning;

    public void Report(string value)
    {
        if (Console.IsOutputRedirected)
        {
            if (value.StartsWith("Scanning ", StringComparison.Ordinal))
            {
                if (!_reportedScanning)
                {
                    Console.WriteLine("Scanning files...");
                    _reportedScanning = true;
                }
                return;
            }

            Console.WriteLine(value);
            return;
        }

        var line = value.StartsWith("Scanning ", StringComparison.Ordinal)
            ? "Scanning files..."
            : value;
        Console.Write('\r');
        Console.Write(line.PadRight(_previousLength));
        _previousLength = line.Length;
    }

    public void Clear()
    {
        if (_previousLength == 0)
        {
            return;
        }
        Console.Write('\r');
        Console.Write(new string(' ', _previousLength));
        Console.Write('\r');
        _previousLength = 0;
    }
}

using System.Globalization;
using System.Windows.Forms;

namespace StorageInspector;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        try
        {
            var (root, topCount) = ParseArguments(args);
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm(root, topCount));
        }
        catch (ArgumentException exception)
        {
            MessageBox.Show(
                $"{exception.Message}\n\nUsage: StorageInspector.exe [--root <folder>] [--top <count>]",
                "Storage Inspector",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private static (string? Root, int TopCount) ParseArguments(string[] args)
    {
        string? root = null;
        var topCount = 20;

        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--root" when index + 1 < args.Length:
                    root = Path.GetFullPath(args[++index]);
                    if (!Directory.Exists(root))
                    {
                        throw new ArgumentException($"Folder does not exist: {root}");
                    }
                    break;
                case "--top" when index + 1 < args.Length:
                    if (!int.TryParse(args[++index], NumberStyles.Integer, CultureInfo.InvariantCulture, out topCount)
                        || topCount < 1
                        || topCount > 1000)
                    {
                        throw new ArgumentException("--top must be a number from 1 to 1000.");
                    }
                    break;
                default:
                    throw new ArgumentException($"Unknown or incomplete option: {args[index]}");
            }
        }

        return (root, topCount);
    }
}

namespace HostSpike;

/// <summary>
/// Command line: HostSpike.exe [--gvim &lt;path&gt;] [--servername &lt;name&gt;] [-- &lt;extra gvim args&gt;]
/// </summary>
public sealed class LaunchOptions
{
    public string GvimPath { get; private init; } = "";
    public string ServerName { get; private init; } = "HOSTSPIKE";
    public IReadOnlyList<string> ExtraArgs { get; private init; } = Array.Empty<string>();

    public static LaunchOptions Parse(string[] args)
    {
        string? gvim = null;
        string server = "HOSTSPIKE";
        var extra = new List<string>();

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--gvim" when i + 1 < args.Length:
                    gvim = args[++i];
                    break;
                case "--servername" when i + 1 < args.Length:
                    server = args[++i];
                    break;
                case "--":
                    extra.AddRange(args.Skip(i + 1));
                    i = args.Length;
                    break;
                default:
                    throw new ArgumentException(
                        $"Unrecognised argument '{args[i]}'.\n\nUsage: HostSpike.exe [--gvim <path>] [--servername <name>] [-- <extra gvim args>]");
            }
        }

        return new LaunchOptions
        {
            GvimPath = ResolveGvimPath(gvim),
            ServerName = server,
            ExtraArgs = extra,
        };
    }

    private static string ResolveGvimPath(string? explicitPath)
    {
        if (!string.IsNullOrEmpty(explicitPath))
        {
            if (!File.Exists(explicitPath))
                throw new FileNotFoundException($"gvim not found at '{explicitPath}'.");
            return explicitPath;
        }

        var fromEnv = Environment.GetEnvironmentVariable("GVIM_EXE");
        if (!string.IsNullOrEmpty(fromEnv) && File.Exists(fromEnv))
            return fromEnv;

        // Typical vim.org installer layout: C:\Program Files\Vim\vim91\gvim.exe
        foreach (var root in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                 })
        {
            var vimRoot = Path.Combine(root, "Vim");
            if (!Directory.Exists(vimRoot)) continue;

            var candidate = Directory.GetDirectories(vimRoot, "vim*")
                .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase)
                .Select(d => Path.Combine(d, "gvim.exe"))
                .FirstOrDefault(File.Exists);
            if (candidate != null) return candidate;
        }

        var pathDirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator);
        foreach (var dir in pathDirs)
        {
            var candidate = Path.Combine(dir.Trim(), "gvim.exe");
            if (File.Exists(candidate)) return candidate;
        }

        throw new FileNotFoundException(
            "Could not find gvim.exe. Pass --gvim <path>, set GVIM_EXE, or put gvim.exe on PATH.");
    }
}

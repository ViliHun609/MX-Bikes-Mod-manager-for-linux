namespace MXBikesModManager;

public enum CliMode
{
    Gui,
    Scan,
    PluginStatus,
    InstallPlugin,
    UninstallPlugin,
    StorageReport,
    Help
}

public sealed class CliOptions
{
    public string? ConfigPath { get; }
    public string? ModsRoot { get; }
    public string? InstallRoot { get; }
    public string? FromPath { get; }
    public string? Tab { get; }
    public string? Theme { get; }
    public bool RemoveSettings { get; }
    public bool Json { get; }
    public CliMode Mode { get; }

    public CliOptions(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--config" or "-c":
                    ConfigPath = Next(args, ref i);
                    break;
                case "--mods" or "-m":
                    ModsRoot = Next(args, ref i);
                    break;
                case "--game":
                    InstallRoot = Next(args, ref i);
                    break;
                case "--from":
                    FromPath = Next(args, ref i);
                    break;
                case "--tab" or "-t":
                    Tab = Next(args, ref i);
                    break;
                case "--theme":
                    Theme = Next(args, ref i);
                    break;
                case "--scan" or "-s":
                    Mode = CliMode.Scan;
                    break;
                case "--plugin-status":
                    Mode = CliMode.PluginStatus;
                    break;
                case "--install-mxbmrp3":
                    Mode = CliMode.InstallPlugin;
                    break;
                case "--uninstall-mxbmrp3":
                    Mode = CliMode.UninstallPlugin;
                    break;
                case "--remove-settings":
                    RemoveSettings = true;
                    break;
                case "--storage-report":
                    Mode = CliMode.StorageReport;
                    break;
                case "--json":
                    Json = true;
                    break;
                case "--help" or "-h":
                    Mode = CliMode.Help;
                    break;
            }
        }
    }

    private static string? Next(string[] args, ref int index)
        => index + 1 < args.Length ? args[++index] : null;

    public static string Usage =>
        """
        MX Bikes Mod Manager

        Usage:
          MXBikesModManager [--config <appsettings.json>] [--mods <mods folder>] [--tab <key>] [--theme <name>]
          MXBikesModManager --scan [--config <path>] [--mods <mods folder>]
          MXBikesModManager --plugin-status [--config <path>] [--game <game folder>]
          MXBikesModManager --install-mxbmrp3 [--from <mxbmrp3.zip>] [--config <path>] [--game <game folder>]
          MXBikesModManager --uninstall-mxbmrp3 [--remove-settings] [--config <path>] [--game <game folder>]
          MXBikesModManager --storage-report [--json] [--config <path>] [--mods <mods folder>]

        Options:
          -c, --config   Path to appsettings.json (default: next to the app, then the repo root)
          -m, --mods     Override the mods folder for this run
              --game     Override the game install folder (the one containing mxbikes.exe)
          -t, --tab      Open on this mod type (bikes, tracks, tyres, rider, misc)
              --theme    Override the theme for this run (ember, midnight, forest, violet, mono)
          -s, --scan     Scan the mods folder, print a summary and exit (no window)
              --plugin-status     Show the MXBMRP3 HUD plugin state and latest version
              --install-mxbmrp3   Install/update the MXBMRP3 HUD plugin into the game's plugins folder
              --uninstall-mxbmrp3 Remove the plugin files (settings are kept by default)
              --remove-settings   With --uninstall-mxbmrp3: also remove the plugin's settings, HUD profiles and logs
              --from     Local mxbmrp3.zip to install instead of downloading the latest release
              --storage-report    Print mod and app-data storage usage and exit
              --json     With --storage-report: print JSON instead of text
          -h, --help     Show this help
        """;
}

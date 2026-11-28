using System.Text.Json;
using MXBikesModManager.Services;
using Xunit;

namespace MXBikesModManager.Tests;

public class StorageReportTests
{
    private static void WriteFile(string path, int bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
    }

    [Fact]
    public async Task Report_includes_mods_and_app_data_totals()
    {
        using var env = new TestEnvironment();
        env.Touch("bikes/Test Bike.pkz", new string('x', 256));
        env.Touch("tracks/Mods/Test Track/capa.tga", new string('y', 128));

        WriteFile(Path.Combine(env.Config.Data.Cache, "modmeta.json"), 32);
        WriteFile(Path.Combine(env.Config.Data.Downloads, "mxbmrp3-1.0.zip"), 64);
        WriteFile(Path.Combine(env.Config.Data.Logs, "app.log"), 16);
        WriteFile(Path.Combine(env.Config.Data.Root, "tools", "appimagetool.AppImage"), 8);
        WriteFile(Path.Combine(env.Config.Data.Sounds, "bike.json"), 4);
        WriteFile(Path.Combine(env.Config.Data.Root, "unexpected", "blob.bin"), 1024);

        var report = await new StorageReportService(env.Config).BuildAsync();

        var mods = report.Sections.Single(section => section.Key == "mods");
        Assert.True(mods.Bytes >= 384);
        Assert.Equal(2, report.ModsCount);
        Assert.Equal(2, report.EnabledCount);
        Assert.Equal(0, report.DisabledCount);
        Assert.Contains(mods.Rows, row => row.Key == "bikes" && row.Entries == 1);

        var data = report.Sections.Single(section => section.Key == "data");
        Assert.Contains(data.Rows, row => row.Label == "Metadata cache");
        Assert.Contains(data.Rows, row => row.Label == "Plugin downloads");
        Assert.Contains(data.Rows, row => row.Label == "Bike sound records");
        Assert.Contains(data.Rows, row => row.Label == "unexpected");
        Assert.True(data.Bytes >= 1024);

        Assert.All(data.Rows, row => Assert.True(row.Share >= 0 && row.Share <= 100));
        Assert.NotEmpty(report.Volumes);
    }

    [Fact]
    public async Task Formatter_prints_sections_rows_and_warnings()
    {
        using var env = new TestEnvironment();
        env.Touch("bikes/Bike.pkz", "bike");
        var report = await new StorageReportService(env.Config).BuildAsync();
        report.Warnings.Add("example warning");

        var text = StorageReportFormatter.ToText(report);

        Assert.Contains("Storage report", text);
        Assert.Contains("Game mods", text);
        Assert.Contains("App data", text);
        Assert.Contains("Free space", text);
        Assert.Contains("example warning", text);
        Assert.Contains("Bikes", text);
    }

    [Fact]
    public async Task Json_output_has_sections_and_rows()
    {
        using var env = new TestEnvironment();
        env.Touch("bikes/Bike.pkz", "bike");

        var report = await new StorageReportService(env.Config).BuildAsync();
        var json = StorageReportFormatter.ToJson(report);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.True(root.TryGetProperty("sections", out var sections));
        Assert.Equal(2, sections.GetArrayLength());
        Assert.True(root.TryGetProperty("modsCount", out _));
        Assert.True(root.TryGetProperty("sections", out _));
    }

    [Fact]
    public async Task Missing_mods_folder_is_reported_not_thrown()
    {
        using var env = new TestEnvironment(config =>
        {
            config.Game.ModsRoot = Path.Combine(envRoot(), "missing-mods");
            config.Game.AutoDetect = false;
        });

        var report = await new StorageReportService(env.Config).BuildAsync();

        Assert.Contains(report.Warnings, warning =>
            warning.Contains("mods folder", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Mods folder not set", report.Sections.Single(s => s.Key == "mods").Summary);
    }

    private static string envRoot() =>
        Path.Combine(Path.GetTempPath(), "mxbikes-tests", Guid.NewGuid().ToString("N"));
}

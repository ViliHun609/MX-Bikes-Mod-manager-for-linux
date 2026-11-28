using System.IO.Compression;
using MXBikesModManager.Services;
using Xunit;

namespace MXBikesModManager.Tests;

public class BikeSoundTests
{
    private const string Bike = "MX1OEM_2023_Yamaha_YZ450F";

    private static string MakeZip(string directory, string name, params (string Entry, string Content)[] files)
    {
        var path = Path.Combine(directory, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entry, content) in files)
        {
            var archiveEntry = zip.CreateEntry(entry);
            using var stream = archiveEntry.Open();
            using var writer = new StreamWriter(stream);
            writer.Write(content);
        }
        return path;
    }

    [Fact]
    public async Task Sound_archive_is_detected_and_installed_into_the_bike_root()
    {
        using var env = new TestEnvironment();
        var bikeRoot = env.MakeDirectory($"bikes/{Bike}");
        env.MakeDirectory($"bikes/{Bike}/paints");
        env.Touch($"bikes/{Bike}/paints/blue.pnt", "paint");
        env.Touch($"bikes/{Bike}/model.edf", "model");
        env.Touch($"bikes/{Bike}/sfx.cfg", "stock");

        var zip = MakeZip(env.Root, "450 Sound Mod.zip",
            ("450 Sound Mod/sfx.cfg", "new-sfx"),
            ("450 Sound Mod/engine.scl", "new-scl"),
            ("450 Sound Mod/YZ450F_onlow.wav", "sound"),
            ("450 Sound Mod/paints/evil.pnt", "evil"),
            ("450 Sound Mod/README.md", "docs"));

        var installer = new InstallService(env.Config);
        var plan = installer.Analyze(zip);

        Assert.True(plan.IsBikeSound);
        Assert.True(plan.NeedsTypeChoice);
        Assert.Equal("bike sound pack (wav/scl/cfg)", plan.DetectedKind);

        Assert.True(installer.FinalizeSound(plan, Bike));
        var result = await installer.InstallAsync(plan);

        Assert.True(result.Success, result.Message);
        Assert.Equal("new-sfx", File.ReadAllText(Path.Combine(bikeRoot, "sfx.cfg")));
        Assert.Equal("new-scl", File.ReadAllText(Path.Combine(bikeRoot, "engine.scl")));
        Assert.Equal("sound", File.ReadAllText(Path.Combine(bikeRoot, "YZ450F_onlow.wav")));
        Assert.Equal("model", File.ReadAllText(Path.Combine(bikeRoot, "model.edf")));
        Assert.Equal("paint", File.ReadAllText(Path.Combine(bikeRoot, "paints", "blue.pnt")));
        Assert.False(File.Exists(Path.Combine(bikeRoot, "README.md")));
        Assert.False(File.Exists(Path.Combine(bikeRoot, "paints", "evil.pnt")));
        Assert.False(Directory.Exists(Path.Combine(bikeRoot, "450 Sound Mod")));

        var record = new BikeSoundService(env.Config).Load(Bike);
        Assert.NotNull(record);
        Assert.Equal("450 Sound Mod.zip", record!.Pack);
        Assert.Contains(record.Files, f => f.Path == "YZ450F_onlow.wav" && f.Backup is null);
        Assert.Contains(record.Files, f => f.Path == "sfx.cfg" && f.Backup is not null);
    }

    [Fact]
    public async Task Removing_a_sound_pack_deletes_added_files_and_restores_replaced_ones()
    {
        using var env = new TestEnvironment();
        var bikeRoot = env.MakeDirectory($"bikes/{Bike}");
        env.MakeDirectory($"bikes/{Bike}/paints");
        env.Touch($"bikes/{Bike}/paints/blue.pnt", "paint");
        env.Touch($"bikes/{Bike}/model.edf", "model");
        env.Touch($"bikes/{Bike}/sfx.cfg", "stock-sfx");
        env.Touch($"bikes/{Bike}/engine.scl", "stock-scl");

        var zip = MakeZip(env.Root, "sound.zip",
            ("sound/sfx.cfg", "pack-sfx"),
            ("sound/engine.scl", "pack-scl"),
            ("sound/YZ450F_onlow.wav", "pack-wav"));

        var installer = new InstallService(env.Config);
        var plan = installer.Analyze(zip);
        Assert.True(plan.IsBikeSound);
        Assert.True(installer.FinalizeSound(plan, Bike));
        Assert.True((await installer.InstallAsync(plan)).Success);

        var sounds = new BikeSoundService(env.Config);
        var result = sounds.Remove(Bike);

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, result.Restored);
        Assert.Equal(1, result.Removed);
        Assert.Equal("stock-sfx", File.ReadAllText(Path.Combine(bikeRoot, "sfx.cfg")));
        Assert.Equal("stock-scl", File.ReadAllText(Path.Combine(bikeRoot, "engine.scl")));
        Assert.False(File.Exists(Path.Combine(bikeRoot, "YZ450F_onlow.wav")));
        Assert.Equal("paint", File.ReadAllText(Path.Combine(bikeRoot, "paints", "blue.pnt")));
        Assert.Equal("model", File.ReadAllText(Path.Combine(bikeRoot, "model.edf")));
        Assert.Null(sounds.Load(Bike));
    }

    [Fact]
    public async Task Sound_folder_pack_is_detected_and_installed_flat()
    {
        using var env = new TestEnvironment();
        var bikeRoot = env.MakeDirectory($"bikes/{Bike}");
        var source = env.MakeDirectory("downloads/My Sound Pack");
        File.WriteAllText(Path.Combine(source, "sfx.cfg"), "sfx");
        File.WriteAllText(Path.Combine(source, "idle.wav"), "wav");
        File.WriteAllText(Path.Combine(source, "notes.txt"), "docs");

        var installer = new InstallService(env.Config);
        var plan = installer.Analyze(source);

        Assert.True(plan.IsBikeSound);
        Assert.True(installer.FinalizeSound(plan, Bike));

        var result = await installer.InstallAsync(plan);

        Assert.True(result.Success, result.Message);
        Assert.Equal("sfx", File.ReadAllText(Path.Combine(bikeRoot, "sfx.cfg")));
        Assert.Equal("wav", File.ReadAllText(Path.Combine(bikeRoot, "idle.wav")));
        Assert.False(File.Exists(Path.Combine(bikeRoot, "notes.txt")));
    }

    [Fact]
    public async Task Sound_install_works_on_a_disabled_bike_folder()
    {
        using var env = new TestEnvironment();
        env.MakeDirectory($"bikes/{Bike}{env.Config.Config.Mods.DisabledSuffix}");

        var zip = MakeZip(env.Root, "sound.zip",
            ("sfx.cfg", "sfx"),
            ("idle.wav", "wav"));

        var installer = new InstallService(env.Config);
        var plan = installer.Analyze(zip);
        Assert.True(plan.IsBikeSound);
        Assert.True(installer.FinalizeSound(plan, Bike));

        var result = await installer.InstallAsync(plan);

        Assert.True(result.Success, result.Message);
        var disabled = Path.Combine(
            env.ModsRoot, "bikes", Bike + env.Config.Config.Mods.DisabledSuffix);
        Assert.True(File.Exists(Path.Combine(disabled, "sfx.cfg")));

        var record = new BikeSoundService(env.Config).Load(Bike);
        Assert.NotNull(record);
        Assert.Equal(Bike, record!.Bike);
    }

    [Fact]
    public void Sound_install_is_refused_for_a_missing_bike()
    {
        using var env = new TestEnvironment();
        var zip = MakeZip(env.Root, "sound.zip",
            ("sfx.cfg", "sfx"),
            ("idle.wav", "wav"));

        var installer = new InstallService(env.Config);
        var plan = installer.Analyze(zip);

        Assert.True(plan.IsBikeSound);
        Assert.False(installer.FinalizeSound(plan, "Does Not Exist"));
        Assert.Contains(plan.Warnings, warning => warning.Contains("does not exist", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Sound_pack_without_audio_is_not_detected_as_sound()
    {
        using var env = new TestEnvironment();
        var zip = MakeZip(env.Root, "config.zip",
            ("sfx.cfg", "sfx"),
            ("readme.md", "docs"));

        var installer = new InstallService(env.Config);
        var plan = installer.Analyze(zip);

        Assert.False(plan.IsBikeSound);
    }

    [Fact]
    public void Untracked_sound_files_are_detected_on_disk()
    {
        using var env = new TestEnvironment();
        env.MakeDirectory($"bikes/{Bike}/paints");
        env.Touch($"bikes/{Bike}/sfx.cfg", "sfx");
        env.Touch($"bikes/{Bike}/idle.wav", "wav");
        env.Touch($"bikes/{Bike}/model.edf", "model");
        env.Touch($"bikes/{Bike}/paints/blue.pnt", "paint");

        var detected = new BikeSoundService(env.Config).DetectUntracked();

        var pack = Assert.Single(detected);
        Assert.Equal(Bike, pack.Bike);
        Assert.Equal(2, pack.FileCount);
        Assert.Contains("sfx.cfg", pack.Files);
        Assert.Contains("idle.wav", pack.Files);
        Assert.DoesNotContain("model.edf", pack.Files);
        Assert.True(pack.Bytes > 0);
    }

    [Fact]
    public async Task Detection_skips_tracked_bikes_and_non_sound_folders()
    {
        using var env = new TestEnvironment();
        env.MakeDirectory($"bikes/{Bike}/paints");
        env.Touch($"bikes/{Bike}/paints/blue.pnt", "paint");

        var other = "MX1OEM_2023_Honda_CRF450R";
        env.MakeDirectory($"bikes/{other}");
        env.Touch($"bikes/{other}/sfx.cfg", "sfx");
        env.Touch($"bikes/{other}/idle.wav", "wav");

        var installer = new InstallService(env.Config);
        var zip = MakeZip(env.Root, "tracked.zip",
            ("sfx.cfg", "sfx"),
            ("engine.scl", "scl"),
            ("idle.wav", "wav"));
        var plan = installer.Analyze(zip);
        Assert.True(installer.FinalizeSound(plan, other));
        Assert.True((await installer.InstallAsync(plan)).Success);

        var detected = new BikeSoundService(env.Config).DetectUntracked();

        Assert.Empty(detected);
    }

    [Fact]
    public void Detected_sound_removal_deletes_only_the_sound_files()
    {
        using var env = new TestEnvironment();
        var bikeRoot = env.MakeDirectory($"bikes/{Bike}");
        env.MakeDirectory($"bikes/{Bike}/paints");
        env.Touch($"bikes/{Bike}/sfx.cfg", "sfx");
        env.Touch($"bikes/{Bike}/idle.wav", "wav");
        env.Touch($"bikes/{Bike}/model.edf", "model");
        env.Touch($"bikes/{Bike}/paints/blue.pnt", "paint");

        var sounds = new BikeSoundService(env.Config);
        Assert.Single(sounds.DetectUntracked());

        var result = sounds.RemoveDetected(Bike);

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, result.Removed);
        Assert.False(File.Exists(Path.Combine(bikeRoot, "sfx.cfg")));
        Assert.False(File.Exists(Path.Combine(bikeRoot, "idle.wav")));
        Assert.Equal("model", File.ReadAllText(Path.Combine(bikeRoot, "model.edf")));
        Assert.Equal("paint", File.ReadAllText(Path.Combine(bikeRoot, "paints", "blue.pnt")));
        Assert.Empty(sounds.DetectUntracked());
        Assert.Null(sounds.Load(Bike));
    }
}

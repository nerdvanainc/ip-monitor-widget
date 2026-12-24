using System.Text;
using IpMonitor.Core.Storage;
using IpMonitor.Core.Tracking;
using static IpMonitor.Core.Tests.TestData;

namespace IpMonitor.Core.Tests;

public class StorageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ipm-test-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "data.json");
    private static readonly string M1 = Mac(1).ToString();

    public StorageTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var store = new JsonStore(FilePath);
        var d = store.Load();
        Assert.False(store.FileExisted);
        Assert.Equal(1, d.Version);
        Assert.Empty(d.Aliases);
        Assert.Empty(d.Devices);
        Assert.Equal(5, d.Settings.HighlightMinutes);
        Assert.Equal(128, d.Settings.ScanThreads);
        Assert.Equal("auto", d.Settings.Language);
        Assert.Equal("Ctrl+Alt+Shift+I", d.Settings.Hotkey);
    }

    [Fact]
    public void Round_trip_keeps_korean_text_and_devices()
    {
        var store = new JsonStore(FilePath);
        var t = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(9));
        var data = new AppData();
        data.Aliases[M1] = "시험 보드";
        data.Devices.Add(new DeviceRecord { Mac = M1, Addresses = ["192.0.2.5"], FirstSeen = t, LastSeen = t, ConnectedAt = t, IsBaseline = true });
        data.Settings.Left = 12.5;
        data.Settings.Interfaces["eth0"] = false;
        Assert.True(store.Save(data));
        Assert.Contains("시험 보드", File.ReadAllText(FilePath, Encoding.UTF8));
        Assert.Equal(new[] { FilePath }, Directory.GetFiles(_dir));

        var again = new JsonStore(FilePath);
        var back = again.Load();
        Assert.True(again.FileExisted);
        Assert.Equal("시험 보드", back.Aliases[M1]);
        var r = Assert.Single(back.Devices);
        Assert.Equal(t, r.ConnectedAt);
        Assert.True(r.IsBaseline);
        Assert.Equal(new[] { "192.0.2.5" }, r.Addresses);
        Assert.Equal(12.5, back.Settings.Left);
        Assert.False(back.Settings.Interfaces["eth0"]);
    }

    [Fact]
    public void Out_of_range_and_null_values_are_normalized()
    {
        File.WriteAllText(FilePath, """
            {"Aliases":null,"Devices":null,"Settings":{"HighlightMinutes":0,"ScanThreads":9999,"Language":"jp",
             "Hotkey":"","Width":-5,"Height":0,"Left":1e300,"Interfaces":null}}
            """, new UTF8Encoding(true));
        var store = new JsonStore(FilePath);
        var d = store.Load();
        Assert.False(store.LastLoadRecovered);
        Assert.Empty(d.Aliases);
        Assert.Empty(d.Devices);
        Assert.Equal(1, d.Settings.HighlightMinutes);
        Assert.Equal(256, d.Settings.ScanThreads);
        Assert.Equal("auto", d.Settings.Language);
        Assert.Equal("Ctrl+Alt+Shift+I", d.Settings.Hotkey);
        Assert.Null(d.Settings.Width);
        Assert.Null(d.Settings.Height);
        Assert.Null(d.Settings.Left);
        Assert.NotNull(d.Settings.Interfaces);
    }

    [Fact]
    public void Bad_macs_and_ips_drop_only_that_item()
    {
        File.WriteAllText(FilePath, """
            {"Aliases":{"02-00-00-00-00-01":"a\nb","nonsense":"x","02:00:00:00:00:02":"  ","02:00:00:00:00:03":null},
             "Devices":[null,{"Mac":"bad","Addresses":["192.0.2.1"]},
               {"Mac":"02-00-00-00-00-01","Addresses":["192.0.2.2","999.1.1.1","x",null]},
               {"Mac":"02:00:00:00:00:04","Addresses":null}]}
            """);
        var d = new JsonStore(FilePath).Load();
        Assert.Equal(new[] { M1 }, d.Aliases.Keys);
        Assert.Equal("a b", d.Aliases[M1]);
        Assert.Equal(2, d.Devices.Count);
        Assert.Equal(M1, d.Devices[0].Mac);
        Assert.Equal(new[] { "192.0.2.2" }, d.Devices[0].Addresses);
        Assert.Empty(d.Devices[1].Addresses);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("""{"Settings":{"HighlightMinutes":"abc"}}""")]
    public void Corrupt_file_is_preserved(string content)
    {
        File.WriteAllText(FilePath, content);
        var store = new JsonStore(FilePath);
        Assert.Empty(store.Load().Aliases);
        Assert.True(store.FileExisted);
        Assert.True(store.LastLoadRecovered);
        Assert.False(File.Exists(FilePath));
        Assert.Equal(content, File.ReadAllText(Assert.Single(Directory.GetFiles(_dir, "*.corrupt-*"))));
    }

    [Fact]
    public void Corrupt_file_that_cannot_be_preserved_blocks_save()
    {
        File.WriteAllText(FilePath, "{ not json");
        var store = new JsonStore(FilePath) { PreserveHook = _ => false };
        store.Load();
        Assert.True(store.LastLoadFailed);
        Assert.False(store.Save(new AppData()));
        Assert.Equal("{ not json", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Unreadable_file_blocks_save_until_reload_succeeds()
    {
        if (!OperatingSystem.IsWindows()) return; // 공유 잠금으로 읽기 실패를 만드는 방법은 Windows 전용
        var store = new JsonStore(FilePath);
        Assert.True(store.Save(new AppData()));
        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            store.Load();
            Assert.True(store.LastLoadFailed);
        }
        Assert.False(store.Save(new AppData()));
        store.Load();
        Assert.False(store.LastLoadFailed);
        Assert.True(store.Save(new AppData()));
    }

    [Fact]
    public void Save_failure_returns_false_and_leaves_no_temp()
    {
        Directory.CreateDirectory(FilePath);
        Assert.False(new JsonStore(FilePath).Save(new AppData()));
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public void ReplaceAtomic_replaces_and_reports_missing_source()
    {
        var temp = Path.Combine(_dir, "t");
        var dest = Path.Combine(_dir, "d");
        File.WriteAllText(dest, "old");
        File.WriteAllText(temp, "new");
        FileUtil.ReplaceAtomic(temp, dest);
        Assert.Equal("new", File.ReadAllText(dest));
        Assert.ThrowsAny<IOException>(() => FileUtil.ReplaceAtomic(temp, dest));
    }

    [Fact]
    public void Notify_list_is_cleaned_and_protects_records_from_pruning()
    {
        File.WriteAllText(FilePath, $$"""{"Notify":["{{M1.ToLowerInvariant()}}","{{M1}}","bad",null]}""");
        var data = new JsonStore(FilePath).Load();
        Assert.Equal([M1], data.Notify);
        File.WriteAllText(FilePath, """{"Notify":null}""");
        Assert.Empty(new JsonStore(FilePath).Load().Notify);

        var old = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        data.Devices.Add(new DeviceRecord { Mac = M1, LastSeen = old });
        data.Prune(old.AddDays(200));
        Assert.Single(data.Devices);
    }

    [Fact]
    public void A_file_without_the_new_properties_keeps_the_defaults()
    {
        File.WriteAllText(FilePath, """{"Version":1,"Aliases":{},"Settings":{"HighlightMinutes":7}}""");
        var d = new JsonStore(FilePath).Load();
        Assert.Equal(7, d.Settings.HighlightMinutes);
        Assert.False(d.Settings.NotifyNew);
        Assert.True(d.Settings.NotifyConflict);
        Assert.Equal(("", "", "", ""), (d.Settings.NotifyNewFilter, d.Settings.SshCommand, d.Settings.TelnetCommand, d.Settings.ExtraPorts));
        Assert.Empty(d.SshUsers);
    }

    [Fact]
    public void New_values_are_normalized_and_survive_a_round_trip()
    {
        var longText = new string('x', 400);
        File.WriteAllText(FilePath, $$"""
            {"SshUsers":{"02-00-00-00-00-01":"pi","02:00:00:00:00:02":"","02:00:00:00:00:03":"-oX","02:00:00:00:00:04":null,"bad":"a"},
             "Settings":{"NotifyNew":true,"NotifyConflict":false,"NotifyNewFilter":"{{longText}}","SshCommand":"{{longText}}",
              "TelnetCommand":null,"ExtraPorts":"502 Modbus, 22"} }
            """);
        var store = new JsonStore(FilePath);
        var d = store.Load();
        Assert.Equal(new Dictionary<string, string> { [M1] = "pi", [Mac(2).ToString()] = "" }, d.SshUsers);
        Assert.Equal(300, d.Settings.NotifyNewFilter.Length);
        Assert.Equal(300, d.Settings.SshCommand.Length);
        Assert.Equal("", d.Settings.TelnetCommand);
        Assert.Equal("", d.Settings.ExtraPorts);

        d.Settings.ExtraPorts = " 502 Modbus ";
        Assert.True(store.Save(d));
        var back = store.Load();
        Assert.Equal("502 Modbus", back.Settings.ExtraPorts);
        Assert.True(back.Settings.NotifyNew);
        Assert.False(back.Settings.NotifyConflict);
        Assert.Equal("pi", back.SshUsers[M1]);

        File.WriteAllText(FilePath, """{"SshUsers":null,"Settings":{"NotifyNewFilter":null,"SshCommand":null,"ExtraPorts":null}}""");
        back = store.Load();
        Assert.Empty(back.SshUsers);
        Assert.Equal(("", "", ""), (back.Settings.NotifyNewFilter, back.Settings.SshCommand, back.Settings.ExtraPorts));
    }

    [Fact]
    public void Ssh_user_entry_protects_a_record_from_pruning()
    {
        var now = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var data = new AppData { Devices = [new DeviceRecord { Mac = M1, LastSeen = now.AddDays(-200) }] };
        data.SshUsers[M1] = "";
        data.Prune(now);
        Assert.Single(data.Devices);
    }

    [Fact]
    public void Prune_removes_old_records_without_alias()
    {
        var now = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        DeviceRecord R(int n, int daysAgo) => new() { Mac = Mac(n).ToString(), LastSeen = now.AddDays(-daysAgo) };
        var data = new AppData { Devices = [R(1, 91), R(2, 91), R(3, 89)] };
        data.Aliases[Mac(2).ToString()] = "keep";
        data.Prune(now);
        Assert.Equal(new[] { Mac(2).ToString(), Mac(3).ToString() }, data.Devices.Select(d => d.Mac));
    }
}

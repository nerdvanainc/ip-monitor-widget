using System.Xml.Linq;
using IpMonitor.Platform.AutoStart;
using Microsoft.Win32;

namespace IpMonitor.Platform.Tests;

public sealed class AutoStartTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ipmon-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Desktop_file_roundtrip()
    {
        var folder = Path.Combine(_dir, "autostart");
        var a = new DesktopAutoStart(folder, () => "/opt/my apps/IpMonitor");
        Assert.False(a.IsEnabled());
        Assert.True(a.Set(true));
        Assert.True(a.IsEnabled());
        var file = Assert.Single(Directory.GetFiles(folder));
        Assert.EndsWith(".desktop", file);
        var text = File.ReadAllText(file);
        Assert.Contains("\nExec=\"/opt/my apps/IpMonitor\"\n", text);
        Assert.StartsWith("[Desktop Entry]\n", text);
        Assert.True(a.Set(false));
        Assert.False(a.IsEnabled());
        Assert.True(a.Set(false)); // 없는 것을 지워도 성공
    }

    [Fact]
    public void Desktop_file_hidden_by_the_user_counts_as_disabled()
    {
        var a = new DesktopAutoStart(_dir, () => "/opt/x");
        Assert.True(a.Set(true));
        File.AppendAllText(Directory.GetFiles(_dir)[0], "Hidden=true\n");
        Assert.False(a.IsEnabled());
    }

    [Theory]
    [InlineData("/a/b", "\"/a/b\"")]
    [InlineData("/a/$x", "\"/a/\\\\$x\"")]
    [InlineData("/a/q\"q", "\"/a/q\\\\\"q\"")]
    [InlineData("/a/b\\c", "\"/a/b\\\\\\\\c\"")]
    [InlineData("/a/100%", "\"/a/100%%\"")]
    public void Exec_quoting_follows_desktop_entry_spec(string path, string expected)
        => Assert.Equal(expected, AutoStartContent.QuoteExec(path));

    [Fact]
    public void Plist_roundtrip_and_escaping()
    {
        const string exe = "/Applications/A & <B>.app/Contents/MacOS/IpMonitor";
        var a = new LaunchAgentAutoStart(_dir, () => exe);
        Assert.False(a.IsEnabled());
        Assert.True(a.Set(true));
        Assert.True(a.IsEnabled());
        var file = Assert.Single(Directory.GetFiles(_dir));
        Assert.EndsWith(".plist", file);
        var doc = XDocument.Parse(File.ReadAllText(file).Replace(
            "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">", ""));
        var dict = doc.Root!.Element("dict")!;
        Assert.Equal(exe, dict.Element("array")!.Element("string")!.Value);
        Assert.Contains(dict.Elements("key"), k => k.Value == "RunAtLoad");
        Assert.NotNull(dict.Element("true"));
        Assert.True(a.Set(false));
        Assert.False(a.IsEnabled());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("/a\nExec=evil")]
    public void Unusable_executable_path_fails(string? exe)
    {
        Assert.False(new DesktopAutoStart(_dir, () => exe).Set(true));
        Assert.False(new LaunchAgentAutoStart(_dir, () => exe).Set(true));
    }

    [Fact]
    public void Unwritable_folder_returns_false()
    {
        Directory.CreateDirectory(_dir);
        var blocker = Path.Combine(_dir, "file");
        File.WriteAllText(blocker, "");
        Assert.False(new DesktopAutoStart(Path.Combine(blocker, "sub"), () => "/x").Set(true));
    }

    [Fact]
    public void Registry_roundtrip_on_a_throwaway_key()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = @"Software\IpMonitorTest-" + Guid.NewGuid().ToString("N");
        try
        {
            var a = new RegistryAutoStart(root + @"\Run", () => @"C:\some folder\IpMonitor.exe");
            Assert.False(a.IsEnabled());
            Assert.True(a.Set(true));
            Assert.True(a.IsEnabled());
            using (var key = Registry.CurrentUser.OpenSubKey(root + @"\Run"))
                Assert.Equal("\"C:\\some folder\\IpMonitor.exe\"", key!.GetValue("IpMonitorWidget"));
            Assert.True(a.Set(false));
            Assert.False(a.IsEnabled());
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }
}

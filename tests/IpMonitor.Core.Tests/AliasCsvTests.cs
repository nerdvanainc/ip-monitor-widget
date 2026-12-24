using System.Text;
using IpMonitor.Core.Storage;
using static IpMonitor.Core.Tests.TestData;

namespace IpMonitor.Core.Tests;

public class AliasCsvTests
{
    private static readonly string M1 = Mac(1).ToString(), M2 = Mac(2).ToString(), M3 = Mac(3).ToString();

    private static AliasCsvFile? Parse(string text) => AliasCsv.Parse(Encoding.UTF8.GetBytes(text));
    private static Dictionary<string, string> Map(params (string, string)[] items) => items.ToDictionary(i => i.Item1, i => i.Item2);

    [Fact]
    public void Export_is_quoted_utf8_with_bom_and_reads_back()
    {
        var bytes = AliasCsv.Export(Map((M2, "a, \"b\""), (M1, "시험 보드")), Map((M1, "pi"), (M3, "root"), (Mac(4).ToString(), "")));
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal($"mac,alias,ssh_user\r\n{M1},시험 보드,pi\r\n{M2},\"a, \"\"b\"\"\",\r\n{M3},,root\r\n",
            Encoding.UTF8.GetString(bytes[3..]));
        var file = AliasCsv.Parse(bytes)!;
        Assert.Equal(0, file.Skipped);
        Assert.Equal([new AliasEntry(M1, "시험 보드", "pi"), new AliasEntry(M2, "a, \"b\"", ""), new AliasEntry(M3, "", "root")], file.Entries);
    }

    [Theory]
    [InlineData("mac,alias,ssh_user\r\n02:00:00:00:00:01,x,pi\r\n")]
    [InlineData("\uFEFFmac,alias,ssh_user\n02-00-00-00-00-01,x,pi")]
    [InlineData("MAC;Alias;SSH_User\r\n02:00:00:00:00:01;x;pi\r\n;;\r\n\r\n")]
    [InlineData("\"mac\",\"alias\",\"ssh_user\",,\r\n02:00:00:00:00:01,x,pi,,\r\n,,,,\r\n")]
    public void Files_saved_by_excel_are_accepted(string text)
    {
        var file = Parse(text)!;
        Assert.Equal([new AliasEntry(M1, "x", "pi")], file.Entries);
        Assert.Equal(0, file.Skipped);
    }

    [Fact]
    public void The_user_column_may_be_missing()
        => Assert.Equal([new AliasEntry(M1, "a;b", "")], Parse($"mac,alias\r\n{M1},a;b\r\n")!.Entries);

    [Fact]
    public void Bad_lines_are_skipped_and_counted()
    {
        var file = Parse($"mac,alias,ssh_user\nnonsense,x,\nff:ff:ff:ff:ff:ff,x,\n{M1},x,-bad\n{M2},first,\n{M2},last,\n{M3},,\n")!;
        Assert.Equal([new AliasEntry(M2, "last", "")], file.Entries);
        Assert.Equal(4, file.Skipped);
    }

    [Theory]
    [InlineData("")]
    [InlineData("name,value\n")]
    [InlineData("mac,alias,password\n")]
    [InlineData("mac\n")]
    [InlineData("mac,alias\n02:00:00:00:00:01,\"open")]
    public void Other_formats_fail(string text) => Assert.Null(Parse(text));

    [Fact]
    public void Files_over_one_megabyte_fail()
        => Assert.Null(Parse("mac,alias\n" + new string('\n', 1024 * 1024)));

    [Fact]
    public void Text_that_is_not_utf8_fails_unless_a_fallback_is_given()
    {
        byte[] bytes = [.. Encoding.ASCII.GetBytes($"mac,alias\n{M1},caf"), 0xE9, (byte)'\n'];
        Assert.Null(AliasCsv.Parse(bytes));
        Assert.Equal("café", AliasCsv.Parse(bytes, Encoding.Latin1)!.Entries.Single().Alias);
    }

    [Theory]
    [InlineData(false, "old", "root", 0)]
    [InlineData(true, "new", "pi", 1)]
    public void Merge_adds_and_changes_only_when_asked(bool overwrite, string alias, string user, int changed)
    {
        var aliases = Map((M1, "old"), (M3, "keep"));
        var users = Map((M1, "root"), (M2, ""));
        var result = AliasCsv.Merge(aliases, users,
            [new AliasEntry(M1, "new", "pi"), new AliasEntry(M2, "added", "me"), new AliasEntry(M3, "keep", "")], overwrite);
        Assert.Equal((1, changed, 1), (result.Added, result.Changed, result.Conflicts));
        Assert.Equal(Map((M1, alias), (M2, "added"), (M3, "keep")), result.Aliases);
        Assert.Equal(Map((M1, user), (M2, "me")), result.SshUsers);
        Assert.Equal("old", aliases[M1]); // 원본은 건드리지 않는다
        Assert.Equal("", users[M2]);
    }

    [Fact]
    public void Merge_never_erases_with_blank_values()
    {
        var result = AliasCsv.Merge(Map((M1, "a")), Map((M1, "pi")), [new AliasEntry(M1, "", "")], true);
        Assert.Equal((0, 0, 0), (result.Added, result.Changed, result.Conflicts));
        Assert.Equal("a", result.Aliases[M1]);
        Assert.Equal("pi", result.SshUsers[M1]);
    }
}

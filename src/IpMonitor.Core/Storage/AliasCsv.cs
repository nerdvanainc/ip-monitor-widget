using System.Text;
using IpMonitor.Core.Launching;
using IpMonitor.Core.Text;
using IpMonitor.Core.Vendors;

namespace IpMonitor.Core.Storage;

/// <summary>가져온 한 줄. 빈 문자열은 값이 없다는 뜻이다.</summary>
public sealed record AliasEntry(string Mac, string Alias, string SshUser);

public sealed record AliasCsvFile(IReadOnlyList<AliasEntry> Entries, int Skipped);

/// <summary>합친 결과. 개수는 장치 수이며 Conflicts는 이미 있는 값과 다른 장치 수다.</summary>
public sealed record AliasMergeResult(Dictionary<string, string> Aliases, Dictionary<string, string> SshUsers,
    int Added, int Changed, int Conflicts);

/// <summary>별명과 SSH 사용자 이름을 엑셀에서 고칠 수 있는 CSV로 주고받는다.</summary>
public static class AliasCsv
{
    public const int MaxBytes = 1024 * 1024;

    public static byte[] Export(IReadOnlyDictionary<string, string> aliases, IReadOnlyDictionary<string, string> sshUsers)
    {
        var text = new StringBuilder("mac,alias,ssh_user\r\n");
        foreach (var mac in aliases.Keys.Union(sshUsers.Keys).Order(StringComparer.Ordinal))
        {
            var alias = aliases.GetValueOrDefault(mac, "");
            var user = sshUsers.GetValueOrDefault(mac, "");
            if (alias.Length == 0 && user.Length == 0) continue;
            text.Append(mac).Append(',').Append(Quote(alias)).Append(',').Append(Quote(user)).Append("\r\n");
        }
        // BOM이 없으면 엑셀이 한글을 깨뜨린다
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    private static string Quote(string value)
        => value.AsSpan().IndexOfAny(",;\"\r\n") < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";

    /// <summary>너무 크거나 형식이 다르면 null.</summary>
    /// <param name="fallback">UTF-8이 아닐 때 읽을 인코딩. 없으면 글자를 깨뜨려 읽느니 실패한다.</param>
    public static AliasCsvFile? Parse(byte[] data, Encoding? fallback = null)
    {
        if (data.Length > MaxBytes) return null;
        string text;
        try { text = new UTF8Encoding(false, true).GetString(data); }
        catch (DecoderFallbackException)
        {
            if (fallback is null) return null;
            text = fallback.GetString(data);
        }
        text = text.TrimStart('\uFEFF');

        // 지역 설정에 따라 엑셀이 세미콜론으로 저장한다
        var header = text.AsSpan();
        if (header.IndexOfAny('\r', '\n') is var end and >= 0) header = header[..end];
        var separator = header.Contains(';') && !header.Contains(',') ? ';' : ',';

        try
        {
            using var rows = CsvReader.Read(new StringReader(text), separator).GetEnumerator();
            if (!rows.MoveNext() || !IsHeader(rows.Current)) return null;

            var entries = new Dictionary<string, AliasEntry>();
            var skipped = 0;
            while (rows.MoveNext())
            {
                var row = rows.Current;
                if (row.All(string.IsNullOrWhiteSpace)) continue;
                var alias = AliasText.Normalize(row.ElementAtOrDefault(1));
                var user = row.ElementAtOrDefault(2)?.Trim() ?? "";
                if (!MacAddress.TryParse(row[0], out var mac) || !mac.IsUnicastDevice
                    || (user.Length > 0 && !TerminalCommand.IsValidUserName(user)))
                {
                    skipped++;
                    continue;
                }
                if (alias.Length == 0 && user.Length == 0) continue;
                var key = mac.ToString();
                if (entries.ContainsKey(key)) skipped++; // 같은 장치는 마지막 줄을 쓴다
                entries[key] = new AliasEntry(key, alias, user);
            }
            return new AliasCsvFile(entries.Values.ToArray(), skipped);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private static bool IsHeader(List<string> row)
    {
        bool Is(int i, string name) => (row.ElementAtOrDefault(i)?.Trim() ?? "").Equals(name, StringComparison.OrdinalIgnoreCase);
        return Is(0, "mac") && Is(1, "alias") && (Is(2, "ssh_user") || Is(2, ""));
    }

    /// <summary>원본은 그대로 두고 합친 새 목록을 만든다. 가져온 빈 값은 아무것도 지우지 않는다.</summary>
    /// <param name="overwrite">다른 값이 이미 있으면 바꾼다.</param>
    public static AliasMergeResult Merge(IReadOnlyDictionary<string, string> aliases,
        IReadOnlyDictionary<string, string> sshUsers, IEnumerable<AliasEntry> entries, bool overwrite)
    {
        var newAliases = new Dictionary<string, string>(aliases);
        var newUsers = new Dictionary<string, string>(sshUsers);
        int added = 0, changed = 0, conflicts = 0;
        foreach (var entry in entries)
        {
            bool filled = false, replaced = false, differs = false;
            Apply(newAliases, entry.Mac, entry.Alias);
            Apply(newUsers, entry.Mac, entry.SshUser);
            if (differs) conflicts++;
            if (replaced) changed++;
            else if (filled) added++;

            void Apply(Dictionary<string, string> map, string mac, string value)
            {
                if (value.Length == 0) return;
                var old = map.GetValueOrDefault(mac, "");
                if (old == value) return;
                if (old.Length > 0)
                {
                    differs = true;
                    if (!overwrite) return;
                    replaced = true;
                }
                else filled = true;
                map[mac] = value;
            }
        }
        return new AliasMergeResult(newAliases, newUsers, added, changed, conflicts);
    }
}

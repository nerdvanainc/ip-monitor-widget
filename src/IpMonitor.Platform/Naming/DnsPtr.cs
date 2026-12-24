using System.Buffers.Binary;
using System.Net;
using System.Text;

namespace IpMonitor.Platform.Naming;

/// <summary>주소로 이름을 묻는 DNS 메시지. 공유기의 DNS와 mDNS가 같은 형식을 쓴다.</summary>
internal static class DnsPtr
{
    private const ushort TypePtr = 12;

    private static string ReverseName(IPAddress address)
        => string.Join('.', address.GetAddressBytes().Reverse()) + ".in-addr.arpa";

    /// <param name="unicastReply">mDNS에서 답을 물은 쪽에만 보내 달라는 표시.</param>
    public static byte[] BuildQuery(ushort id, IPAddress address, bool unicastReply)
    {
        // 일반 DNS에는 재귀 요청(RD)이 필요하고 mDNS는 이 비트를 무시한다
        var message = new List<byte> { (byte)(id >> 8), (byte)id, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var label in ReverseName(address).Split('.'))
        {
            message.Add((byte)label.Length);
            message.AddRange(Encoding.ASCII.GetBytes(label));
        }
        message.AddRange([0, 0, (byte)TypePtr, (byte)(unicastReply ? 0x80 : 0), 1]);
        return [.. message];
    }

    /// <summary>물은 주소에 대한 PTR 답만 받는다. 형식이 틀리면 null.</summary>
    public static string? ParseReply(ReadOnlySpan<byte> m, ushort id, IPAddress address)
    {
        if (m.Length < 12 || BinaryPrimitives.ReadUInt16BigEndian(m) != id || (m[2] & 0x80) == 0) return null;
        int questions = BinaryPrimitives.ReadUInt16BigEndian(m[4..]), answers = BinaryPrimitives.ReadUInt16BigEndian(m[6..]);
        var offset = 12;
        for (var i = 0; i < questions; i++)
        {
            if (ReadName(m, ref offset) is null) return null;
            offset += 4;
        }
        for (var i = 0; i < answers; i++)
        {
            if (ReadName(m, ref offset) is not { } owner || offset + 10 > m.Length) return null;
            var type = BinaryPrimitives.ReadUInt16BigEndian(m[offset..]);
            int length = BinaryPrimitives.ReadUInt16BigEndian(m[(offset + 8)..]);
            offset += 10;
            if (offset + length > m.Length) return null;
            var data = offset;
            if (type == TypePtr && string.Equals(owner, ReverseName(address), StringComparison.OrdinalIgnoreCase))
                return ReadName(m, ref data);
            offset += length;
        }
        return null;
    }

    private static string? ReadName(ReadOnlySpan<byte> m, ref int offset)
    {
        var name = new StringBuilder();
        var at = offset;
        var jumped = false;
        // 포인터가 서로 물리면 끝나지 않으므로 횟수를 막는다
        for (var steps = 0; steps < 128; steps++)
        {
            if (at >= m.Length) return null;
            int length = m[at];
            if (length >= 0xC0)
            {
                if (at + 1 >= m.Length) return null;
                if (!jumped) offset = at + 2;
                jumped = true;
                at = ((length & 0x3F) << 8) | m[at + 1];
                continue;
            }
            if (length > 63) return null;
            at++;
            if (length == 0)
            {
                if (!jumped) offset = at;
                return name.ToString();
            }
            if (at + length > m.Length) return null;
            if (name.Length > 0) name.Append('.');
            name.Append(Encoding.UTF8.GetString(m.Slice(at, length)));
            at += length;
        }
        return null;
    }
}

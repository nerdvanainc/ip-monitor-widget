using System.Buffers.Binary;
using System.Text;

namespace IpMonitor.Platform.Naming;

/// <summary>NetBIOS 노드 상태 조회(NBSTAT). Windows PC, 프린터, NAS가 답한다.</summary>
internal static class NetBios
{
    private const int CountOffset = 56, EntrySize = 18, NameSize = 15;

    public static byte[] BuildQuery(ushort id)
    {
        // 이름 "*"을 NetBIOS 방식으로 적으면 CK 뒤에 A가 30개다
        return [(byte)(id >> 8), (byte)id, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0,
            32, (byte)'C', (byte)'K', .. Enumerable.Repeat((byte)'A', 30), 0, 0, 0x21, 0, 1];
    }

    public static string? ParseReply(ReadOnlySpan<byte> m, ushort id)
    {
        if (m.Length <= CountOffset || BinaryPrimitives.ReadUInt16BigEndian(m) != id || (m[2] & 0x80) == 0) return null;
        for (var i = 0; i < m[CountOffset]; i++)
        {
            var at = CountOffset + 1 + i * EntrySize;
            if (at + EntrySize > m.Length) return null;
            // 접미사 0이고 그룹 표시가 없는 것이 컴퓨터 이름이다. 작업 그룹 이름도 접미사가 0이다
            if (m[at + NameSize] != 0 || (m[at + NameSize + 1] & 0x80) != 0) continue;
            var raw = m.Slice(at, NameSize);
            // 영문이 아닌 이름은 상대 PC의 코드 페이지를 알 수 없어 깨지므로 쓰지 않는다
            return raw.ContainsAnyExceptInRange((byte)0x20, (byte)0x7E) ? null : Encoding.ASCII.GetString(raw).TrimEnd();
        }
        return null;
    }
}

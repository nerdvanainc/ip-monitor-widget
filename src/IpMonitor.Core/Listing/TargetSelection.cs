namespace IpMonitor.Core.Listing;

/// <summary>실제로 훑을 어댑터를 고른다.</summary>
public static class TargetSelection
{
    public static IReadOnlyList<ScanTarget> Apply(IReadOnlyList<ScanTarget> all, IReadOnlyDictionary<string, bool> choices,
        ScanRanges? ranges = null)
    {
        var selected = all.Where(t => choices.TryGetValue(t.InterfaceId, out var on) ? on : !t.IsVirtual).ToList();
        // 유선과 Wi-Fi가 같은 대역이면 두 번 훑지 않는다. 게이트웨이가 있는 쪽이 실제 통신 경로일 가능성이 높다
        return selected
            .Select(t => ranges is null ? t : t with { Ranges = ranges }) // 훑는 폭이 달라지므로 묶기 전에 넣는다
            .Where(t => ranges is null || Subnet.Hosts(t, out _).Count > 0) // 범위에 닿지 않는 어댑터는 뺀다
            .GroupBy(Subnet.SweptRange)
            .Select(g => g.FirstOrDefault(t => t.HasGateway) ?? g.First())
            .ToList();
    }
}

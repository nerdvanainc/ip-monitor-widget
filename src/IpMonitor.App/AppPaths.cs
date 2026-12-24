namespace IpMonitor.App;

/// <summary>사용자 데이터 폴더와 그 안의 파일 위치.</summary>
public static class AppPaths
{
    private const string Folder = "IpMonitorWidget";

    /// <summary>실기 확인 때 진짜 사용자 데이터를 건드리지 않도록 폴더를 바꿀 수 있게 한다.</summary>
    public const string OverrideVariable = "IPMONITOR_DATA_DIR";

    public static string DataDirectory => Resolve(
        Environment.GetEnvironmentVariable(OverrideVariable),
        // Linux는 폴더가 아직 없으면 빈 문자열을 돌려주므로 확인을 끈다
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify));

    internal static string Resolve(string? overridden, string appData)
        => string.IsNullOrWhiteSpace(overridden) ? Path.Combine(appData, Folder) : overridden;

    public static string HistoryFile(string directory) => Path.Combine(directory, "history.csv");
    public static string DataFile(string directory) => Path.Combine(directory, "data.json");
    public static string VendorFile(string directory) => Path.Combine(directory, "vendors.txt.gz");
    public static string CrashLogFile(string directory) => Path.Combine(directory, "crash.log");
}

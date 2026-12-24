using System.Globalization;
using IpMonitor.Core.Vendors;

// 콘솔 출력은 코드 페이지에 상관없이 읽히도록 영문으로 쓴다
if (args.Length is not (4 or 5))
{
    Console.Error.WriteLine("Usage: BuildVendors <oui.csv> <mam.csv> <oui36.csv> <output.txt.gz> [yyyy-MM-dd]");
    return 1;
}

var date = args.Length == 5
    ? DateOnly.ParseExact(args[4], "yyyy-MM-dd", CultureInfo.InvariantCulture)
    : DateOnly.FromDateTime(DateTime.Now);

VendorDatabase database;
using (var mal = new StreamReader(args[0]))
using (var mam = new StreamReader(args[1]))
using (var mas = new StreamReader(args[2]))
    database = VendorDatabase.FromIeeeCsv(mal, mam, mas, date);

using (var output = File.Create(args[3]))
    database.Save(output);

Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
    $"MA-L={database.CountOf(24)} MA-M={database.CountOf(28)} MA-S={database.CountOf(36)} total={database.Count} date={date:yyyy-MM-dd} bytes={new FileInfo(args[3]).Length}"));
return 0;

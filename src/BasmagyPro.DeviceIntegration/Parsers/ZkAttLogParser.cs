using System.Globalization;
using BasmagyPro.DeviceIntegration.Models;

namespace BasmagyPro.DeviceIntegration.Parsers;

public class ZkAttLogParser
{
    /// <summary>
    /// قراءة ملف attlog.dat القياسي لأجهزة ZKTeco (مفصول بـ Tab)
    /// مثال: 7	2026-12-01 12:21:27	1	255	1	0
    /// </summary>
    public (List<ZkPunchRecord> Records, int InvalidLines) ParseContent(string content)
    {
        var records = new List<ZkPunchRecord>();
        int invalid = 0;

        var lines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line)) continue;

            var parts = line.Split('\t', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
            {
                invalid++;
                continue;
            }

            if (!int.TryParse(parts[0].Trim(), out int userId))
            {
                invalid++;
                continue;
            }

            if (!DateTime.TryParseExact(
                    parts[1].Trim(),
                    new[] { "yyyy-MM-dd HH:mm:ss", "yyyy/MM/dd HH:mm:ss" },
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out DateTime timestamp))
            {
                invalid++;
                continue;
            }

            int verifyMode = parts.Length > 2 && int.TryParse(parts[2], out int vm) ? vm : 1;
            int punchState = parts.Length > 3 && int.TryParse(parts[3], out int ps) ? ps : 255;
            int workCode = parts.Length > 4 && int.TryParse(parts[4], out int wc) ? wc : 0;

            records.Add(new ZkPunchRecord(userId, timestamp, verifyMode, punchState, workCode));
        }

        return (records, invalid);
    }

    public async Task<(List<ZkPunchRecord> Records, int InvalidLines)> ParseFileAsync(string filePath)
    {
        var content = await File.ReadAllTextAsync(filePath);
        return ParseContent(content);
    }
}

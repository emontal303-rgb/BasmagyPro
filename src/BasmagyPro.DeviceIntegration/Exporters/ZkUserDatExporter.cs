using System.Text;
using BasmagyPro.DeviceIntegration.Models;

namespace BasmagyPro.DeviceIntegration.Exporters;

/// <summary>
/// قراءة وتوليد ملف user.dat الثنائي القياسي لأجهزة ZKTeco (حجم السجل 72 بايت)
/// </summary>
public class ZkUserDatExporter
{
    public const int RecordSize = 72;

    public byte[] BuildUserDatBytes(IEnumerable<ZkUserRecord> users)
    {
        using var ms = new MemoryStream();
        foreach (var user in users)
        {
            var record = new byte[RecordSize];

            // 0..1: UID (ushort Little-Endian) - مطابق لتنسيق الجهاز (30000 + كود الموظف)
            ushort uid = user.DeviceUserId is > 0 and < 30000
                ? (ushort)(30000 + user.DeviceUserId)
                : (ushort)user.DeviceUserId;
            BitConverter.GetBytes(uid).CopyTo(record, 0);

            // 2: Privilege (0 = User, 14 = Admin)
            record[2] = user.Privilege;

            // 3..10: Password (8 bytes ASCII)
            WriteAscii(record, 3, 8, user.Password);

            // 11..34: Name (24 bytes ASCII)
            WriteAscii(record, 11, 24, SanitizeAsciiName(user.Name));

            // 35..38: Card Number (uint32)
            BitConverter.GetBytes(user.CardNumber).CopyTo(record, 35);

            // 39: Group (0 = default)
            record[39] = 0;

            // 48..56: User ID string (9 bytes ASCII)
            WriteAscii(record, 48, 9, user.DeviceUserId.ToString());

            ms.Write(record, 0, RecordSize);
        }

        return ms.ToArray();
    }

    public static bool IsUserDatFormat(byte[] data)
    {
        if (data.Length == 0 || data.Length % RecordSize != 0)
            return false;

        // ملف attlog.dat النصي يحتوي على Tab وتاريخ بصيغة نصية
        int checkLen = Math.Min(data.Length, 128);
        var sample = Encoding.ASCII.GetString(data, 0, checkLen);
        if (sample.Contains('\t') && (sample.Contains('\n') || sample.Contains('\r')))
            return false;

        return true;
    }

    public List<ZkUserRecord> ParseUserDatBytes(byte[] data)
    {
        if (!IsUserDatFormat(data))
            throw new InvalidDataException("الملف المحدد ليس بصيغة user.dat الثنائية الصحيحة.");

        var users = new List<ZkUserRecord>();
        int count = data.Length / RecordSize;

        for (int i = 0; i < count; i++)
        {
            int offset = i * RecordSize;
            ushort uid = BitConverter.ToUInt16(data, offset);
            byte privilege = data[offset + 2];
            string password = ReadAscii(data, offset + 3, 8);
            string name = ReadAscii(data, offset + 11, 24);
            uint card = BitConverter.ToUInt32(data, offset + 35);
            string userIdStr = ReadAscii(data, offset + 48, 9);

            int parsedId = int.TryParse(userIdStr, out int idVal) ? idVal : uid;
            users.Add(new ZkUserRecord(parsedId, name, privilege, password, card));
        }

        return users;
    }

    public async Task ExportToFileAsync(string filePath, IEnumerable<ZkUserRecord> users)
    {
        var bytes = BuildUserDatBytes(users);
        await File.WriteAllBytesAsync(filePath, bytes);
    }

    public async Task<List<ZkUserRecord>> ImportFromFileAsync(string filePath)
    {
        var bytes = await File.ReadAllBytesAsync(filePath);
        return ParseUserDatBytes(bytes);
    }

    private static void WriteAscii(byte[] buffer, int offset, int maxLength, string value)
    {
        if (string.IsNullOrEmpty(value)) return;
        var bytes = Encoding.ASCII.GetBytes(value);
        int len = Math.Min(bytes.Length, maxLength);
        Array.Copy(bytes, 0, buffer, offset, len);
    }

    private static string ReadAscii(byte[] buffer, int offset, int maxLength)
    {
        var raw = Encoding.ASCII.GetString(buffer, offset, maxLength);
        int nullIdx = raw.IndexOf('\0');
        if (nullIdx >= 0)
            raw = raw[..nullIdx];
        return raw.Trim();
    }

    private static string SanitizeAsciiName(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name)
        {
            if (c >= 32 && c <= 126) sb.Append(c);
        }
        return sb.ToString().Trim();
    }
}

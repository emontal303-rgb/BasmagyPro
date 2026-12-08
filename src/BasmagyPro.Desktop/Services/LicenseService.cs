using System.IO;
using System.Management;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace BasmagyPro.Desktop.Services;

public enum LicenseState
{
    TrialActive,
    TrialExpired,
    LicensedPerpetual,
    LicensedAnnual,
    LicenseExpired
}

public class LicenseStatusInfo
{
    public LicenseState State { get; set; }
    public bool IsAppAllowed => State is LicenseState.TrialActive or LicenseState.LicensedPerpetual or LicenseState.LicensedAnnual;
    public string HardwareId { get; set; } = string.Empty;
    public int DaysRemaining { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public string SummaryText { get; set; } = string.Empty;
}

public class LicensePayload
{
    public string HardwareId { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty; // PERP or YEAR
    public DateOnly ExpiryDate { get; set; }
}

internal class StoredLicenseData
{
    public DateTime FirstRunUtc { get; set; }
    public DateTime LastSeenUtc { get; set; }
    public string? LicenseKey { get; set; }
}

public class LicenseService
{
    public const int TrialDays = 7;

    // المفتاح العام للتحقق فقط (لا يمكن استخدامه لتوليد مفاتيح)
    private const string PublicKeyBase64 =
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAENoCzUpk/Rze9VvPC4wxBzY2Au2jvATG3JgbbJWqji9jEe0YbDhtxTIli6w7RUEvur07JqDtv1zz9M0vVvLKkvg==";

    private const string RegistryMirrorSubKey = @"SOFTWARE\BasmagyPro";
    private const string RegistryMirrorValueName = "AppState";

    private static string LicenseFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "BasmagyPro",
        "license.dat");

    private static string? _cachedHardwareId;

    public static string GetHardwareId()
    {
        if (!string.IsNullOrEmpty(_cachedHardwareId))
            return _cachedHardwareId;

        // الاعتماد على مكونات العتاد الفيزيائي الثابتة حتى لا يتغير الكود بعد فرمتة الويندوز
        string biosUuid = CleanHardwareValue(QueryWmiProperty("Win32_ComputerSystemProduct", "UUID"));
        string boardSerial = CleanHardwareValue(QueryWmiProperty("Win32_BaseBoard", "SerialNumber"));
        string cpuId = CleanHardwareValue(QueryWmiProperty("Win32_Processor", "ProcessorId"));

        string raw;
        if (!string.IsNullOrEmpty(biosUuid) || !string.IsNullOrEmpty(boardSerial) || !string.IsNullOrEmpty(cpuId))
        {
            raw = $"{biosUuid}|{boardSerial}|{cpuId}|{Environment.ProcessorCount}|BasmagyPro-HW";
        }
        else
        {
            // احتياطي نادر فقط إذا لم يُرجع العتاد أي معرّف (مثلاً بعض البيئات الافتراضية المقيدة)
            string machineGuid = string.Empty;
            try
            {
                using var hklm64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                using var subKey = hklm64.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
                machineGuid = subKey?.GetValue("MachineGuid")?.ToString() ?? "";
            }
            catch { }
            raw = $"{machineGuid}|{Environment.ProcessorCount}|BasmagyPro-HW";
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        string hex = Convert.ToHexString(hash);
        _cachedHardwareId = $"BP-{hex[..4]}-{hex[4..8]}-{hex[8..12]}";
        return _cachedHardwareId;
    }

    private static string QueryWmiProperty(string wmiClass, string propertyName)
    {
        try
        {
            var options = new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(2), ReturnImmediately = true };
            using var searcher = new ManagementObjectSearcher(
                new ManagementScope("root\\CIMV2"),
                new ObjectQuery($"SELECT {propertyName} FROM {wmiClass}"),
                options);
            using var collection = searcher.Get();
            foreach (ManagementBaseObject obj in collection)
            {
                using (obj)
                {
                    var val = obj[propertyName]?.ToString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(val))
                        return val;
                }
            }
        }
        catch { }
        return string.Empty;
    }

    private static string CleanHardwareValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        string v = value.Trim();
        if (v.Equals("None", StringComparison.OrdinalIgnoreCase) ||
            v.Equals("Default string", StringComparison.OrdinalIgnoreCase) ||
            v.StartsWith("To be filled", StringComparison.OrdinalIgnoreCase) ||
            v.Equals("00000000-0000-0000-0000-000000000000", StringComparison.OrdinalIgnoreCase) ||
            v.Equals("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF", StringComparison.OrdinalIgnoreCase))
            return string.Empty;
        return v.ToUpperInvariant();
    }

    public LicenseStatusInfo GetLicenseStatus()
    {
        string hwid = GetHardwareId();
        var data = LoadOrInitializeData();
        var now = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(data.LicenseKey) &&
            VerifyLicenseKey(data.LicenseKey, hwid, out var payload, out _) &&
            payload != null)
        {
            if (payload.Type == "PERP")
            {
                return new LicenseStatusInfo
                {
                    State = LicenseState.LicensedPerpetual,
                    HardwareId = hwid,
                    DaysRemaining = int.MaxValue,
                    SummaryText = "مفعّل (ترخيص دائم مرتبط بهذا الجهاز)"
                };
            }

            // الحماية ضد إرجاع ساعة النظام للترخيص السنوي أيضاً
            if (now < data.LastSeenUtc.AddHours(-2))
            {
                return new LicenseStatusInfo
                {
                    State = LicenseState.LicenseExpired,
                    HardwareId = hwid,
                    DaysRemaining = 0,
                    ExpiryDate = payload.ExpiryDate,
                    SummaryText = "تعذر التحقق من صلاحية الترخيص السنوي (تم رصد إرجاع في تاريخ النظام)"
                };
            }

            if (now > data.LastSeenUtc)
            {
                data.LastSeenUtc = now;
                SaveData(data);
            }

            var today = DateOnly.FromDateTime(now);
            if (today > payload.ExpiryDate)
            {
                return new LicenseStatusInfo
                {
                    State = LicenseState.LicenseExpired,
                    HardwareId = hwid,
                    DaysRemaining = 0,
                    ExpiryDate = payload.ExpiryDate,
                    SummaryText = $"انتهى الترخيص السنوي بتاريخ {payload.ExpiryDate:yyyy-MM-dd}"
                };
            }

            int left = payload.ExpiryDate.DayNumber - today.DayNumber;
            return new LicenseStatusInfo
            {
                State = LicenseState.LicensedAnnual,
                HardwareId = hwid,
                DaysRemaining = left,
                ExpiryDate = payload.ExpiryDate,
                SummaryText = $"مفعّل (ترخيص سنوي — متبقي {left} يوم، ينتهي {payload.ExpiryDate:yyyy-MM-dd})"
            };
        }

        // التحقق من الفترة التجريبية (7 أيام) + الحماية ضد إرجاع ساعة الجهاز
        if (now < data.LastSeenUtc.AddHours(-2))
        {
            return new LicenseStatusInfo
            {
                State = LicenseState.TrialExpired,
                HardwareId = hwid,
                DaysRemaining = 0,
                SummaryText = "انتهت الفترة التجريبية (تم رصد تغيير في تاريخ النظام)"
            };
        }

        if (now > data.LastSeenUtc)
        {
            data.LastSeenUtc = now;
            SaveData(data);
        }

        double elapsedDays = (now - data.FirstRunUtc).TotalDays;
        int remaining = Math.Max(0, (int)Math.Ceiling(TrialDays - elapsedDays));

        if (elapsedDays >= TrialDays || remaining <= 0)
        {
            return new LicenseStatusInfo
            {
                State = LicenseState.TrialExpired,
                HardwareId = hwid,
                DaysRemaining = 0,
                SummaryText = "انتهت الفترة التجريبية (7 أيام) — التفعيل مطلوب"
            };
        }

        return new LicenseStatusInfo
        {
            State = LicenseState.TrialActive,
            HardwareId = hwid,
            DaysRemaining = remaining,
            SummaryText = $"فترة تجريبية نشطة — متبقي {remaining} يوم من أصل {TrialDays} أيام"
        };
    }

    public bool TryActivate(string rawKey, out string message)
    {
        string hwid = GetHardwareId();
        if (!VerifyLicenseKey(rawKey, hwid, out var payload, out var error) || payload == null)
        {
            message = error;
            return false;
        }

        if (payload.Type == "YEAR" && DateOnly.FromDateTime(DateTime.UtcNow) > payload.ExpiryDate)
        {
            message = $"هذا المفتاح منتهي الصلاحية منذ {payload.ExpiryDate:yyyy-MM-dd}.";
            return false;
        }

        var data = LoadOrInitializeData();
        data.LicenseKey = rawKey.Trim();
        if (DateTime.UtcNow > data.LastSeenUtc)
            data.LastSeenUtc = DateTime.UtcNow;
        SaveData(data);

        message = payload.Type == "PERP"
            ? "تم تفعيل البرنامج بالترخيص الدائم بنجاح!"
            : $"تم تفعيل البرنامج بالترخيص السنوي بنجاح حتى {payload.ExpiryDate:yyyy-MM-dd}!";
        return true;
    }

    public static bool VerifyLicenseKey(string rawKey, string expectedHardwareId, out LicensePayload? payload, out string error)
    {
        payload = null;
        error = "مفتاح الترخيص غير صالح.";

        if (string.IsNullOrWhiteSpace(rawKey))
        {
            error = "يرجى إدخال مفتاح الترخيص.";
            return false;
        }

        string trimmed = rawKey.Trim();
        if (!trimmed.StartsWith("BSMP-", StringComparison.OrdinalIgnoreCase))
        {
            error = "صيغة مفتاح الترخيص غير صحيحة (يجب أن يبدأ بـ BSMP-).";
            return false;
        }

        var body = trimmed[5..];
        var parts = body.Split('.');
        if (parts.Length != 2)
        {
            error = "مفتاح الترخيص غير مكتمل.";
            return false;
        }

        try
        {
            byte[] payloadBytes = Base64UrlDecode(parts[0]);
            byte[] sigBytes = Base64UrlDecode(parts[1]);

            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PublicKeyBase64), out _);

            bool validSig = ecdsa.VerifyData(
                payloadBytes,
                sigBytes,
                HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

            if (!validSig)
            {
                error = "التوقيع الرقمي لمفتاح الترخيص غير صحيح.";
                return false;
            }

            string payloadText = Encoding.UTF8.GetString(payloadBytes);
            var fields = payloadText.Split('|');
            if (fields.Length != 3)
            {
                error = "بيانات الترخيص غير صالحة.";
                return false;
            }

            string keyHwid = fields[0].Trim().ToUpperInvariant();
            string type = fields[1].Trim().ToUpperInvariant();
            string expStr = fields[2].Trim();

            if (!string.Equals(keyHwid, expectedHardwareId.Trim().ToUpperInvariant(), StringComparison.Ordinal))
            {
                error = "هذا المفتاح مخصص لجهاز آخر ولا يعمل على هذا الجهاز.";
                return false;
            }

            if (type is not ("PERP" or "YEAR"))
            {
                error = "نوع الترخيص غير مدعوم.";
                return false;
            }

            if (!DateOnly.TryParseExact(expStr, "yyyyMMdd", out var expiry))
            {
                error = "تاريخ صلاحية الترخيص غير صالح.";
                return false;
            }

            payload = new LicensePayload
            {
                HardwareId = keyHwid,
                Type = type,
                ExpiryDate = expiry
            };
            error = string.Empty;
            return true;
        }
        catch
        {
            error = "تعذر قراءة مفتاح الترخيص. تأكد من نسخه كاملاً دون نقص.";
            return false;
        }
    }

    private static byte[] Base64UrlDecode(string input)
    {
        string s = input.Replace('-', '+').Replace('_', '/');
        switch (s.Length % 4)
        {
            case 2: s += "=="; break;
            case 3: s += "="; break;
        }
        return Convert.FromBase64String(s);
    }

    private static byte[] GetStorageKey()
    {
        return SHA256.HashData(Encoding.UTF8.GetBytes($"{GetHardwareId()}|BasmagyPro-LocalStore-v1"));
    }

    private static StoredLicenseData? DecryptBlob(byte[]? blob)
    {
        if (blob == null || blob.Length <= 28)
            return null;
        try
        {
            byte[] iv = blob[..12];
            byte[] tag = blob[12..28];
            byte[] cipher = blob[28..];
            byte[] plain = new byte[cipher.Length];
            using var aes = new AesGcm(GetStorageKey(), 16);
            aes.Decrypt(iv, cipher, tag, plain);
            var parsed = JsonSerializer.Deserialize<StoredLicenseData>(Encoding.UTF8.GetString(plain));
            return parsed != null && parsed.FirstRunUtc != default ? parsed : null;
        }
        catch
        {
            return null;
        }
    }

    private static byte[] EncryptData(StoredLicenseData data)
    {
        string json = JsonSerializer.Serialize(data);
        byte[] plain = Encoding.UTF8.GetBytes(json);
        byte[] iv = RandomNumberGenerator.GetBytes(12);
        byte[] tag = new byte[16];
        byte[] cipher = new byte[plain.Length];
        using var aes = new AesGcm(GetStorageKey(), 16);
        aes.Encrypt(iv, plain, cipher, tag);

        byte[] blob = new byte[12 + 16 + cipher.Length];
        Buffer.BlockCopy(iv, 0, blob, 0, 12);
        Buffer.BlockCopy(tag, 0, blob, 12, 16);
        Buffer.BlockCopy(cipher, 0, blob, 28, cipher.Length);
        return blob;
    }

    private static StoredLicenseData? TryLoadFromFile()
    {
        try
        {
            if (File.Exists(LicenseFilePath))
                return DecryptBlob(File.ReadAllBytes(LicenseFilePath));
        }
        catch { }
        return null;
    }

    private static StoredLicenseData? TryLoadFromRegistry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryMirrorSubKey);
            if (key?.GetValue(RegistryMirrorValueName) is byte[] bytes)
                return DecryptBlob(bytes);
        }
        catch { }
        return null;
    }

    private static StoredLicenseData LoadOrInitializeData()
    {
        var fileData = TryLoadFromFile();
        var regData = TryLoadFromRegistry();

        if (fileData != null && regData != null)
        {
            // دمج النسختين بأخذ أقدم تاريخ تشغيل وأحدث تاريخ مشاهدة لمنع التلاعب
            var merged = new StoredLicenseData
            {
                FirstRunUtc = fileData.FirstRunUtc <= regData.FirstRunUtc ? fileData.FirstRunUtc : regData.FirstRunUtc,
                LastSeenUtc = fileData.LastSeenUtc >= regData.LastSeenUtc ? fileData.LastSeenUtc : regData.LastSeenUtc,
                LicenseKey = !string.IsNullOrWhiteSpace(fileData.LicenseKey) ? fileData.LicenseKey : regData.LicenseKey
            };
            return merged;
        }

        if (fileData != null)
        {
            SaveData(fileData); // مزامنة النسخة الاحتياطية في الريجستري
            return fileData;
        }

        if (regData != null)
        {
            SaveData(regData); // استعادة ملف الترخيص المحذوف أو التالف من الريجستري
            return regData;
        }

        var fresh = new StoredLicenseData
        {
            FirstRunUtc = DateTime.UtcNow,
            LastSeenUtc = DateTime.UtcNow
        };
        SaveData(fresh);
        return fresh;
    }

    private static void SaveData(StoredLicenseData data)
    {
        try
        {
            byte[] blob = EncryptData(data);

            var dir = Path.GetDirectoryName(LicenseFilePath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllBytes(LicenseFilePath, blob);

            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RegistryMirrorSubKey);
                key?.SetValue(RegistryMirrorValueName, blob, RegistryValueKind.Binary);
            }
            catch { }
        }
        catch { }
    }
}

# حالة تطوير المشروع — Basmagy Pro

## ما تم إنجازه
- [x] **المرحلة 1:** إنشاء Solution وفق Clean Architecture (`Domain`, `DeviceIntegration`, `Application`, `Infrastructure`, `Desktop`, `UnitTests`) مع واجهة WPF عربية RTL وخط Cairo.
- [x] **المرحلة 2:** كيانات الموظفين والأقسام والورديات والسياسات في SQLite عبر Entity Framework Core.
- [x] **المرحلة 3:** وحدة `ZkAttLogParser` لقراءة `attlog.dat` (6 أعمدة مفصولة بـ Tab مع حالة `255`) ووحدة `ZkUserDatExporter` لتوليد وقراءة `user.dat` (72 بايت/سجل).
- [x] **المرحلة 4:** محرك الحضور (`AttendanceEngine`) بدعم تجاوز منتصف الليل (Smart Shift Day) + محرك الرواتب (`PayrollEngine`) بدعم الأسبوعي/الشهري وبالدقيقة/بالساعة.
- [x] **المرحلة 5:** خدمات تصدير Excel (`ClosedXML`) و PDF (`QuestPDF`).
- [x] **المرحلة 6:** خدمة النسخ الاحتياطي والاستعادة الآمنة (`SqliteBackupService`)، اختبارات الوحدة (`xUnit`)، وسكربت التثبيت (`Inno Setup`).

## خطوات مطلوبة عند التشغيل على Windows
1. تحميل خط `Cairo-Regular.ttf` و `Cairo-Bold.ttf` من Google Fonts ووضعهما في `src/BasmagyPro.Desktop/Resources/Fonts/`.
2. تشغيل `dotnet test` للتحقق من جميع اختبارات الوحدة.
3. اختبار رفع ملف `user.dat` المولّد على جهاز البصمة الحقيقي عبر `Upload User Data`.

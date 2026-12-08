# Basmagy Pro — نظام إدارة البصمة والحضور والانصراف والرواتب لأجهزة ZKTeco

برنامج سطح مكتب احترافي يعمل على نظام **Windows** باللغة العربية بالكامل (**RTL**) وبخط **Cairo**، مصمم كبديل عملي وسلس لبرنامج ZKTeco مع دعم كامل للعمل **أوفلاين عبر الفلاشة (USB)**.

## المزايا الرئيسية
- **استيراد `attlog.dat` من الفلاشة:** قراءة الحركات مع منع التكرار تلقائياً، ودعم الورديات التي تتجاوز منتصف الليل عبر الحد الفاصل الذكي (`06:00 صباحاً` افتراضياً).
- **تصدير `user.dat` إلى الفلاشة:** توليد ملف المستخدمين بالصيغة الثنائية القياسية (`72 Byte` لكل موظف) لرفعه على جهاز البصمة (`Upload User Data`).
- **محرك الحضور والرواتب المخصص:**
  - دعم الراتب **الأسبوعي** أو **الشهري**.
  - الحساب بنظام الراتب الثابت (مع خصومات وإضافي) أو وفق **ساعات/دقائق العمل الفعلية**.
  - تخصيص فترة السماح، ساعات العمل المطلوبة، خصم التأخير (بالدقيقة أو بالشرائح)، والعمل الإضافي.
- **تقارير Excel و PDF:** تصدير كشوف الحضور والرواتب باللغة العربية.
- **تخزين محلي ونسخ احتياطي آمن:** قاعدة بيانات SQLite في `%LOCALAPPDATA%\BasmagyPro\Database\BasmagyPro.db` مع نسخ احتياطي واستعادة عبر SQLite Online Backup API.

## متطلبات التشغيل والبناء
1. تثبيت **.NET 10 SDK** (أو .NET 8/9 مع تعديل `TargetFramework` في ملفات `.csproj`).
2. وضع ملفات خط **Cairo** (`Cairo-Regular.ttf`, `Cairo-Bold.ttf`) داخل:
   `src/BasmagyPro.Desktop/Resources/Fonts/`
3. فتح موجه الأوامر داخل مجلد المشروع وتشغيل:
```powershell
dotnet restore
dotnet test
dotnet run --project src/BasmagyPro.Desktop/BasmagyPro.Desktop.csproj
```

## إنشاء ملف التثبيت (`Setup.exe`)
1. نفّذ أمر النشر المستقل:
```powershell
dotnet publish src/BasmagyPro.Desktop/BasmagyPro.Desktop.csproj -c Release -r win-x64 --self-contained true -o publish/win-x64
```
2. افتح ملف `installer/BasmagyPro.iss` ببرنامج **Inno Setup** واضغط **Compile** لتوليد `BasmagyPro_Setup.exe`.

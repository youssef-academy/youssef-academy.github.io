# أكاديمية يوسف — الـ API

مشروع ASP.NET Core Web API (.NET 10) + قاعدة بيانات SQLite. مفيش أي حاجة محتاجة تتسطّب غير .NET 10 SDK.

## تشغيله على ويندوز

افتح PowerShell أو cmd جوّه فولدر المشروع، ونفّذ الأوامر دي بالترتيب:

```
dotnet restore
dotnet build
dotnet run --project backend/YoussefAcademy.Api
```

بعد `dotnet restore` المفروض تشوف رسالة زي: `Restored .../YoussefAcademy.Api.csproj`.
بعد `dotnet build` المفروض تشوف: `Build succeeded` وفي آخرها `0 Error(s)`.
بعد `dotnet run` هتلاقي: `Now listening on: http://localhost:5080`.

افتح المتصفح على: `http://localhost:5080/api/health`
المفروض يرجع لك: `{"ok":true,"at":"..."}`

## التستات

في تيرمنال تاني، من نفس الفولدر:

```
dotnet test
```

المفروض تشوف في الآخر: `Passed! - Failed: 0, Passed: 21, Skipped: 0`.

## أول تشغيل

أول مرة تشغّل، البرنامج بيعمل ملف `academy.db` جنب الـ API وبيحطّ فيه:

- حساب مدرّس: **+201000000000** / الباسورد: **Teacher#2026**
- كورسين تجريبيين

**مهم:** الباسورد ده مجرد باسورد مؤقت للتجربة. غيّره قبل أي استخدام حقيقي.

## الأسرار (Secrets)

التوكنات مفاتيح التوقيع مش موجودة في الكود. في التطوير البرنامج بيستخدم قيم مؤقتة، لكن في الإنتاج لازم تحددها في `appsettings.Production.json` أو كمتغيرات بيئة:

```
Security__TokenSecret=...
Security__VideoSecret=...
WhatsApp__Token=...
WhatsApp__PhoneNumberId=...
WhatsApp__TemplateName=academy_login_code
```

من غيرها في الإنتاج البرنامج بيرفض يشتغل (ده مقصود).

## المسارات اللي موجودة دلوقتي

| المسار | إيه ده |
|---|---|
| `POST /api/auth/register` | تسجيل: اسم، فون، محافظة، جامعة، كلية، باسورد |
| `POST /api/auth/login/password` | دخول برقم الفون والباسورد |
| `POST /api/auth/otp/request` | يطلب كود ٦ أرقام (واتساب أو وضع التطوير) |
| `POST /api/auth/otp/verify` | يتأكد من الكود |
| `GET /api/auth/me` | بيانات الحساب الحالي |
| `GET/POST/PUT/DELETE /api/students` | الطلاب (للمدرّس بس) |
| `GET/POST/PUT/DELETE /api/courses` | الكورسات |
| `POST/PUT/DELETE /api/courses/{id}/lessons` | الدروس |
| `GET/POST/DELETE /api/exams` | الامتحانات |
| `POST /api/exams/{id}/questions` | أسئلة الامتحان |
| `POST /api/exams/grade` | تصحيح تسليم |
| `GET /api/video/{lessonId}/token` | رابط تشغيل موقّع صالح ٥ دقايق |

## لسه مش موجود

- أكواد الشحن (١٦ رقم) — لسه.
- ربط الواجهة (React) بالـ API — الواجهة دلوقتي على بيانات محلية.
- تسجيل عمليات التدقيق (audit log) وخطة OWASP الكاملة.

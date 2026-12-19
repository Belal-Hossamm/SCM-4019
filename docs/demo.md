# دليل المناقشة

ابدأ من README وشغّل Local test. افتح بعدها الخدمتين يدوي، وشغّل الـ console client قبل أول POST. في evidence/pipeline.log دور على أول WS created وخد الـ transactionId الحقيقي واربطه بالـ GET والـ PUT والـ DELETE.

## اشرح الرحلة

عندنا معدات بتتأجر بالأيام. كل قطعة بتستهلك credit في اليوم. فصلنا الـ Microservices عشان RentalBook يبقى مسؤول عن تفاصيل الإيجار، وLedger يبقى المكان الوحيد اللي يقرر الرصيد يسمح ولا لأ. الـ REST وSOAP وWebSocket موجودين في Rentals. الـ gRPC موجود في Credits والـ client بيتولد من Contracts/credits.proto.

1. اسأل SOAP عن 4019-R1. بيروح لـ B عن طريق GetAvailability ويرجع 4039.
2. ابعت POST بكمية 3 ويومين. JWT بيتراجع قبل التنفيذ. A بيحسب 6 ويبعث ReserveCredits. B بيتحقق تاني ويحجز تحت lock ويرجع 4033. ساعتها A بيسجل العملية ويبعت created لنفس الـ resource.
3. جرّب GET. مفيش إشعار لأن مفيش تغيير. عدّل كـ Administrator لأربع أيام. الفرق 12 ناقص 6، فالرصيد 4027. خمسة أيام بتترفض والرصيد ثابت.
4. خفّض لقطعتين ويوم واحد. الفرق سالب 10، فالرصيد يوصل 4037. جرّب DELETE كـ User هتاخد 403. الـ Administrator يرجّع آخر creditين بس. تكرار الإلغاء بيرجع 409.

## تدريبات التغيير

في كل تجربة اقفل الخدمتين الأول. افتح assignment-config.json واعمل نسخة مؤقتة عشان تحافظ على الأصل.

```powershell
New-Item -ItemType Directory -Force .local | Out-Null
Copy-Item assignment-config.json .local/practice.json
$env:RULES_FILE="$PWD/.local/practice.json"
```

بعد كل تعديل في .local/practice.json شغّل أوامر التشغيل اليدوي من README، وبعدها شغّل الاختبار ده واقفل الخدمتين.

```powershell
dotnet Lab/bin/Debug/net10.0/Lab.dll exercise
Stop-Process -Id $rentals.Id,$credits.Id
```

- غيّر maxDays من 4 لـ 3. Rules.Valid بتقرأ القيمة عند التشغيل. 4 هترجع 400 و3 هتنجح والرصيد 4036. رجّع 4 وأعد التشغيل والاختبار. 5 هتترفض و4 هتنجح والرصيد 4035.
- غيّر resources ثم 4019-R1 لـ 4100 وخلي initialCapacity مطابقة. الـ Ledger بيبدأ من resources. SOAP هيرجع 4100 وبعد 4 أيام لقطعة واحدة 4096. رجّع الاتنين لـ 4039.
- امسح متغير التجربة بالأمر اللي تحت وشغّل الخدمتين. في مثال POST في README بدّل quantity من 3 لـ 5 وسيب rentalDays بقيمة 2. نفّذ Read-Equipment قبل التعديل وبعده. المتوقع 4039 ثم 4029. نفّذ DELETE ورجّع الكمية لـ 3. جرّب POST تاني وهتشوف 4033. اقفل الخدمتين قبل الاختبار الكامل.

```powershell
Remove-Item Env:RULES_FILE
```

للتأكد من الوضع الرسمي بعد التمرين

```powershell
git diff -- assignment-config.json
./scripts/key.ps1
dotnet Lab/bin/Debug/net10.0/Lab.dll local
```

## أسئلة متوقعة

**إيه الفرق بين 401 و403؟** الأول مفيش JWT صالح، والتاني الشخص معروف بس دوره ميسمحش. بنراجع signature وexpiry وissuer وaudience حتى قبل WebSocket upgrade.

**إزاي تمنع overspending؟** في B القراءة والتحقق والحجز بيتموا تحت نفس lock. اختبرنا 12 طلب كل واحد محتاج 3000 من 4049. طلب واحد بس نجح. في A بنرتب التعديلات بـ SemaphoreSlim.

**لو الرد ضاع بعد الحجز؟** A بيرجع 503. مع أول طلب rentals بعد كده بيسأل B بالـ operation ID. لو فيه إيصال بيثبت النتيجة، ولو مفيش بيقفل الرقم عشان الطلب المتأخر ميتنفذش. لو العملية اتأكدت بس الـ process وقع الذاكرة ممكن تضيع. في المعمل بنعمل reset للاتنين.

**ليه gRPC وSOAP؟** gRPC عقد typed بين الخدمتين على HTTP/2. SOAP بيدي XML بعقد WSDL للقراءة على HTTP/1.1. الاتنين بيوصلوا لنفس الرصيد.

**إزاي تثبت إن النشر اشتغل؟** Docker بيحط كل خدمة في image مستقلة. الـ pipeline بيراجع Git SHA ويعمل restore وbuild وtest قبل الصور. kind بيحمّل الصور محلي وKubernetes بيشغل replica واحدة لكل خدمة. ورّي أسماء الـ pods قبل وبعد restart في اللوج، وبعدها PASS kubernetes. الـ Secret بيتعمل وقت التشغيل. لو الاختبار فشل الـ pipeline بيقف.

**إيه اللي لازم تعمله بنفسك؟** افهم كل مسار، وضّح المساعدة اللي استخدمتها، ونفذ التعديل اللي الدكتور يطلبه واختباره قدامه.

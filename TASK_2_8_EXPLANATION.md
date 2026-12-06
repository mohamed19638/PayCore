# شرح Task 2.8 — Correlation ID وGlobal Exception Handling

الملف ده يشرح الإضافات اللي عملناها في Task 2.8، وليه بنحتاجها، وإيه اللي بيحصل للـrequest من لحظة ما يدخل الـAPI لحد ما يرجع الـresponse.

## الفكرة ببساطة

لما request يفشل، محتاجين نعرف نربط الـresponse اللي شافه العميل بالـlog اللي عندنا، من غير ما نعرض له تفاصيل داخلية زي SQL أو stack trace.

علشان كده أضفنا حاجتين:

1. `CorrelationIdMiddleware`: يختار ID للـrequest، ويرجعه في response header، ويحطه في logging scope.
2. `GlobalExceptionHandler`: يمسك الـexceptions غير المتوقعة ويرجع response آمن بصيغة `ProblemDetails`.

## يعني إيه Correlation ID؟

هو identifier خاص بالـrequest. تخيل إنه رقم متابعة لطلب معين. لو حصلت مشكلة، العميل يقدر يبعتهولنا، وإحنا ندور بنفس الرقم في logs ونوصل للحدث المرتبط بالطلب.

الـheader اسمه:

```http
X-Correlation-ID: checkout-42
```

الـAPI يقبل القيمة اللي جاية من العميل لو كانت:

- من 1 إلى 128 character.
- حروف إنجليزية أو أرقام أو واحدة من العلامات دي: `.`, `_`, `-`.

أمثلة مقبولة: `checkout-42`، `abc_123`، `request.v1`.

أمثلة مرفوضة: `bad id` لأن فيها space، و`bad/value` لأن فيها `/`.

لو الـheader مش موجود أو قيمته غير صالحة، الـAPI يولّد ID جديد باستخدام `Guid.CreateVersion7()`.

## إيه اللي بيحصل للـrequest؟

```text
العميل يرسل request
        ↓
CorrelationIdMiddleware يختار Correlation ID
        ↓
يحطه في response header وفي logging scope
        ↓
باقي الـAPI يعالج الـrequest
        ↓
لو حصل Exception غير متوقع، GlobalExceptionHandler يمسكه
        ↓
يرجع 500 ProblemDetails آمن وفيه Correlation ID
```

الـmiddleware بيتنفذ في بداية الـrequest، علشان الـID يكون معروف لباقي الـpipeline. و`UseExceptionHandler()` متسجل قبله في الـpipeline عشان يقدر يمسك exceptions اللي تحصل في المراحل اللي بعده.

## `CorrelationIdMiddleware`

الملف: `src/PayCore.Api/Middleware/CorrelationIdMiddleware.cs`

الـclass بياخد حاجتين في الـconstructor:

- `RequestDelegate next`: المرحلة التالية في الـHTTP pipeline.
- `ILogger<CorrelationIdMiddleware>`: عشان يفتح logging scope خاص بالـrequest.

داخل `InvokeAsync`:

1. يقرأ `X-Correlation-ID` من request headers.
2. يتأكد إن القيمة مطابقة للقواعد والطول المسموح.
3. يحتفظ بالقيمة المقبولة أو يولّد قيمة جديدة.
4. يكتب القيمة في response header بنفس الاسم.
5. يفتح logging scope فيه `CorrelationId`، وبعدها يمرر الطلب للمرحلة التالية بـ`_next(context)`.

الـlogging scope بيخلي أي logs تتكتب أثناء معالجة الطلب مرتبطة بنفس الـID، فالبحث في logs يبقى أسهل.

## `GlobalExceptionHandler`

الملف: `src/PayCore.Api/Middleware/GlobalExceptionHandler.cs`

الـclass بيطبق `IExceptionHandler`، وASP.NET Core يستدعي `TryHandleAsync` لو exception طلعت من جزء لاحق في الـpipeline.

الـhandler بيعمل الآتي:

1. يقرأ الـCorrelation ID من request header.
2. يسجل الـexception في الـserver logs مع الـCorrelation ID.
3. يضبط status code إلى `500`.
4. يرجع `application/problem+json` برسالة عامة.
5. يضيف الـCorrelation ID إلى response لو موجود.

مثال مبسط للـresponse:

```http
HTTP/1.1 500 Internal Server Error
Content-Type: application/problem+json
X-Correlation-ID: checkout-42
```

```json
{
  "type": "about:blank",
  "title": "An unexpected error occurred.",
  "status": 500,
  "correlationId": "checkout-42"
}
```

لو حصل مثلًا exception فيها تفاصيل اتصال قاعدة البيانات، التفاصيل دي تتسجل داخليًا في الـlogs، لكن الـresponse لا يحتوي على رسالة الـexception أو stack trace. العميل يستخدم `correlationId` لما يبلغ عن المشكلة، وإحنا نستخدمه للبحث في logs.

## توصيلهم بالـAPI

في `Program.cs` سجلنا الـhandler في dependency injection:

```csharp
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
```

وبعد بناء التطبيق أضفنا middleware للـexceptions والـcorrelation ID:

```csharp
app.UseExceptionHandler();
app.UseMiddleware<CorrelationIdMiddleware>();
```

ترتيبهم مهم: `UseExceptionHandler()` يلف المراحل اللي بعده ويتعامل مع exception لو حصلت، و`CorrelationIdMiddleware` يجهز الـID قبل تنفيذ الـendpoints.

## الاختبارات

الملف: `tests/PayCore.Api.Tests/DiagnosticsMiddlewareTests.cs`

الاختبارات بتتأكد إن:

- الـID الصالح اللي أرسله العميل بيرجع كما هو في response header.
- الـID غير الصالح بيتبدل بـID جديد.
- exception غير متوقعة ترجع `500 application/problem+json`.
- الـresponse يحتوي على `correlationId` ولا يحتوي على نص exception أو stack details.

## الملفات التي اتغيرت

- `src/PayCore.Api/Middleware/CorrelationIdMiddleware.cs`
- `src/PayCore.Api/Middleware/GlobalExceptionHandler.cs`
- `src/PayCore.Api/Program.cs`
- `tests/PayCore.Api.Tests/PayCore.Api.Tests.csproj`
- `tests/PayCore.Api.Tests/DiagnosticsMiddlewareTests.cs`

## الخلاصة

`CorrelationIdMiddleware` بيدي كل request رقم متابعة واضح، و`GlobalExceptionHandler` يحوّل exceptions غير المتوقعة إلى `500 ProblemDetails` آمن. الـID يربط اللي حصل داخل الـAPI بالـlogs، بينما العميل لا يرى تفاصيل التنفيذ الداخلية.

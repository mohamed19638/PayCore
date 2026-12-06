# شرح Database Indexes في PayCore

الملف ده يشرح معنى الـdatabase index، وليه بنضيف indexes في EF Core configuration، وإزاي الـindexes الموجودة في جداول Payments وIdempotency وPayment Attempts بتخدم استعلامات المشروع.

## الفكرة: الـIndex زي فهرس الكتاب

لو عندك كتاب كبير وعايز توصل لموضوع في آخره، من غير فهرس ممكن تضطر تقلّب صفحة صفحة. قاعدة البيانات ممكن تعمل حاجة شبيهة لما تدور على row من غير index: تفحص عدد كبير من rows لحد ما تلاقي المطلوب.

الـindex هو بنية إضافية تحتفظ بقيم أعمدة معينة مرتبة أو منظمة بطريقة تساعد قاعدة البيانات توصل للـrows بسرعة. هو مش بديل للجدول، والـdata الأصلية تفضل في الجدول.

المكسب: استعلامات معينة تبقى أسرع.

التكلفة: الـindex يحتاج مساحة، وقاعدة البيانات لازم تحدّثه لما نضيف أو نغيّر أو نمسح rows. علشان كده ما بنضيفش index لكل column تلقائيًا من غير سبب.

## `HasIndex` بيعمل إيه؟

في EF Core بنكتب مثلًا:

```csharp
builder.HasIndex(payment => payment.MerchantId);
```

ده معناه: “أضف index على العمود `MerchantId` في database schema”.

الـconfiguration بتوصف شكل الـschema. الـindex الفعلي في PostgreSQL بيتعمل لما نطبّق migration على الداتابيز.

ولو كتبنا:

```csharp
builder.HasIndex(record => new
{
    record.MerchantId,
    record.OperationScope,
    record.KeyHash
}).IsUnique();
```

فده معناه إن الـindex يشمل الأعمدة الثلاثة بالترتيب، ومع `IsUnique()` قاعدة البيانات ترفض أي صف جديد يكرر نفس مجموعة القيم.

## Primary Key index

كل جدول عنده primary key، مثل `Payment.Id` أو `PaymentAttempt.Id`. قاعدة البيانات تنشئ له index تلقائيًا علشان:

- تمنع تكرار الـID.
- توصل للصف بسرعة لما نبحث باستخدام الـID.

غالبًا مش محتاجين نضيف `HasIndex` منفصل على الـprimary key؛ `HasKey(...)` هو اللي يحدد المفتاح، والـdatabase تنشئ البنية المناسبة له.

## Index جدول Payments

في `PaymentConfiguration` عندنا:

```csharp
builder.HasIndex(payment => new
{
    payment.MerchantId,
    payment.CreatedAtUtc,
    payment.Id
});
```

ده composite index، يعني index واحد مرتب حسب أكتر من column. الترتيب هنا مقصود:

1. `MerchantId`
2. `CreatedAtUtc`
3. `Id`

الـAPI بيعرض Payments الخاصة بـMerchant واحد، بترتيب زمني، وبـcursor يعتمد على الوقت والـID. الـindex ده يساعد قاعدة البيانات إنها:

- تبدأ بالصفوف الخاصة بالـMerchant المطلوب.
- ترتبها حسب `CreatedAtUtc` و`Id`.
- تكمل من مكان الـcursor بدل ما تمسح كل النتائج السابقة.

مثال مبسط للاستعلام اللي بيساعده:

```sql
SELECT *
FROM payments
WHERE "MerchantId" = @merchantId
ORDER BY "CreatedAtUtc" DESC, "Id" DESC
LIMIT @pageSize;
```

**ترتيب أعمدة composite index مهم.** وجود `MerchantId` في أول الـindex مفيد للاستعلامات اللي تبدأ بتصفية Merchant. لكنه مش index عام مثالي لكل استعلام يتجاهل `MerchantId` ويبحث بالوقت فقط.

## Unique indexes في Idempotency

في `IdempotencyRecordConfiguration` عندنا unique index على:

```text
(MerchantId, OperationScope, KeyHash)
```

ده يفرض قاعدة العمل التالية على مستوى database:

> نفس الـMerchant ما ينفعش يكون عنده نفس idempotency key لنفس نوع العملية أكتر من مرة.

وجود `OperationScope` يسمح إن نفس key hash تكون مستقلة بين أنواع عمليات مختلفة، مثل `CreatePayment` و`CreateRefund`.

ليه نخلي قاعدة البيانات تفرض uniqueness؟ لأن طلبين ممكن يوصلوا في نفس اللحظة. فحص Application وحده ممكن يخلي الاتنين يشوفوا إن المفتاح مش موجود قبل ما أي واحد فيهم يحفظه. الـunique index يحسم التنافس: واحد ينجح والتاني ياخد duplicate-key، والـRepository يتعامل مع النتيجة.

## Indexes جدول Payment Attempts

في `PaymentAttemptConfiguration` عندنا 3 indexes أساسية:

### 1. Unique `ExternalReference`

```text
ExternalReference (unique)
```

كل `ExternalReference` لازم تشير إلى Payment Attempt واحدة فقط. ده يمنع تكرار نفس المرجع اللي بنتواصل به مع Gateway simulator.

### 2. Unique `PaymentId`

```text
PaymentId (unique)
```

في التصميم الحالي كل Payment لها PaymentAttempt واحدة. الـunique index يفرض ده على database حتى لو حصل insert متزامن أو bug في Application.

### 3. Composite index للـrecovery والـworker

```text
(Status, LeaseExpiresAtUtc, RetryCount)
```

الـworker أو reconciliation job هيحتاج يلاقي محاولات حسب حالتها، وهل انتهى الـlease، وعدد المحاولات. ترتيب الأعمدة يخدم البحث اللي يبدأ عادةً بـ`Status` ثم يفحص وقت انتهاء الـlease وعدد المحاولات.

## Index على Foreign Key

الـforeign key يضمن إن القيمة تشير إلى صف موجود، لكنه لا يعني دائمًا إن البحث عن الصفوف التابعة سريع تلقائيًا.

EF Core غالبًا يضيف index على foreign key غير المغطى بindex آخر. في `PaymentAttempt` يوجد unique index على `PaymentId`، لذلك ده يغطي البحث بهذا العمود أيضًا. وظهر في migration index على `MerchantId` لمساعدة عمليات الربط والبحث المرتبطة بالـMerchant.

## هل فيه حاجة اسمها `UnIndex`؟

في شغلنا اليومي غالبًا مش هنكتب method اسمها `UnIndex`. لو قررنا حذف index، بنغيّر EF configuration وننشئ migration تحذف الـindex من database. حذف index ممكن يسرّع الكتابة ويوفر مساحة، لكنه يخلي الاستعلامات اللي كانت تعتمد عليه أبطأ.

وبرضه إضافة `HasIndex` للكود وحدها ما تعدّل database موجودة. لازم migration وبعدها تطبيقها:

```text
EF configuration
   ↓
Migration
   ↓
تطبيق migration على PostgreSQL
   ↓
الـindex يبقى موجودًا فعلًا في database
```

## الملفات اللي تعرف الـindexes الحالية

- `src/PayCore.Infrastructure/Modules/Payments/Acceptance/PaymentConfiguration.cs`
- `src/PayCore.Infrastructure/Modules/Payments/Acceptance/IdempotencyRecordConfiguration.cs`
- `src/PayCore.Infrastructure/Modules/Payments/Execution/PaymentAttemptConfiguration.cs`
- الـmigrations تحت `src/PayCore.Infrastructure/Data/Migrations/`

## ملخص سريع

- الـindex فهرس يساعد قاعدة البيانات تلاقي الصفوف من غير فحص الجدول كله في كل مرة.
- `HasIndex` يصف index في EF Core model.
- `IsUnique()` يخلي database تمنع تكرار مجموعة القيم.
- الـcomposite index يخدم استعلامات بترتيب أعمدته؛ ترتيب الأعمدة مهم.
- كل index له تكلفة مساحة وتحديث أثناء الكتابة.
- الـmigration هي اللي تنشئ index أو تحذفه من database فعلية.

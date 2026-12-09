# Feature 3 — شرح التنفيذ لحد Task 3.4

الملف ده خريطة قراءة للتنفيذ الموجود في Feature 3، من `Task 3.1` إلى `Task 3.4`. الهدف إن كل type يظهر في مكانه في الفلو، وتبقى واضح عارف هو اتضاف ليه وبيعتمد على إيه.

## الصورة الكبيرة

في قبول دفع جديد، التطبيق بيحفظ الـPayment ومحاولة التنفيذ ورسالة الـOutbox مع بعض في database transaction واحدة. `Task 3.5` أضافت repository يحجز رسائل الـOutbox بأمان، و`Task 3.4` جهزت RabbitMQ publisher. لسه الـbackground job اللي يصل بينهم ويرسل الرسائل تلقائيًا؛ دي `Task 3.6`.

```mermaid
flowchart LR
    A[CreatePaymentService موجود واتعدل] --> B[Payment]
    A --> C[PaymentAttempt]
    A --> D[PaymentExecutionRequested payload]
    D --> E[JSON serialization]
    E --> F[OutboxMessage]
    B --> G[IPaymentAcceptanceRepository]
    C --> G
    F --> G
    G --> H[SqlPaymentAcceptanceRepository موجود واتعدل]
    H --> I[(Transaction واحدة في قاعدة البيانات)]

    J[Outbox Repository - Task 3.5] --> F
    J --> K[OutboxPublisherJob - Task 3.6]
    K --> L[IExecutionMessagePublisher]
    L -. implementation .-> M[RabbitMqPublisher]
    M --> N[RabbitMQ payment queue]
```

## ترتيب المراجعة والـdependencies

### 1. `PaymentAttemptStatus` — حالات محاولة التنفيذ

النوع: `enum` في [PaymentAttemptStatus.cs](src/PayCore.Domain/Modules/Payments/Execution/PaymentAttemptStatus.cs).

بيعرّف الحالات اللي ممكن تمر بها محاولة الدفع: `Pending`, `Processing`, `NeedsCheck`, `Succeeded`, و`Failed`. ابدأ به لأنه مفردات الحالة التي يستخدمها `PaymentAttempt`.

Dependencies من PayCore: لا يوجد.

### 2. `PaymentAttempt` — محاولة تنفيذ واحدة

النوع: Domain `class` في [PaymentAttempt.cs](src/PayCore.Domain/Modules/Payments/Execution/PaymentAttempt.cs).

كل Payment مقبول بيكون له Attempt. الكلاس يحتفظ بـ`PaymentId`, `MerchantId`, `ExternalReference`, الحالة، وعدّاد المحاولات والـlease.

- `Create(...)` ينشئ Attempt بحالة `Pending` ومرجع ثابت بالشكل `pay-{PaymentId:N}`.
- `Claim(...)` يحوّل الحالة إلى `Processing`، يزيد `RetryCount`، ويسجل `LeaseToken` ووقت انتهاء الـlease. ويرفض أخذ lease ثانية قبل انتهاء الحالية.
- `MarkNeedsCheck`, `MarkSucceeded`, و`MarkFailed` لا تقبل إنهاء المحاولة إلا لو الـlease token هو نفسه النشط.

Dependencies من PayCore: `PaymentAttemptStatus` فقط. الكلاس مش بيعتمد على EF أو RabbitMQ.

### 3. `PaymentAttemptConfiguration` — خريطة الـAttempt في قاعدة البيانات

النوع: EF Core configuration `class` في [PaymentAttemptConfiguration.cs](src/PayCore.Infrastructure/Modules/Payments/Execution/PaymentAttemptConfiguration.cs).

بيربط `PaymentAttempt` بجدول `payment_attempts`، وبيعرّف العلاقات والـindexes، ومنها uniqueness على `ExternalReference` وعلى `PaymentId`، وindex للبحث حسب الحالة وموعد انتهاء الـlease وعدد المحاولات.

Dependencies: `PaymentAttempt` وEF Core. بعده اتسجل `DbSet<PaymentAttempt>` والـconfiguration داخل [AppDbContext.cs](src/PayCore.Infrastructure/Data/AppDbContext.cs)، واتضافت migration `AddPaymentAttempts`.

### 4. `PaymentExecutionRequested` — بيانات الحدث نفسه

النوع: `record` في [PaymentExecutionRequested.cs](src/PayCore.Domain/Modules/Payments/Outbox/PaymentExecutionRequested.cs).

ده payload صغير يصف التنفيذ المطلوب: `PaymentId`, `MerchantId`, `AttemptId`, `ExternalReference`, المبلغ بالـminor units، العملة، و`PaymentToken`.

هو بيانات الحدث فقط؛ لا يحتوي معلومات تتبع النشر أو الـretry الخاصة بالـOutbox.

Dependencies من PayCore: لا يوجد.

### 5. `OutboxMessage` — سجل الرسالة المحفوظة للإرسال

النوع: Domain `class` في [OutboxMessage.cs](src/PayCore.Domain/Modules/Payments/Outbox/OutboxMessage.cs).

ده الغلاف/السجل اللي بيتحفظ في قاعدة البيانات حول بيانات الحدث. يحتوي `EventType`, `RoutingKey`, `PayloadJson`, وقت الإنشاء، وحقول متابعة النشر: `LockToken`, `LockedUntilUtc`, `PublishedAtUtc`, `AttemptCount`, و`LastError`.

`Create(...)` يتحقق إن event type والـrouting key والـpayload مش فاضيين، وينشئ ID ووقت UTC. لاحظ إن `PayloadJson` هو التمثيل المتسلسل من `PaymentExecutionRequested`؛ الـOutbox لا يعتمد على الـrecord نفسه كـclass.

Dependencies من PayCore: لا يوجد.

### 6. `OutboxMessageConfiguration` — خريطة الـOutbox في قاعدة البيانات

النوع: EF Core configuration `class` في [OutboxMessageConfiguration.cs](src/PayCore.Infrastructure/Modules/Payments/Outbox/OutboxMessageConfiguration.cs).

بيربط الكلاس بجدول `outbox_messages`، ويحدد أطوال الحقول، ويخلي الـpayload نصًا، ويضيف index للرسائل التي لم تُنشر بعد حسب وقت القفل ووقت الإنشاء.

Dependencies: `OutboxMessage` وEF Core. اتسجل `DbSet<OutboxMessage>` والـconfiguration في `AppDbContext`، واتضافت migration `AddOutboxMessages`.

### 7. `CreatePaymentService` — بيركّب المكونات عند قبول طلب جديد

ده **class موجود من قبل واتعدل** في [CreatePaymentService.cs](src/PayCore.Application/Modules/Payments/Acceptance/CreatePaymentService.cs)، مش class جديد اتضاف في Feature 3.

بعد validation وidempotency checks، الخدمة تنشئ `Payment` ثم `IdempotencyRecord` و`PaymentAttempt`. بعدها تنشئ `PaymentExecutionRequested`، تحوله إلى JSON، وتضعه داخل `OutboxMessage` مع:

- `EventType`: `ExecutePayment`
- `RoutingKey`: `payments.execute`

ثم تمرر الأربع سجلات إلى `IPaymentAcceptanceRepository`. لو الطلب Replay، الخدمة ترجع الـPayment الأصلي من غير إنشاء Attempt أو Outbox جديد.

### 8. `SqlPaymentAcceptanceRepository` — يحفظ القبول كله ذريًا

ده **class موجود من قبل واتعدل** في [SqlPaymentAcceptanceRepository.cs](src/PayCore.Infrastructure/Modules/Payments/Acceptance/SqlPaymentAcceptanceRepository.cs).

داخل database transaction واحدة يضيف `Payment` و`IdempotencyRecord` و`PaymentAttempt` و`OutboxMessage`. إذا حصل تعارض على idempotency unique key، يعمل rollback ويرجع نتيجة duplicate، وبعدها خدمة القبول تعيد قراءة السجل وتحسم Replay أو Conflict. كده ما بيتحفظش Attempt أو Outbox لطلب خسر سباق الـidempotency.

## RabbitMQ: من الـcontract للتنفيذ

### 9. `IExecutionMessagePublisher` — عقد النشر في Application

النوع: `interface` في [IExecutionMessagePublisher.cs](src/PayCore.Application/Interfaces/Payments/Execution/IExecutionMessagePublisher.cs).

```csharp
Task PublishAsync(
    string eventType,
    string routingKey,
    string payloadJson,
    Guid messageId,
    CancellationToken ct);
```

ده اللي تحتاجه Application عشان تطلب نشر رسالة. لا يعتمد على `RabbitMq.Client` ولا على Infrastructure؛ عشان يفضل اتجاه الـdependencies من Infrastructure ناحية Application.

### 10. `RabbitMqOptions` — إعدادات الاتصال والـtopology

النوع: Infrastructure `class` في [RabbitMqOptions.cs](src/PayCore.Infrastructure/Messaging/RabbitMqOptions.cs).

يحتوي host وport والـcredentials، أسماء exchange والـqueues والـDLQ، والـmax retries والـretry backoff. الـvalidation يرفض القيم المطلوبة الفارغة، port خارج `1..65535`، وعدد retries أو backoff سالبًا.

Dependencies من PayCore: لا يوجد.

### 11. `RabbitMqTopology` — إنشاء الـexchanges والـqueues

النوع: `static class` في [RabbitMqTopology.cs](src/PayCore.Infrastructure/Messaging/RabbitMqTopology.cs).

يعلن durable direct exchange وdurable DLX، ثم ينشئ durable payment queue وdead-letter queue ويربطهم بالـrouting keys. الـpayment queue عليها `x-dead-letter-exchange` و`x-dead-letter-routing-key`.

Dependencies: `RabbitMqOptions` و`RabbitMQ.Client.IChannel`.

### 12. `RabbitMqPublisher` — تنفيذ النشر الفعلي

النوع: Infrastructure `class` في [RabbitMqPublisher.cs](src/PayCore.Infrastructure/Messaging/RabbitMqPublisher.cs).

ده يطبّق `IExecutionMessagePublisher`. ينشئ connection/channel عند الحاجة، يستدعي `RabbitMqTopology`، ويحوّل الـJSON إلى UTF-8. يضع `eventType` في message type و`messageId` في message ID، ويحدد `ContentType = application/json` و`DeliveryMode = Persistent`.

النشر يستخدم `mandatory: true` وchannel مفعّل عليه publisher confirmations. `SemaphoreSlim` ينسق استخدام channel المشتركة بين طلبات النشر المتزامنة، و`IAsyncDisposable` يقفل channel والاتصال عند انتهاء عمر الـpublisher.

Dependencies: `IExecutionMessagePublisher` كعقد يطبقه، و`RabbitMqOptions` للإعدادات، و`RabbitMqTopology` لتهيئة broker، بالإضافة إلى `RabbitMQ.Client`.

## ملفات الاختبار

- `PaymentAttemptDomainTests`: يتحقق من الحالة الابتدائية والمرجع الثابت، استرجاع lease منتهية، زيادة retry count، ورفض إنهاء أو claim بمحاولة انتهت أو lease قديمة.
- `PaymentAttemptIntegrationTests`: يشغّل migrations على PostgreSQL ويثبت حفظ الـAttempt وعلاقته بالـPayment.
- `CreatePaymentServiceTests`: يتحقق من إنشاء بيانات الحدث والـOutbox، والـreplay والـconflict.
- `PaymentAcceptanceRepositoryTests`: يتحقق من حفظ السجلات الأربعة معًا، ومن أن duplicate insert المتزامن يترك مجموعة واحدة فقط من Payment وIdempotencyRecord وAttempt وOutbox.
- `RabbitMqOptionsTests`: يثبت رفض الإعدادات الناقصة وغير الصالحة.
- `RabbitMqFixture`: يشغّل RabbitMQ عبر Testcontainers ويجهز options بأسماء queue/exchange معزولة.
- `RabbitMqCollection`: يشارك الـfixture في xUnit collection.
- `RabbitMqPublisherTests`: ينشر عبر `RabbitMqPublisher` ثم يقرأ من payment queue ويتحقق من payload وmessage ID وevent type وpersistent delivery mode.

## Task 3.5 — حجز رسائل Outbox ومعالجة نتيجة النشر

### 13. `OutboxBatchItem` — شكل الرسالة التي تم حجزها

النوع: `record` في [OutboxBatchItem.cs](src/PayCore.Application/Interfaces/Payments/Outbox/OutboxBatchItem.cs).

ينقل `Id`, `EventType`, `RoutingKey`, `PayloadJson`, و`LockToken` من Infrastructure إلى المستهلك في Application. الـ`LockToken` يثبت إن العامل الحالي هو صاحب الحجز.

Dependencies من PayCore: لا يوجد.

### 14. `IOutboxRepository` — عقد عمليات الـOutbox

النوع: `interface` في [IOutboxRepository.cs](src/PayCore.Application/Interfaces/Payments/Outbox/IOutboxRepository.cs).

- `ClaimBatchAsync(...)`: يحجز عددًا محدودًا من الرسائل غير المنشورة التي لا تملك lease نشطة.
- `MarkPublishedAsync(...)`: يعلّم الرسالة منشورة لو الـ`LockToken` ما زال يخص العامل.
- `RecordFailureAsync(...)`: يسجل الخطأ، يزيد `AttemptCount`، ويفك الحجز لو الـtoken ما زال مطابقًا.

الـinterface لا يعرف EF Core أو PostgreSQL.

### 15. `SqlOutboxRepository` — تنفيذ الحجز الذري على PostgreSQL

النوع: Infrastructure `class` في [SqlOutboxRepository.cs](src/PayCore.Infrastructure/Modules/Payments/Outbox/SqlOutboxRepository.cs).

`ClaimBatchAsync` ينفذ PostgreSQL statement واحدة تستخدم `FOR UPDATE SKIP LOCKED` لاختيار الصفوف، وتعيّن `LockToken` و`LockedUntilUtc`، ثم ترجع العناصر المحجوزة. كل عامل يتخطى الصفوف التي حجزها عامل آخر، والحجز ينتهي بعد مدة الـlease. الحجز كله statement قصيرة؛ مفيش database transaction تفضل مفتوحة أثناء اتصال RabbitMQ.

`MarkPublishedAsync` و`RecordFailureAsync` يعملان update مشروطًا بـ`Id` والـ`LockToken`. النتيجة `false` معناها إن الرسالة لم تعد مملوكة للعامل بهذا token. الفشل يفك الـlease ويزيد `AttemptCount`، فيسمح بإعادة claim لاحقًا.

Dependencies: `IOutboxRepository` و`OutboxBatchItem` من Application، و`AppDbContext`/PostgreSQL من Infrastructure.

الخطة الأصلية ذكرت SQL Server للاختبارات، لكن الـcheckout يستخدم PostgreSQL وNpgsql في الـprovider والـmigrations والـfixtures؛ لذلك التنفيذ والاختبارات هنا متوافقان مع PostgreSQL الحالي.

### اختبارات Task 3.5

`OutboxRepositoryIntegrationTests` يستخدم PostgreSQL Testcontainer ويتحقق من:

- عاملين متوازيين يحجزان رسائل مختلفة.
- lease منتهية يمكن استرجاعها بـ`LockToken` جديد، والـtoken القديم لا يستطيع تعليمها منشورة.
- تسجيل فشل يفك الحجز ويزيد المحاولات، وبعدها يمكن claim الرسالة مرة أخرى.

## إيه اللي اتعمل وإيه اللي لسه؟

المكتمل: `Task 3.1` إلى `Task 3.5`. الـRelease build نجح بـ0 warnings و0 errors، وكل اختبارات الحل نجحت: 101 اختبار، منها 13 integration test على PostgreSQL وRabbitMQ.

الخطوة التالية هي `Task 3.6`: إضافة `OutboxPublisherJob` كـbackground job يعمل claim قصير من `IOutboxRepository`، ثم ينشر الرسالة خارج transaction باستخدام `IExecutionMessagePublisher`، وبعدها يعلّمها منشورة أو يسجل الفشل.

المشروع ما زال educational sandbox؛ ده لا يمثل ربطًا ببوابة دفع إنتاجية.

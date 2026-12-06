# PayCore Authentication — شرح جاهز لـChatGPT

الملف ده فيه سياق الـAuthentication في PayCore، الـflow، وأهم الكود الفعلي؛ تقدر تبعته لـChatGPT من الموبايل.

## Prompt جاهز تبعته مع الملف

> اشرح لي محتوى الملف ده واحدة واحدة بالمصري البسيط، مع إبقاء المصطلحات التقنية بالإنجليزي زي `API key`, `Authentication`, `Authorization`, `Repository`, `Domain`, `Handler`, و`Claim`. ما تترجمش المصطلح التقني لترجمة عربية غريبة.
>
> ابدأ بخريطة الـrequest من أول ما يوصل للـAPI لحد ما يطلع `200` أو `401`. بعد كده اشرح كل class ودوره، وامشِ في الكود بالترتيب. وضّح الفرق بين `AuthenticateApiKeyService` و`ApiKeyAuthHandler`، وإزاي الـ`MerchantId` بيوصل للـendpoint عن طريق `ClaimTypes.NameIdentifier`.
>
> اشرح كمان `DummySecretHash` وسبب توحيد ردود `401`، من غير ما تدّعي إن ده بيخلي زمن كل request متطابق تمامًا. ما تعدّلش أي ملفات. لو الشرح طويل، قسّمه لأجزاء، واسألني بعد كل جزء إذا كنت عايز أكمل.

## الفكرة في سطرين

- الـ`Domain` هو اللي يقرر هل الـMerchant نشط وهل الـAPI key موجود، غير منتهي، غير ملغي، والـsecret بتاعه صحيح.
- الـ`API` يقرأ الـAPI key من header اسمه `X-Api-Key`. لو نجح التحقق، ينشئ `Claim` فيه `MerchantId`؛ والـendpoint المحمي يستخدم الـClaim. أي فشل يرجع `401` بنفس `ProblemDetails`.

## شكل الـAPI key ومكان تخزينه

الـAPI key اللي بيرجع وقت إنشاء الـMerchant شكله:

```text
pk_sandbox_{KeyId}_{Secret}
```

- `KeyId` هو الجزء المستخدم للبحث في PostgreSQL.
- الـ`Secret` هو السر اللي العميل يرسله مع كل request.
- قاعدة البيانات تحفظ `SecretHash` فقط. الـDomain يقارن الـhash باستخدام `CryptographicOperations.FixedTimeEquals`.
- الـAPI key الكامل يظهر في response التسجيل وقت الإنشاء. ما تحطهش في logs أو تشاركه في محادثة عامة.

## قبل الـAuthentication: إزاي الـMerchant والـAPI key بيتعملوا؟

الـcontroller يستقبل request، لكن الإنشاء الفعلي بيبدأ في `RegisterMerchantService`، وبعدها `Merchant.Register` في الـDomain ينشئ الاثنين. الـRepository دوره حفظ الـMerchant ومعاه الـAPI key الموجود داخل الـaggregate.

```csharp
public sealed record RegisterMerchantCommand(string Name, DateTimeOffset? ExpiresAtUtc = null);

public sealed record RegisterMerchantResult(Guid MerchantId, string RawApiKey);

public sealed class RegisterMerchantService
{
    private readonly IMerchantRepository _merchantRepository;
    private readonly TimeProvider _timeProvider;

    public RegisterMerchantService(IMerchantRepository merchantRepository, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(merchantRepository);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _merchantRepository = merchantRepository;
        _timeProvider = timeProvider;
    }

    public async Task<RegisterMerchantResult> ExecuteAsync(
        RegisterMerchantCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        (Merchant merchant, string rawApiKey) = Merchant.Register(
            command.Name,
            _timeProvider.GetUtcNow(),
            command.ExpiresAtUtc);

        await _merchantRepository.AddAsync(merchant, cancellationToken);

        return new RegisterMerchantResult(merchant.Id, rawApiKey);
    }
}
```

الـHTTP request والresponse DTOs:

```csharp
public sealed record RegisterSandboxMerchantRequest
{
    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string Name { get; init; } = string.Empty;

    public DateTimeOffset? ExpiresAtUtc { get; init; }
}

public sealed record RegisterSandboxMerchantResponse(Guid MerchantId, string RawApiKey);
```

الـcontroller متاح في Development فقط، وبيحوّل نتيجة الـApplication إلى `201 Created`:

```csharp
[HttpPost]
public async Task<ActionResult<RegisterSandboxMerchantResponse>> RegisterAsync(
    [FromBody] RegisterSandboxMerchantRequest? request,
    CancellationToken cancellationToken)
{
    if (!_environment.IsDevelopment())
    {
        return NotFound();
    }

    if (request is null || !TryValidateModel(request))
    {
        return ValidationProblem(ModelState);
    }

    try
    {
        RegisterMerchantResult result = await _registerMerchantService.ExecuteAsync(
            new RegisterMerchantCommand(request.Name, request.ExpiresAtUtc),
            cancellationToken);

        RegisterSandboxMerchantResponse response = new(result.MerchantId, result.RawApiKey);
        return Created($"/internal/sandbox/merchants/{result.MerchantId}", response);
    }
    catch (ArgumentException exception)
    {
        ModelState.AddModelError(exception.ParamName ?? nameof(request.Name), exception.Message);
        return ValidationProblem(ModelState);
    }
}
```

المصادر الكاملة: `src/PayCore.Application/Modules/MerchantAccess/RegisterMerchantService.cs`، و`src/PayCore.Api/Modules/MerchantAccess/SandboxMerchantsController.cs`، و`src/PayCore.Api/Modules/MerchantAccess/RegisterSandboxMerchantDtos.cs`.

## الـflow وقت تشغيل request محمي

1. العميل يرسل `GET /v1/merchants/me` ومعاه `X-Api-Key`.
2. `ApiKeyAuthHandler` يقرأ الـheader ويتأكد إنه موجود مرة واحدة.
3. `AuthenticateApiKeyService` يفحص صيغة الـAPI key، ويبحث عن الـMerchant باستخدام `KeyId`.
4. `Merchant.Authenticate` يتحقق من حالة الـMerchant والـAPI key والـsecret.
5. عند النجاح، الـHandler يبني `ClaimsPrincipal` ويحط `MerchantId` في `ClaimTypes.NameIdentifier`.
6. الـauthorization middleware يسمح للـendpoint المحمي بالتنفيذ، فيرجع `200` ومعاه `MerchantId`.
7. عند أي فشل، الـHandler لا ينشئ هوية؛ والـauthorization middleware يرفض الطلب بـ`401 ProblemDetails` موحّد.

## 1. كلاس `Merchant` في الـDomain

الجزء المتعلق بإنشاء الـMerchant والتحقق من الـAPI key:

```csharp
public static (Merchant Merchant, string RawApiKey) Register(
    string name,
    DateTimeOffset now,
    DateTimeOffset? expiresAtUtc = null)
{
    ArgumentNullException.ThrowIfNull(name);
    string normalizedName = name.Trim();

    if (normalizedName.Length is < 1 or > 100)
    {
        throw new ArgumentOutOfRangeException(nameof(name), "Merchant name must contain 1 to 100 characters.");
    }

    (string rawApiKey, string keyId, byte[] secretHash) = ApiKey.CreateSandboxKey();
    Merchant merchant = new(Guid.CreateVersion7(), normalizedName, now.ToUniversalTime());
    merchant._apiKeys.Add(ApiKey.Create(merchant.Id, keyId, secretHash, now, expiresAtUtc));

    return (merchant, rawApiKey);
}

public bool Authenticate(string keyId, string presentedSecret, DateTimeOffset now)
{
    if (!IsActive)
    {
        return false;
    }

    ApiKey? apiKey = _apiKeys.SingleOrDefault(key => key.KeyId == keyId);
    return apiKey is not null
        && apiKey.IsUsableAt(now)
        && ApiKey.VerifySecret(apiKey.SecretHash, presentedSecret);
}
```

المصدر الكامل: `src/PayCore.Domain/Modules/MerchantAccess/Merchant.cs`.

## 2. كلاس `ApiKey` في الـDomain

دي أهم دوال إنشاء، parsing، hashing، والتحقق:

```csharp
public bool IsUsableAt(DateTimeOffset now)
{
    return !IsRevoked && (ExpiresAtUtc is null || now < ExpiresAtUtc);
}

public static (string RawApiKey, string KeyId, byte[] SecretHash) CreateSandboxKey()
{
    string keyId = Convert.ToHexString(RandomNumberGenerator.GetBytes(KeyIdByteLength)).ToLowerInvariant();
    string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(SecretByteLength)).ToLowerInvariant();

    return ($"{SandboxPrefix}_{keyId}_{secret}", keyId, HashSecret(secret));
}

public static bool TryParse(string? rawApiKey, out string keyId, out byte[] secretHash)
{
    keyId = string.Empty;
    secretHash = [];

    if (string.IsNullOrWhiteSpace(rawApiKey))
    {
        return false;
    }

    string[] parts = rawApiKey.Split('_');
    if (parts.Length != 4 || parts[0] != "pk" || parts[1] != "sandbox"
        || !IsLowercaseHex(parts[2], KeyIdByteLength * 2)
        || !IsLowercaseHex(parts[3], SecretByteLength * 2))
    {
        return false;
    }

    keyId = parts[2];
    secretHash = HashSecret(parts[3]);
    return true;
}

public static byte[] HashSecret(string secret)
{
    ArgumentException.ThrowIfNullOrWhiteSpace(secret);
    return SHA256.HashData(Encoding.ASCII.GetBytes(secret));
}

public static bool VerifySecret(byte[]? expectedHash, string? presentedSecret)
{
    if (expectedHash is not { Length: SHA256.HashSizeInBytes } || string.IsNullOrWhiteSpace(presentedSecret))
    {
        return false;
    }

    byte[] candidateHash = HashSecret(presentedSecret);
    return CryptographicOperations.FixedTimeEquals(expectedHash, candidateHash);
}
```

المصدر الكامل: `src/PayCore.Domain/Modules/MerchantAccess/ApiKey.cs`.

## 3. كلاس `AuthenticateApiKeyService` في الـApplication

```csharp
using PayCore.Application.Interfaces.MerchantAccess;
using PayCore.Domain.Modules.MerchantAccess;

namespace PayCore.Application.Modules.MerchantAccess;

public sealed class AuthenticateApiKeyService
{
    private static readonly byte[] DummySecretHash = new byte[32];

    private readonly IMerchantRepository _merchantRepository;
    private readonly TimeProvider _timeProvider;

    public AuthenticateApiKeyService(IMerchantRepository merchantRepository, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(merchantRepository);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _merchantRepository = merchantRepository;
        _timeProvider = timeProvider;
    }

    public async Task<Guid?> AuthenticateAsync(string? apiKey, CancellationToken cancellationToken)
    {
        if (apiKey is null || !ApiKey.TryParse(apiKey, out string keyId, out _))
        {
            return null;
        }

        string presentedSecret = apiKey[(apiKey.LastIndexOf('_') + 1)..];
        Merchant? merchant = await _merchantRepository.FindByKeyIdAsync(keyId, cancellationToken);

        if (merchant is null)
        {
            _ = ApiKey.VerifySecret(DummySecretHash, presentedSecret);
            return null;
        }

        DateTimeOffset now = _timeProvider.GetUtcNow();
        bool secretWasChecked = merchant.IsActive
            && merchant.ApiKeys.Any(apiKey => apiKey.KeyId == keyId && apiKey.IsUsableAt(now));
        bool isAuthenticated = merchant.Authenticate(keyId, presentedSecret, now);

        if (!isAuthenticated && !secretWasChecked)
        {
            _ = ApiKey.VerifySecret(DummySecretHash, presentedSecret);
        }

        return isAuthenticated ? merchant.Id : null;
    }
}
```

`Guid?` معناها إن النتيجة إما `MerchantId` عند النجاح، أو `null` عند الفشل. الـservice لا ترجع سبب الفشل؛ عشان الـHandler يقدر يطلع رد واحد لكل حالات الرفض.

### ليه فيه `DummySecretHash`؟

لو `KeyId` مش موجود، الكود يعمل تحقق SHA-256 dummy بدل ما يقف فورًا. الفكرة تقرّب مقدار الشغل مع حالة API key موجود لكن الـsecret غلط. و`secretWasChecked` يحدد إذا كان `Merchant.Authenticate` وصل بالفعل لمقارنة الـsecret، لتجنب تكرار المقارنة بلا داعٍ.

ده إجراء لتقليل فروق التوقيت السهلة، **مش ضمان إن كل request يأخذ الزمن نفسه بالضبط**؛ مثلًا استعلام قاعدة البيانات والـnetwork لهم زمن متغير.

## 4. الـRepository اللي يقرأ الـMerchant

الـApplication يعرف `IMerchantRepository`، والـInfrastructure تنفّذها. البحث عن `KeyId` يحمل `ApiKeys` للـDomain ويستخدم `AsNoTracking()`:

```csharp
public Task<Merchant?> FindByKeyIdAsync(string keyId, CancellationToken cancellationToken)
{
    return dbContext.Merchants
        .AsNoTracking()
        .Include(merchant => merchant.ApiKeys)
        .SingleOrDefaultAsync(merchant => merchant.ApiKeys.Any(apiKey => apiKey.KeyId == keyId), cancellationToken);
}
```

المصادر: `src/PayCore.Application/Interfaces/MerchantAccess/IMerchantRepository.cs` و`src/PayCore.Infrastructure/Modules/MerchantAccess/MerchantRepository.cs`.

## 5. كلاس `ApiKeyAuthHandler` في الـAPI

```csharp
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using PayCore.Application.Modules.MerchantAccess;

namespace PayCore.Api.Modules.MerchantAccess;

public sealed class ApiKeyAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "ApiKey";
    public const string HeaderName = "X-Api-Key";

    private readonly AuthenticateApiKeyService _authenticateApiKeyService;

    public ApiKeyAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        AuthenticateApiKeyService authenticateApiKeyService)
        : base(options, logger, encoder)
    {
        ArgumentNullException.ThrowIfNull(authenticateApiKeyService);
        _authenticateApiKeyService = authenticateApiKeyService;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(HeaderName, out StringValues headerValues)
            || headerValues.Count != 1
            || string.IsNullOrWhiteSpace(headerValues[0]))
        {
            return AuthenticateResult.NoResult();
        }

        Guid? merchantId = await _authenticateApiKeyService.AuthenticateAsync(
            headerValues[0],
            Context.RequestAborted);

        if (merchantId is null)
        {
            return AuthenticateResult.NoResult();
        }

        Claim merchantIdClaim = new(ClaimTypes.NameIdentifier, merchantId.Value.ToString());
        ClaimsIdentity identity = new([merchantIdClaim], Scheme.Name);
        ClaimsPrincipal principal = new(identity);
        AuthenticationTicket ticket = new(principal, Scheme.Name);

        return AuthenticateResult.Success(ticket);
    }
}
```

الـHandler شغله يقرأ HTTP header ويحوّل نتيجة الـApplication لهوية ASP.NET. هو ما بيعملش hashing أو SQL بنفسه.

## 6. ربط الـauthentication في `Program.cs`

```csharp
builder.Services.AddScoped<IMerchantRepository, MerchantRepository>();
builder.Services.AddScoped<AuthenticateApiKeyService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services
    .AddAuthentication(ApiKeyAuthHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthHandler>(ApiKeyAuthHandler.SchemeName, _ => { });
builder.Services.AddAuthorization();
builder.Services.AddProblemDetails();
```

بعد `builder.Build()`:

```csharp
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/v1/merchants/me", (ClaimsPrincipal principal) =>
        Results.Ok(new { merchantId = principal.FindFirstValue(ClaimTypes.NameIdentifier) }))
    .RequireAuthorization();
```

الـ`401` بيتكتب كـProblemDetails ثابت من غير `traceId`:

```json
{"type":"about:blank","title":"Unauthorized","status":401}
```

والـ`Content-Type` هو `application/problem+json`. كل إعدادات التطبيق موجودة في `src/PayCore.Api/Program.cs`.

## جرّب الـflow بنفسك

شغّل المشروع من جذر الـrepository:

```powershell
docker compose up --build
```

أنشئ Merchant من Development endpoint:

```http
POST http://localhost:8080/internal/sandbox/merchants
Content-Type: application/json

{"name":"Example Shop"}
```

انسخ قيمة `RawApiKey` من response الإنشاء محليًا، ثم استخدمها في request محمي:

```http
GET http://localhost:8080/v1/merchants/me
X-Api-Key: <API_KEY_FROM_CREATION_RESPONSE>
```

النجاح يرجع `200` ومعه `merchantId`. حذف الـheader أو استخدام API key غير صالح يرجع `401` بنفس ProblemDetails. ما تلصقش الـAPI key الحقيقي في ملف الشرح أو المحادثة.

## التحقق اللي اتعمل

- `dotnet test PayCore.sln`: 23 اختبارًا ناجحًا (18 unit، 3 architecture، و2 PostgreSQL integration).
- Live HTTP smoke check: الـAPI key الصحيح رجع `200` والـ`MerchantId` طابق الـClaim.
- missing، malformed، unknown، wrong secret، expired، revoked، وinactive Merchant رجعت كلها `401` بنفس الـbody والـContent-Type.
- `dotnet format PayCore.sln --verify-no-changes` و`git diff --check` نجحا.

## ملفات المصدر الأساسية

- `src/PayCore.Application/Modules/MerchantAccess/AuthenticateApiKeyService.cs`
- `src/PayCore.Api/Modules/MerchantAccess/ApiKeyAuthHandler.cs`
- `src/PayCore.Api/Program.cs`
- `src/PayCore.Domain/Modules/MerchantAccess/Merchant.cs`
- `src/PayCore.Domain/Modules/MerchantAccess/ApiKey.cs`
- `tests/PayCore.UnitTests/AuthenticateApiKeyServiceTests.cs`

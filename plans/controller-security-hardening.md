---
title: Controller Security Hardening — Relecloud.Web.CallCenter
version: 1.0
date_created: 2026-03-19
last_updated: 2026-03-19
---
# Implementation Plan: Controller Security Hardening

Harden all MVC controllers in `Relecloud.Web.CallCenter` against CSRF, log injection, XSS, path traversal, and missing input validation. The project currently has **zero** anti-forgery token enforcement, uses string interpolation in structured-logging calls with user-controlled data, renders search-highlight HTML via `@Html.Raw`, and lacks rate limiting and security response headers.

---

## Architecture and design

All changes are in the **frontend tier** (`Relecloud.Web.CallCenter`). The API tier is out of scope, though similar log-injection and path-traversal patterns exist there and should be addressed separately.

The main design decisions:

| Decision | Approach |
|---|---|
| Anti-forgery | Global `AutoValidateAntiforgeryTokenAttribute` filter via `AddControllersWithViews(options ⇒ ...)` in `Startup.cs`. Individual `[IgnoreAntiforgeryToken]` only where explicitly needed (e.g., `ImageController` API endpoint). |
| Structured logging | Replace `$"…{var}"` interpolation with message-template placeholders `"{Var}"` in all `LogError`/`LogWarning` calls. |
| Input validation | Add `[StringLength]` / `[Range]` data-annotation attributes on `SearchRequest` model and controller parameters. |
| XSS mitigation | Sanitize hit-highlight HTML before `@Html.Raw` rendering; replace raw `message` parameter in `HomeController.Error` with an error-code lookup. |
| Path traversal | Validate `imageName` in `ImageController` to reject path separators and directory-traversal sequences. |
| Security headers | Add middleware for `Content-Security-Policy`, `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`. |
| Rate limiting | Add built-in `System.Threading.RateLimiting` middleware (available in .NET 8) with a fixed-window policy for anonymous endpoints. |

---

## Tasks

### Priority 1 — Critical (CSRF & XSS)

These are exploitable in production today and should be shipped first.

- [ ] **1.1 — Global anti-forgery token filter**
  - **File:** `src/Relecloud.Web.CallCenter/Startup.cs`
  - **Change:** In `ConfigureServices`, replace `services.AddControllersWithViews();` with:
    ```csharp
    services.AddControllersWithViews(options =>
    {
        options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    });
    ```
  - **Impact:** All `[HttpPost]` actions across every controller will now require a valid anti-forgery token. Razor Tag Helpers (`<form asp-action="...">`) already emit `__RequestVerificationToken` automatically, so existing forms should work without additional view changes.
  - **Verify:** Confirm all `<form>` tags in Views use Tag Helpers (not raw `<form action="...">`). A quick `grep` for `<form ` in `.cshtml` files should confirm.

- [ ] **1.2 — Exempt ImageController from anti-forgery (API endpoint)**
  - **File:** `src/Relecloud.Web.CallCenter/Controllers/ImageController.cs`
  - **Change:** Add `[IgnoreAntiforgeryToken]` at class level. `ImageController` is decorated with `[ApiController]` and uses `[Route("webapi/[controller]")]` — it serves JSON/binary over AJAX, not form submissions.
    ```csharp
    [Route("webapi/[controller]")]
    [ApiController]
    [IgnoreAntiforgeryToken]
    public class ImageController : ControllerBase
    ```

- [ ] **1.3 — Fix XSS via `@Html.Raw(hitHighlight)` in Search view**
  - **File:** `src/Relecloud.Web.CallCenter/Views/Concert/Search.cshtml` (line 89)
  - **Context:** Azure AI Search returns hit highlights with `<em>` tags for matched terms. The current code renders them with `@Html.Raw`, which would also render any malicious HTML stored in the search index.
  - **Change:** Create a helper that allowlists only `<em>` and `</em>` tags and HTML-encodes everything else. Options:
    - **Option A (recommended):** Create a static sanitizer method in `src/Relecloud.Web.CallCenter/Infrastructure/HtmlSanitizer.cs`:
      ```csharp
      using System.Text.RegularExpressions;
      using System.Web;

      namespace Relecloud.Web.CallCenter.Infrastructure;

      public static partial class HtmlSanitizer
      {
          // Allowlist: only <em> and </em> tags used by Azure AI Search highlights
          [GeneratedRegex(@"</?em>", RegexOptions.IgnoreCase)]
          private static partial Regex AllowedTagsRegex();

          public static string SanitizeSearchHighlight(string html)
          {
              if (string.IsNullOrEmpty(html)) return string.Empty;

              // Preserve <em> tags: replace with placeholders, encode the rest, restore
              var placeholder = "\x00EM\x00";
              var closePlaceholder = "\x00/EM\x00";
              var sanitized = html
                  .Replace("<em>", placeholder)
                  .Replace("</em>", closePlaceholder);
              sanitized = HttpUtility.HtmlEncode(sanitized);
              sanitized = sanitized
                  .Replace(placeholder, "<em>")
                  .Replace(closePlaceholder, "</em>");
              return sanitized;
          }
      }
      ```
    - **View change** in `Search.cshtml`:
      ```razor
      @using Relecloud.Web.CallCenter.Infrastructure
      ...
      <div class="highlight">@Html.Raw(HtmlSanitizer.SanitizeSearchHighlight(hitHighlight))</div>
      ```

- [ ] **1.4 — Harden HomeController.Error against reflected content injection**
  - **File:** `src/Relecloud.Web.CallCenter/Controllers/HomeController.cs`
  - **Context:** `Error(string message)` accepts an arbitrary query-string and puts it into `ViewBag.Message`. Razor's `@ViewBag.Message` does HTML-encode, so direct XSS is mitigated. However, accepting arbitrary user text enables social-engineering attacks (e.g., linking to `?message=Your+account+is+suspended`).
  - **Change:** Replace the raw `message` parameter with a fixed error-code lookup:
    ```csharp
    private static readonly Dictionary<string, string> ErrorMessages = new()
    {
        ["not-found"] = "The page you requested was not found.",
        ["unauthorized"] = "You are not authorized to access this resource.",
        ["server-error"] = "An internal server error occurred. Please try again later.",
    };

    public IActionResult Error(string? code)
    {
        ViewBag.Message = code is not null && ErrorMessages.TryGetValue(code, out var msg)
            ? msg
            : null;
        return View();
    }
    ```
  - **Follow-up:** Update any redirects to `Home/Error` that pass a `message` parameter — search for `RedirectToAction("Error"` and `/Home/Error` across the codebase.

---

### Priority 2 — High (Log injection & path traversal)

Exploitable for log forging and potential data leakage.

- [ ] **2.1 — Fix structured logging in ConcertController**
  - **File:** `src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs`
  - **Changes** (4 locations):
    | Line (approx.) | Current | Fixed |
    |---|---|---|
    | Edit GET catch | `$"Unable to retrieve concertId: {id}"` | `"Unable to retrieve concertId: {ConcertId}", id` |
    | Delete GET catch | `$"Unable to retrieve concertId: {id}"` | `"Unable to retrieve concertId: {ConcertId}", id` |
    | Details catch | `$"Unable to retrieve concertId: {id}"` | `"Unable to retrieve concertId: {ConcertId}", id` |
    | Search catch | `$"Unable to display search results for query '{request.Query}'"` | `"Unable to display search results for query '{Query}'", request.Query` |
    | Suggest catch | `$"Unable to suggest search results for query '{query}'"` | `"Unable to suggest search results for query '{Query}'", query` |

    Example:
    ```csharp
    // Before
    logger.LogError(ex, $"Unable to retrieve concertId: {id}");
    // After
    logger.LogError(ex, "Unable to retrieve concertId: {ConcertId}", id);
    ```

- [ ] **2.2 — Fix structured logging in ImageController**
  - **File:** `src/Relecloud.Web.CallCenter/Controllers/ImageController.cs`
  - **Change:**
    ```csharp
    // Before
    logger.LogError(ex, $"Unable to retrive image: {imageName}");
    // After (also fix typo "retrive" → "retrieve")
    logger.LogError(ex, "Unable to retrieve image: {ImageName}", imageName);
    ```

- [ ] **2.3 — Path traversal protection in ImageController**
  - **File:** `src/Relecloud.Web.CallCenter/Controllers/ImageController.cs`
  - **Context:** `imageName` is passed to `RelecloudApiTicketImageService` which interpolates it into the HTTP request path `$"api/Image/{imageName}"`. On the API side, it's passed to `blobContainerClient.GetBlobClient(imageName)`. While Azure Blob Storage rejects most traversal sequences, `../` can navigate to blobs in sibling virtual directories within the same container.
  - **Change:** Add validation at the entry point:
    ```csharp
    [HttpGet("{imageName}")]
    [Authorize]
    public async Task<IActionResult> GetTicketImage(string imageName)
    {
        if (string.IsNullOrWhiteSpace(imageName) ||
            imageName.Contains("..") ||
            imageName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return BadRequest("Invalid image name.");
        }

        try
        {
            // ... existing code
        }
    }
    ```

- [ ] **2.4 — Make ImageController fields `readonly`**
  - **File:** `src/Relecloud.Web.CallCenter/Controllers/ImageController.cs`
  - **Change:**
    ```csharp
    private readonly ITicketImageService ticketImageService;
    private readonly ILogger<ImageController> logger;
    ```

---

### Priority 3 — Medium (Input validation)

Defense-in-depth — prevents oversized payloads and unexpected values.

- [ ] **3.1 — Add validation attributes to SearchRequest model**
  - **File:** `src/Relecloud.Web.Models/Search/SearchRequest.cs`
  - **Change:** Add `System.ComponentModel.DataAnnotations` constraints:
    ```csharp
    using System.ComponentModel.DataAnnotations;

    public class SearchRequest
    {
        public const int PageSize = 5;

        [Range(0, int.MaxValue)]
        public int CurrentPage { get; set; }

        [StringLength(200)]
        public string Query { get; set; } = string.Empty;

        [StringLength(50)]
        public string SortOn { get; set; } = string.Empty;

        public bool SortDescending { get; set; }

        [StringLength(50)]
        public string PriceRange { get; set; } = string.Empty;

        [StringLength(100)]
        public string Genre { get; set; } = string.Empty;

        [StringLength(200)]
        public string Location { get; set; } = string.Empty;
        // ... Clone() unchanged
    }
    ```
  - **Note:** `SearchRequest` is in the shared `Relecloud.Web.Models` project, so the API backend also benefits from this validation.

- [ ] **3.2 — Validate `query` parameter in ConcertController.Suggest**
  - **File:** `src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs`
  - **Change:** Add length check at method entry:
    ```csharp
    public async Task<JsonResult> Suggest([StringLength(200)] string query)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length > 200)
        {
            return Json(Array.Empty<string>());
        }
        // ... existing code
    }
    ```

- [ ] **3.3 — Validate `currentPage` in TicketController.Index**
  - **File:** `src/Relecloud.Web.CallCenter/Controllers/TicketController.cs`
  - **Change:** Clamp negative values:
    ```csharp
    public async Task<IActionResult> Index(int currentPage)
    {
        currentPage = Math.Max(0, currentPage);
        // ... existing code
    }
    ```

- [ ] **3.4 — Return proper content type from ImageController**
  - **File:** `src/Relecloud.Web.CallCenter/Controllers/ImageController.cs`
  - **Change:** Determine MIME type from file extension:
    ```csharp
    var contentType = Path.GetExtension(imageName)?.ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".svg" => "image/svg+xml",
        _ => "application/octet-stream",
    };
    return File(imageStream, contentType);
    ```

---

### Priority 4 — Low (Cross-cutting middleware)

Defense-in-depth at the pipeline level. Lower priority because Azure Front Door already provides some of this, but defense-in-depth is important.

- [ ] **4.1 — Add security response headers middleware**
  - **File:** New file `src/Relecloud.Web.CallCenter/Infrastructure/SecurityHeadersMiddleware.cs`
  - **Change:** Create middleware that adds security headers:
    ```csharp
    namespace Relecloud.Web.CallCenter.Infrastructure;

    public class SecurityHeadersMiddleware
    {
        private readonly RequestDelegate next;

        public SecurityHeadersMiddleware(RequestDelegate next)
        {
            this.next = next;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            headers["Content-Security-Policy"] =
                "default-src 'self'; " +
                "script-src 'self'; " +
                "style-src 'self' 'unsafe-inline'; " +
                "img-src 'self' data: https:; " +
                "font-src 'self'; " +
                "frame-ancestors 'none';";

            await next(context);
        }
    }
    ```
  - **File:** `src/Relecloud.Web.CallCenter/Startup.cs` — register early in `Configure`:
    ```csharp
    app.UseMiddleware<SecurityHeadersMiddleware>();
    ```
    Place it **before** `UseStaticFiles()` so headers are added to all responses.
  - **Caveat:** The CSP `script-src 'self'` directive may break inline scripts. Audit all `.cshtml` files for `<script>` blocks and either extract them to files or add nonce-based CSP. A preliminary grep of the Views should be done before finalizing the CSP policy.

- [ ] **4.2 — Add rate limiting for anonymous endpoints**
  - **File:** `src/Relecloud.Web.CallCenter/Startup.cs`
  - **Change:** Add rate-limiting services and middleware (built-in to .NET 8):
    ```csharp
    // In ConfigureServices:
    services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.AddFixedWindowLimiter("default", limiterOptions =>
        {
            limiterOptions.PermitLimit = 100;
            limiterOptions.Window = TimeSpan.FromMinutes(1);
            limiterOptions.QueueLimit = 0;
        });
    });

    // In Configure, after UseRouting() and before UseAuthentication():
    app.UseRateLimiter();
    ```
  - **File:** `src/Relecloud.Web.CallCenter/Controllers/ConcertController.cs`
    Apply `[EnableRateLimiting("default")]` to the `Search` and `Suggest` actions specifically, as these are the most abuse-prone anonymous endpoints.
  - **Package:** `System.Threading.RateLimiting` is included in .NET 8 — no extra NuGet package needed. The `Microsoft.AspNetCore.RateLimiting` namespace provides `AddRateLimiter()` and `UseRateLimiter()`.

---

### Priority 5 — Tests

- [ ] **5.1 — Unit tests for HtmlSanitizer**
  - **File:** `src/Relecloud.Tests/HtmlSanitizerTests.cs`
  - Verify that `<em>` tags pass through, `<script>` tags are encoded, mixed content is handled, null/empty input returns empty.

- [ ] **5.2 — Unit tests for ImageController input validation**
  - **File:** `src/Relecloud.Tests/ImageControllerTests.cs`
  - Verify that path-traversal inputs (`../secret`, `foo/../../bar`) return `BadRequest`.

- [ ] **5.3 — Update existing CartControllerTests**
  - **File:** `src/Relecloud.Tests/CartControllerTests.cs`
  - Existing tests should still pass since anti-forgery is not validated in unit tests (no HTTP pipeline). Verify this by running `dotnet test`.

---

## Parallelization guide

The following task groups are independent and can be implemented simultaneously by different developers or in separate commits:

| Group | Tasks | Touches |
|---|---|---|
| A — Anti-forgery | 1.1, 1.2 | `Startup.cs`, `ImageController.cs` |
| B — XSS | 1.3, 1.4 | `Search.cshtml`, new `HtmlSanitizer.cs`, `HomeController.cs` |
| C — Log injection | 2.1, 2.2 | `ConcertController.cs`, `ImageController.cs` |
| D — ImageController hardening | 2.3, 2.4, 3.4 | `ImageController.cs` |
| E — Input validation | 3.1, 3.2, 3.3 | `SearchRequest.cs`, `ConcertController.cs`, `TicketController.cs` |
| F — Middleware | 4.1, 4.2 | New `SecurityHeadersMiddleware.cs`, `Startup.cs` |
| G — Tests | 5.1, 5.2, 5.3 | `Relecloud.Tests/` |

**Note:** Groups A and F both touch `Startup.cs` — coordinate merge order. Group D overlaps with C on `ImageController.cs`.

---

## Open questions

1. **Cart authentication policy:** `CartController.Index()`, `Add(GET)`, `Add(POST)`, and `Remove(POST)` are currently anonymous. Is this intentional (allowing anonymous cart browsing via session state) or should these actions require `[Authorize]`? If intentional, consider at minimum requiring auth on `Add(POST)` and `Remove(POST)` to prevent session-fixation abuse.

2. **CSP policy strictness:** Inline `<script>` blocks in `.cshtml` views will break with `script-src 'self'`. A full audit of inline scripts is needed before task 4.1 can be finalized. The alternative is nonce-based CSP (`script-src 'nonce-...'`), which requires generating a per-request nonce in middleware and making it available to views.

3. **API tier parity:** The API tier (`Relecloud.Web.CallCenter.Api`) has identical log-injection patterns (e.g., `ImageController.cs` line 42: `$"Unable to retrive image {imageName}"`). Should a parallel plan be created for the API controllers, or should it be included in this plan's scope?

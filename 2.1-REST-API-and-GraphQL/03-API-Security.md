# Section 3: API Security

> **Part C** — REST APIs in ASP.NET Core Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

1. [JWT Authentication](#1-jwt-authentication)
2. [Authorization Policies](#2-authorization-policies)
3. [Role-Based vs Claims-Based Authorization](#3-role-based-vs-claims-based-authorization)
4. [API Key Authentication](#4-api-key-authentication)
5. [OAuth Basics (In ASP.NET Core Context)](#5-oauth-basics-in-aspnet-core-context)
6. [CORS Internals](#6-cors-internals)
7. [Rate Limiting Middleware (.NET 7+)](#7-rate-limiting-middleware-net-7)
8. [Anti-Forgery Relevance for APIs](#8-anti-forgery-relevance-for-apis)

---

## 1. JWT Authentication

### How JWT Works
1.  Client sends credentials (username/password) to a login endpoint.
2.  Server validates credentials and generates a **JWT token** containing claims.
3.  Client includes the token in subsequent requests via the `Authorization` header: `Bearer <token>`.
4.  Server validates the **signature**, **expiration**, and **claims** on each request.

### JWT Structure
A JWT has three Base64-encoded parts separated by dots: `Header.Payload.Signature`
-   **Header:** Algorithm (e.g., HS256, RS256) and token type.
-   **Payload:** Claims (`sub`, `name`, `role`, `exp`, `iss`, `aud`, custom claims).
-   **Signature:** HMAC or RSA signature of header + payload using a secret key.

### ASP.NET Core Configuration
```csharp
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = "your-issuer",
            ValidAudience = "your-audience",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("your-secret-key")),
            ClockSkew = TimeSpan.Zero  // Default is 5 minutes
        };
    });
```

### Token Generation
```csharp
var claims = new[] { new Claim(ClaimTypes.Name, user.Username), new Claim(ClaimTypes.Role, "Admin") };
var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
var token = new JwtSecurityToken(issuer, audience, claims, expires: DateTime.UtcNow.AddHours(1), signingCredentials: credentials);
return new JwtSecurityTokenHandler().WriteToken(token);
```

### Refresh Tokens
JWTs should have short expiration (15-60 minutes). Use **refresh tokens** (stored securely, typically in database) to issue new access tokens without re-authentication.

### Performance Implications
-   JWT validation is CPU-bound (signature verification). HS256 is faster than RS256 but requires shared secrets.
-   Avoid large payloads in JWTs as they are sent with every request.
-   Token validation can be cached using `IDistributedCache`.

### Common Mistakes
-   Storing sensitive data in JWT payload (it is Base64 encoded, **NOT** encrypted).
-   Using long expiration times without refresh tokens.
-   Not validating all parameters (issuer, audience, signing key).
-   Storing JWTs in `localStorage` (vulnerable to XSS). For browser clients, use **HttpOnly cookies**.
-   Not setting `ClockSkew` to zero, causing tokens to be valid for 5 extra minutes by default.

---

## 2. Authorization Policies

ASP.NET Core supports policy-based authorization, which is more flexible than simple role checks.

### Policy Configuration
```csharp
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin"));
    options.AddPolicy("MinAge18", policy => policy.RequireClaim("Age", "18"));
    options.AddPolicy("CanEditProducts", policy =>
        policy.Requirements.Add(new ProductEditRequirement()));
});
```

### Custom Authorization Requirements
```csharp
public class ProductEditHandler : AuthorizationHandler<ProductEditRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, ProductEditRequirement requirement)
    {
        if (context.User.HasClaim(c => c.Type == "Permission" && c.Value == "EditProducts"))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
```

### Resource-Based Authorization
```csharp
var authResult = await _authorizationService.AuthorizeAsync(User, resource, "EditPolicy");
if (!authResult.Succeeded) return Forbid();
```

### Applying Policies
```csharp
[Authorize(Policy = "AdminOnly")]
[HttpDelete("{id}")]
public IActionResult Delete(int id) { ... }
```

---

## 3. Role-Based vs Claims-Based Authorization

### Role-Based
-   **Simple:** User has roles like Admin, User, Manager.
-   **Applied with:** `[Authorize(Roles = "Admin,Manager")]`.
-   **Limitation:** Roles are coarse-grained. Hard to express fine-grained permissions.

### Claims-Based
-   **Flexible:** User has claims like `{ Permission: EditProducts }, { Department: Engineering }`.
-   **Applied through:** Authorization policies that check for specific claims.
-   **More granular** than roles.

### In Practice
Most production systems use a combination:
-   **Roles** for broad access control (Admin vs User).
-   **Claims/Permissions** for fine-grained access (CanEditProducts, CanViewReports).
-   **Policies** to compose complex authorization rules.

### Common Mistakes
-   Hardcoding role names throughout the codebase.
-   Checking roles in action methods instead of using the policy system.

---

## 4. API Key Authentication

Simple authentication for server-to-server communication.

### Implementation Approaches
1.  Custom middleware that reads the key from a header (`X-Api-Key`) or query string.
2.  Custom `AuthenticationHandler<AuthenticationSchemeOptions>`.

### Custom Authentication Handler
```csharp
public class ApiKeyAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Api-Key", out var apiKey))
            return Task.FromResult(AuthenticateResult.NoResult());

        if (apiKey != _configuredKey)
            return Task.FromResult(AuthenticateResult.Fail("Invalid API Key"));

        var claims = new[] { new Claim(ClaimTypes.Name, "ApiClient") };
        var identity = new ClaimsIdentity(claims, Scheme.Name);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
```

### Common Mistakes
-   Sending API keys in query strings (visible in logs/browser history).
-   Not rotating API keys periodically.
-   Not rate-limiting API key usage.

---

## 5. OAuth Basics (In ASP.NET Core Context)

**OAuth 2.0** is an authorization framework that allows third-party applications to access resources on behalf of a user.

### Key Flows
1.  **Authorization Code Flow:** Most secure for web apps. User redirects to auth server, grants access, receives code, exchanges for token.
2.  **Client Credentials Flow:** Server-to-server. No user involvement. Client authenticates with its own credentials.
3.  **Resource Owner Password Flow:** **Deprecated.** Client collects username/password directly.

### In ASP.NET Core
```csharp
builder.Services.AddAuthentication()
    .AddJwtBearer()      // Validate access tokens from OAuth server
    .AddOpenIdConnect(); // Full OIDC flow with identity provider
```
The API typically acts as a **Resource Server** that validates access tokens issued by an Authorization Server (IdentityServer, Auth0, etc.).

### Common Mistakes
-   Confusing OAuth (authorization) with OpenID Connect (authentication).
-   Implementing your own OAuth server instead of using established solutions.

---

## 6. CORS Internals

**CORS** (Cross-Origin Resource Sharing) allows APIs to accept requests from different origins.

### How It Works
1.  Browser sends a preflight **OPTIONS** request with `Origin` header.
2.  Server responds with `Access-Control-Allow-Origin`, `Access-Control-Allow-Methods`, etc.
3.  If allowed, browser sends the actual request.

### ASP.NET Core Configuration
```csharp
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowSpecificOrigin", builder =>
        builder.WithOrigins("https://example.com")
                .WithMethods("GET", "POST", "PUT", "DELETE")
                .WithHeaders("Authorization", "Content-Type")
                .AllowCredentials()
                .SetPreflightMaxAge(TimeSpan.FromMinutes(10)));
});

app.UseCors("AllowSpecificOrigin"); // Must be between UseRouting and UseEndpoints
```

### Performance Implications
Preflight requests add latency. `SetPreflightMaxAge` caches the preflight response in the browser.

### Common Mistakes
-   Using `AllowAnyOrigin()` with `AllowCredentials()` (not allowed by CORS spec).
-   Placing `UseCors()` in wrong order.
-   Not understanding that CORS is enforced by the **BROWSER**. Server-to-server calls ignore CORS.

---

## 7. Rate Limiting Middleware (.NET 7+)

### Algorithms
1.  **Fixed Window:** N requests per fixed time window.
2.  **Sliding Window:** N requests per sliding time window (smoother).
3.  **Token Bucket:** Tokens added at fixed rate.
4.  **Concurrency Limiter:** Limits concurrent requests.

### Configuration
```csharp
builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("fixed", opt =>
    {
        opt.PermitLimit = 100;
        opt.Window = TimeSpan.FromMinutes(1);
        opt.QueueLimit = 10;
        opt.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
    });
    options.RejectionStatusCode = 429;
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.Headers.RetryAfter = "60";
        await context.HttpContext.Response.WriteAsync("Rate limit exceeded.", token);
    };
});
```

### Common Mistakes
-   Not implementing rate limiting per user/IP (default is global).
-   Not returning `Retry-After` header.
-   In load-balanced environments, in-memory rate limiting is **per-instance**. Use distributed solutions (Redis) for production.

---

## 8. Anti-Forgery Relevance for APIs

Anti-forgery (CSRF) tokens are primarily for cookie-based authentication, **NOT** for APIs that use Bearer token authentication.

### Why APIs Using JWT Do Not Need CSRF Protection
-   CSRF exploits the automatic inclusion of cookies by browsers.
-   Bearer tokens in the Authorization header are **not** automatically sent by browsers.
-   Therefore, JWT-authenticated APIs are inherently immune to CSRF.

### When APIs DO Need CSRF
-   If the API uses **cookie-based authentication** (e.g., ASP.NET Core Identity with cookies).
-   If the API serves both MVC pages and API endpoints with shared authentication.

---

*End of Section 3 — API Security*

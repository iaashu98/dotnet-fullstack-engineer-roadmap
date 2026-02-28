# Part 6 — Security & Authentication

> **Rapid Fire .NET Core Interview Handbook — Senior Backend Engineer (6 YOE)**

---

## Question 47: Authentication vs Authorization

### 🔹 What
**Authentication** — WHO are you? Verify identity (JWT, cookies, certificates).
**Authorization** — WHAT can you do? Check permissions (roles, policies, claims).

ASP.NET Core separates them:
- `app.UseAuthentication()` — Reads the token/cookie, creates `ClaimsPrincipal`.
- `app.UseAuthorization()` — Checks if the authenticated user has permission to access the endpoint.

### 🔹 How

```
Request with JWT → Authentication middleware → Validates token → Creates ClaimsPrincipal
                → Authorization middleware → Reads [Authorize] → Checks policies/roles
                → Endpoint executes (or 401/403 returned)
```

### 🔹 Common Interview Traps

1. **"401 vs 403"** — 401 = Not authenticated (who are you?). 403 = Authenticated but not authorized (you don't have permission).
2. **"Authentication middleware must come first"** — Before authorization, yes. But after routing (so authorization knows which endpoint's metadata to check).

---

## Question 48: JWT Internals

### 🔹 What
A JWT (JSON Web Token) is a self-contained token with three parts: **Header.Payload.Signature**.

```
eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIiwicm9sZSI6ImFkbWluIn0.signature
```

- **Header**: Algorithm (HS256, RS256) and token type.
- **Payload**: Claims (sub, name, role, exp, iss, aud — custom claims).
- **Signature**: HMAC-SHA256(Header + Payload, secret) — proves the token wasn't tampered with.

### 🔹 Why
JWTs are **stateless** — the server doesn't need to store session data. The token carries all user information. This is ideal for microservices (any service can validate a token without calling an auth server).

### 🔹 How

```csharp
// JWT configuration
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "https://auth.myapp.com",
            ValidateAudience = true,
            ValidAudience = "https://api.myapp.com",
            ValidateLifetime = true,           // Reject expired tokens
            ClockSkew = TimeSpan.FromSeconds(30), // Tolerance for clock drift
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey))
        };
    });

// Token generation
public string GenerateToken(User user)
{
    var claims = new[]
    {
        new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
        new Claim(JwtRegisteredClaimNames.Email, user.Email),
        new Claim("role", user.Role),
        new Claim("tenantId", user.TenantId.ToString()),
    };

    var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config.SecretKey));
    var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

    var token = new JwtSecurityToken(
        issuer: "https://auth.myapp.com",
        audience: "https://api.myapp.com",
        claims: claims,
        expires: DateTime.UtcNow.AddMinutes(15), // Short-lived access token
        signingCredentials: creds);

    return new JwtSecurityTokenHandler().WriteToken(token);
}
```

### 🔹 Common Interview Traps

1. **"JWTs are encrypted"** — No. They're Base64-encoded (anyone can read the payload). They're SIGNED (tamper-proof). Don't put sensitive data in JWTs unless encrypted (JWE).
2. **"JWTs can be revoked"** — Not easily. They're stateless. To revoke, use a blacklist (defeats statelessness) or short expiry + refresh tokens.
3. **"HS256 vs RS256"** — HS256 uses a shared secret (both parties know the key). RS256 uses asymmetric keys (private key signs, public key verifies). RS256 is better for microservices (only auth server has the private key).

---

## Question 49: Policy-Based Authorization

### 🔹 What
Policy-based authorization evaluates custom requirements against the current user's claims. More flexible than role-based.

```csharp
// Define policies
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy.RequireRole("admin"));

    options.AddPolicy("MinimumAge", policy =>
        policy.Requirements.Add(new MinimumAgeRequirement(18)));

    options.AddPolicy("OrderOwner", policy =>
        policy.Requirements.Add(new ResourceOwnerRequirement()));
});

// Custom requirement
public class MinimumAgeRequirement : IAuthorizationRequirement
{
    public int MinimumAge { get; }
    public MinimumAgeRequirement(int minimumAge) => MinimumAge = minimumAge;
}

// Handler
public class MinimumAgeHandler : AuthorizationHandler<MinimumAgeRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, MinimumAgeRequirement requirement)
    {
        var dob = context.User.FindFirst("date_of_birth")?.Value;
        if (dob != null && DateTime.Parse(dob).AddYears(requirement.MinimumAge) <= DateTime.UtcNow)
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}

// Apply
[Authorize(Policy = "OrderOwner")]
[HttpPut("{id}")]
public async Task<IActionResult> UpdateOrder(int id, UpdateOrderRequest request) { ... }
```

### 🔹 Common Interview Traps

1. **"Role-based is simpler, so always use roles"** — Roles don't scale. `Admin, SuperAdmin, RegionalAdmin, SalesAdmin` becomes unmaintainable. Policies compose better.
2. **"Authorization handlers can access route data"** — Yes. `context.Resource` is the `HttpContext` for endpoint authorization, giving access to route values, query params, etc.

---

## Question 50: Refresh Token Strategy

### 🔹 What
Pattern: Short-lived access token (15 min) + long-lived refresh token (7 days). When the access token expires, the client sends the refresh token to get a new access token.

```
Client → API (access token expired, 401)
Client → Auth endpoint (refresh token) → New access token + new refresh token
Client → API (new access token) → Success
```

### 🔹 How

```csharp
// Refresh endpoint
[AllowAnonymous]
[HttpPost("refresh")]
public async Task<IActionResult> Refresh(RefreshTokenRequest request)
{
    // 1. Validate the refresh token from DB
    var storedToken = await _db.RefreshTokens
        .FirstOrDefaultAsync(t => t.Token == request.RefreshToken && !t.IsRevoked);

    if (storedToken == null || storedToken.ExpiresAt < DateTime.UtcNow)
        return Unauthorized("Invalid or expired refresh token");

    // 2. Revoke the old refresh token (rotation)
    storedToken.IsRevoked = true;
    storedToken.RevokedAt = DateTime.UtcNow;

    // 3. Generate new tokens
    var user = await _db.Users.FindAsync(storedToken.UserId);
    var newAccessToken = _tokenService.GenerateAccessToken(user!);
    var newRefreshToken = _tokenService.GenerateRefreshToken();

    // 4. Store new refresh token
    _db.RefreshTokens.Add(new RefreshToken
    {
        Token = newRefreshToken,
        UserId = user!.Id,
        ExpiresAt = DateTime.UtcNow.AddDays(7),
    });

    await _db.SaveChangesAsync();

    return Ok(new { accessToken = newAccessToken, refreshToken = newRefreshToken });
}
```

### 🔹 Common Interview Traps

1. **"Store refresh tokens in localStorage"** — XSS vulnerable. Use httpOnly cookies for refresh tokens.
2. **"Refresh tokens don't need rotation"** — Without rotation, a stolen refresh token works forever. Rotate: issue a new refresh token on every use, invalidate the old one.
3. **"Detect token reuse"** — If a revoked refresh token is used, it means the original was stolen. Revoke ALL tokens for that user (force re-login).

---

## Question 51: CORS Internals

### 🔹 What
CORS (Cross-Origin Resource Sharing) controls which domains can make AJAX requests to your API. Without CORS headers, browsers block cross-origin requests.

**Preflight** — For non-simple requests (PUT, DELETE, custom headers), the browser sends an OPTIONS request first. Your API must respond with appropriate CORS headers.

### 🔹 How

```csharp
builder.Services.AddCors(options =>
{
    options.AddPolicy("Production", policy =>
    {
        policy.WithOrigins("https://app.mycompany.com", "https://admin.mycompany.com")
              .WithMethods("GET", "POST", "PUT", "DELETE")
              .WithHeaders("Authorization", "Content-Type", "X-Correlation-Id")
              .AllowCredentials()  // Allow cookies/auth headers
              .SetPreflightMaxAge(TimeSpan.FromMinutes(10)); // Cache preflight responses
    });
});

app.UseRouting();
app.UseCors("Production"); // After routing, before auth
app.UseAuthentication();
app.UseAuthorization();
```

### 🔹 Common Interview Traps

1. **"AllowAnyOrigin with AllowCredentials"** — Throws an exception. This combination is a security vulnerability (allows any site to send authenticated requests).
2. **"CORS is server-side security"** — No. CORS is a BROWSER enforcement. Server sends headers; browser decides whether to allow the response. Non-browser clients (Postman, curl) ignore CORS entirely.
3. **"CORS blocks the request"** — CORS blocks the RESPONSE from being read by JavaScript. The server still processes the request (important for state-changing operations).

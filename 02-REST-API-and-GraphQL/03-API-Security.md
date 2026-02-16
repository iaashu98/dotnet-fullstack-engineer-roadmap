================================================================================
SECTION 1 - REST APIs IN ASP.NET CORE
PART C: SECURITY (API CONTEXT ONLY)
================================================================================


JWT AUTHENTICATION
--------------------------------------------------------------------------------

How JWT Works:
1. Client sends credentials (username/password) to a login endpoint.
2. Server validates credentials and generates a JWT token containing claims.
3. Client includes the token in subsequent requests via the Authorization header: Bearer <token>.
4. Server validates the token signature, expiration, and claims on each request.

JWT Structure:
A JWT has three Base64-encoded parts separated by dots: Header.Payload.Signature
- Header: Algorithm (e.g., HS256, RS256) and token type.
- Payload: Claims (sub, name, role, exp, iss, aud, custom claims).
- Signature: HMAC or RSA signature of header + payload using a secret key.

ASP.NET Core Configuration:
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

Token Generation:
  var claims = new[] { new Claim(ClaimTypes.Name, user.Username), new Claim(ClaimTypes.Role, "Admin") };
  var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
  var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
  var token = new JwtSecurityToken(issuer, audience, claims, expires: DateTime.UtcNow.AddHours(1), signingCredentials: credentials);
  return new JwtSecurityTokenHandler().WriteToken(token);

Refresh Tokens:
JWTs should have short expiration (15-60 minutes). Use refresh tokens (stored securely, typically in database) to issue new access tokens without re-authentication.

Performance Implications:
- JWT validation is CPU-bound (signature verification). HS256 is faster than RS256 but requires shared secrets.
- Avoid large payloads in JWTs as they are sent with every request.
- Token validation can be cached using IDistributedCache.

Common Mistakes:
- Storing sensitive data in JWT payload (it is Base64 encoded, NOT encrypted).
- Using long expiration times without refresh tokens.
- Not validating all parameters (issuer, audience, signing key).
- Storing JWTs in localStorage (vulnerable to XSS). For browser clients, use HttpOnly cookies.
- Not setting ClockSkew to zero, causing tokens to be valid for 5 extra minutes by default.


AUTHORIZATION POLICIES
--------------------------------------------------------------------------------

ASP.NET Core supports policy-based authorization, which is more flexible than simple role checks.

Policy Configuration:
  builder.Services.AddAuthorization(options =>
  {
      options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin"));
      options.AddPolicy("MinAge18", policy => policy.RequireClaim("Age", "18"));
      options.AddPolicy("CanEditProducts", policy =>
          policy.Requirements.Add(new ProductEditRequirement()));
  });

Custom Authorization Requirements:
  public class ProductEditRequirement : IAuthorizationRequirement { }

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

Resource-Based Authorization:
  var authResult = await _authorizationService.AuthorizeAsync(User, resource, "EditPolicy");
  if (!authResult.Succeeded) return Forbid();

Applying Policies:
  [Authorize(Policy = "AdminOnly")]
  [HttpDelete("{id}")]
  public IActionResult Delete(int id) { ... }


ROLE-BASED vs CLAIMS-BASED AUTHORIZATION
--------------------------------------------------------------------------------

Role-Based:
- Simple: User has roles like Admin, User, Manager.
- Applied with [Authorize(Roles = "Admin,Manager")].
- Roles are stored as claims of type ClaimTypes.Role.
- Limitation: Roles are coarse-grained. Hard to express fine-grained permissions.

Claims-Based:
- Flexible: User has claims like { Permission: EditProducts }, { Department: Engineering }.
- Claims are key-value pairs attached to the user's identity.
- Applied through authorization policies that check for specific claims.
- More granular than roles.

In Practice:
Most production systems use a combination:
- Roles for broad access control (Admin vs User).
- Claims or permissions for fine-grained access (CanEditProducts, CanViewReports).
- Policies to compose complex authorization rules.

Common Mistakes:
- Hardcoding role names throughout the codebase instead of using constants or policies.
- Checking roles in action methods instead of using the policy system.


API KEY AUTHENTICATION
--------------------------------------------------------------------------------

API key authentication is simpler than JWT and used for server-to-server communication or third-party integrations.

Implementation Approaches:
1. Custom middleware that reads the key from a header (X-Api-Key) or query string.
2. Custom AuthenticationHandler<AuthenticationSchemeOptions>.

Custom Authentication Handler:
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
          var principal = new ClaimsPrincipal(identity);
          var ticket = new AuthenticationTicket(principal, Scheme.Name);
          return Task.FromResult(AuthenticateResult.Success(ticket));
      }
  }

Common Mistakes:
- Sending API keys in query strings (they appear in logs and browser history).
- Not rotating API keys periodically.
- Not rate-limiting API key usage.


OAUTH BASICS (IN ASP.NET CORE CONTEXT)
--------------------------------------------------------------------------------

OAuth 2.0 is an authorization framework that allows third-party applications to access resources on behalf of a user.

Key Flows:
1. Authorization Code Flow: Most secure for web apps. User redirects to auth server, grants access, receives code, exchanges for token.
2. Client Credentials Flow: Server-to-server. No user involvement. Client authenticates with its own credentials.
3. Resource Owner Password Flow: Deprecated. Client collects username/password directly.

In ASP.NET Core:
  builder.Services.AddAuthentication()
      .AddJwtBearer()     // Validate access tokens from OAuth server
      .AddOpenIdConnect(); // Full OIDC flow with identity provider

The API typically acts as a Resource Server that validates access tokens issued by an Authorization Server (e.g., IdentityServer, Duende, Azure AD, Auth0).

Common Mistakes:
- Confusing OAuth (authorization) with OpenID Connect (authentication).
- Implementing your own OAuth server instead of using established solutions.


CORS INTERNALS
--------------------------------------------------------------------------------

CORS (Cross-Origin Resource Sharing) allows APIs to accept requests from different origins (domain + port + scheme).

How It Works:
1. Browser sends a preflight OPTIONS request with Origin header for non-simple requests.
2. Server responds with Access-Control-Allow-Origin, Access-Control-Allow-Methods, Access-Control-Allow-Headers.
3. If allowed, browser sends the actual request.

Simple requests (GET/POST with standard headers) may skip the preflight.

ASP.NET Core Configuration:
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

Endpoint-Level CORS:
  [EnableCors("PolicyName")]
  [DisableCors]

Performance Implications:
Preflight requests add latency. SetPreflightMaxAge caches the preflight response in the browser. Set a reasonable value (10-60 minutes) to reduce preflight requests.

Common Mistakes:
- Using AllowAnyOrigin() with AllowCredentials() (not allowed by CORS spec).
- Placing UseCors() in wrong order in the middleware pipeline.
- Not understanding that CORS is enforced by the BROWSER, not the server. Server-to-server calls ignore CORS.


RATE LIMITING MIDDLEWARE (.NET 7+)
--------------------------------------------------------------------------------

Built-in rate limiting was introduced in .NET 7 via Microsoft.AspNetCore.RateLimiting.

Algorithms:
1. Fixed Window: N requests per fixed time window.
2. Sliding Window: N requests per sliding time window. Smoother than fixed window.
3. Token Bucket: Tokens are added at a fixed rate. Each request consumes a token.
4. Concurrency Limiter: Limits concurrent requests, not rate.

Configuration:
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

  [EnableRateLimiting("fixed")]
  [HttpGet]
  public IActionResult GetProducts() { ... }

Common Mistakes:
- Not implementing rate limiting per user/IP (default is global).
- Not returning Retry-After header when rate limiting.
- Not considering that in load-balanced environments, in-memory rate limiting is per-instance. Use distributed solutions (Redis) for production.


ANTI-FORGERY RELEVANCE FOR APIs
--------------------------------------------------------------------------------

Anti-forgery (CSRF) tokens are primarily for cookie-based authentication in server-rendered pages, NOT for APIs that use Bearer token authentication.

Why APIs Using JWT Do Not Need CSRF Protection:
- CSRF exploits the automatic inclusion of cookies by browsers.
- Bearer tokens in the Authorization header are not automatically sent by browsers.
- Therefore, JWT-authenticated APIs are inherently immune to CSRF.

When APIs DO Need CSRF:
- If the API uses cookie-based authentication (e.g., ASP.NET Core Identity with cookies).
- If the API serves both MVC pages and API endpoints with shared authentication.

Common Mistakes:
- Adding anti-forgery to all APIs regardless of authentication method.
- Not understanding why Bearer token APIs are immune to CSRF.

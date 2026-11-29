# Authentication Extension

Modular authentication with pluggable token transport, JWT generation, and refresh-token storage backends.

| Package | Purpose |
|---------|---------|
| `Kootam.Authentication.Abstractions` | Contracts |
| `Kootam.Authentication` | Core auth handler, cookie/header/composite transport |
| `Kootam.Authentication.Jwt` | JWT token generation & validation |
| `Kootam.Authentication.SqlServer` | Refresh tokens in SQL Server (EF Core) |
| `Kootam.Authentication.Redis` | Refresh tokens in Redis |
| `Kootam.Authentication.InMemory` | In-memory refresh tokens with device binding and family reuse detection |

**Samples:**
- `Extensions/Authentication/Kootam.Authentication/src/Kootam.Authentication.Sample/`
- `Extensions/Authentication/Kootam.Authentication.Jwt/src/Kootam.Authentication.Jwt.Sample/`
- `Extensions/Authentication/Kootam.Authentication.SqlServer/src/Kootam.Authentication.SqlServer.Sample/`

---

## Architecture

```mermaid
flowchart LR
    Client --> Transport[Cookie / Header / Composite]
    Transport --> Reader[IAccessTokenReader / IRefreshTokenReader]
    Reader --> Handler[KootamAuthenticationHandler]
    Handler --> Jwt[JwtTokenValidator]
    Handler --> AuthSvc[IAuthenticationService]
    AuthSvc --> TokenStore[ITokenStore / IRefreshTokenService]
```

---

## Core Registration

```csharp
using Kootam.Authentication.DependencyInjection;

builder.Services
    .AddKootamAuthentication("AppScheme")   // or AddKootamAuthentication() for default "KootamScheme"
    .UseCookies();                          // transport (see below)

builder.Services.AddCurrentUser();          // ICurrentUserAccessor
```

`AddKootamAuthentication` registers:

- `IPasswordHasherService`
- `IAuthenticationService<TUserKey>`
- ASP.NET Core authentication scheme with `KootamAuthenticationHandler`

---

## Token Transport

Choose **one** transport (or composite):

| Method | Extension | Use case |
|--------|-----------|----------|
| `UseCookies()` | Cookie transport | SPA / browser apps |
| `UseAuthorizationHeader()` | Bearer header | Mobile / API clients |
| `UseComposite()` | Cookie + header readers | Mixed clients |

```csharp
// Cookie-based (default for web)
builder.Services.AddKootamAuthentication("AppScheme").UseCookies();

// Authorization header only
builder.Services.AddKootamAuthentication("AppScheme").UseAuthorizationHeader();

// Both cookie and header
builder.Services.AddKootamAuthentication("AppScheme").UseComposite();
```

Configure transport options via `AuthenticationTransportOption` when needed.

---

## JWT

Add after `AddKootamAuthentication`:

```csharp
using Kootam.Authentication.Jwt.DependencyInjection;

builder.Services
    .AddKootamAuthentication("AppScheme")
    .UseCookies()
    .AddJwt(builder.Configuration);   // binds "Jwt" section
```

**appsettings.json:**

```json
{
  "Jwt": {
    "Key": "your-secret-key-min-32-chars",
    "Issuer": "Kootam",
    "Audience": "KootamApi",
    "AccessTokenExpirationMinutes": 15,
    "RefreshTokenExpirationDays": 7
  }
}
```

Or configure inline:

```csharp
.AddJwt(options =>
{
    options.Key = "your-secret-key";
    options.Issuer = "Kootam";
    options.Audience = "KootamApi";
})
```

Registers: `ITokenValidator`, `IAuthenticateHandler`, `ITokenGenerator<,>`.

---

## Refresh Token Storage

### SQL Server

```csharp
using Kootam.Authentication.SqlServer.DependencyInjection;

builder.Services.AddRefreshTokenSql();
```

Requires a DbContext implementing `IRefreshTokenDbContext`. Registers `IRefreshTokenService<>` and `IRefreshTokenRepository<>`.

### Redis

```csharp
using Kootam.Authentication.Redis.DependencyInjection;

builder.Services
    .AddKootamAuthentication("AppScheme")
    .UseCookies()
    .AddRefreshTokenRedis();
```

---

## User Claims Mapping

Implement `IUserClaimsMapper<TUser>` to map your user model to claims:

```csharp
builder.Services.AddScoped<IUserClaimsMapper<AppUser>, AppUserClaimsMapper>();
```

Reference: `Kootam.Authentication.Jwt.Sample/Mappers/LoggingUserClaimsMapper.cs`

---

## Current User

```csharp
builder.Services.AddCurrentUser();
```

Inject `ICurrentUserAccessor` to read the authenticated user in handlers/services.

Pair with `Kootam.UserManagement.Abstractions.IUserInfoService` for richer user context — see [user-management.md](./user-management.md).

---

## Refresh token families

Redis and in-memory refresh stores keep nullable `DeviceId`, `UserAgent`, and `FamilyId`. `RotateAsync` keeps the family id and returns the refresh token that is current after the call. Rotation is atomic: Redis uses a compare-and-set script, and the in-memory store holds its gate for the whole rotation. Presenting a rotated token again inside `RefreshTokens:ReuseLeewaySeconds` (default 30) returns the child already issued and does not revoke the family. Outside that window, reuse revokes the whole family and writes a security log. A stored device id that does not match the presented token is rejected. `RevokeAllForUserAsync` and `ListActiveAsync` are implemented by those two stores. The SQL Server store is unchanged until its mapping is approved; the new interface methods throw `NotSupportedException` there.

Redis keys are literal: `auth:refresh:{token}`, `auth:refresh-user:{userId}`, `auth:refresh-family:{familyId}`, and `auth:refresh-rotated:{token}`. No prefix is added.

## Credentials and trusted devices

`Kootam.Authentication.Credentials` checks passwords and decides when OTP is still required. The application stores the hash through `IPasswordHashStore` and hashes with `IPasswordHasherService`.

Register `AddInMemoryCaching` or `AddRedisCaching`, then `AddKootamCredentials`. `AddInMemoryTrustedDevices` and `AddRedisTrustedDevices` register the same cache-backed `ITrustedDeviceStore`.

`SetPasswordAsync` consumes a one-time `IOtpGrantStore` grant. Call `GrantAsync` after a verified OTP. `VerifyAsync` locks the user after `Credentials:MaxFailedAttempts` (default 5) for `LockoutMinutes` (default 15). Minimum length is 8.

`DefaultLoginPolicy` returns `PasswordAllowed` only when the account has completed OTP, the device is trusted, and the password and phone were not changed recently. Otherwise it returns `Otp`.

The sample is `Extensions/Authentication/Kootam.Authentication.Credentials/src/Kootam.Authentication.Credentials.Sample`.

## Sign In / Sign Out

```csharp
public class AuthController(IAuthenticationService<long> authService) : ControllerBase
{
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        // Validate credentials, generate token via ITokenGenerator
        var token = new IssuedToken<long> { /* ... */ };
        await authService.SignInAsync(token);
        return Ok();
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await authService.SignOutAsync();
        return Ok();
    }
}
```

---

## Full Example (JWT + Cookies)

```csharp
builder.Services.AddScoped<IUserClaimsMapper<AppUser>, AppUserClaimsMapper>();
builder.Services.AddScoped<IUserInfoService, AppUserInfoService>();

builder.Services
    .AddKootamAuthentication("AppScheme")
    .UseCookies()
    .AddJwt(builder.Configuration);

builder.Services.AddRefreshTokenSql();   // or AddRefreshTokenRedis()
builder.Services.AddCurrentUser();
```

---

## Agent Rules

- Always chain transport **before** JWT: `.AddKootamAuthentication(...).UseCookies().AddJwt(...)`.
- Never hardcode JWT secrets — use configuration / secrets manager.
- Use `IUserClaimsMapper<TUser>` for claim mapping; do not manually build `ClaimsPrincipal` in controllers.
- Pick one refresh-token backend (SQL or Redis), not both.
- Protect endpoints with `[Authorize]` after `app.UseAuthentication(); app.UseAuthorization();`.

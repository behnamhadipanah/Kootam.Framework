# Kootam Extensions — Documentation

Reference for **backend developers** and **AI agents** implementing services with Kootam extension class libraries.

Each extension is a standalone NuGet package under `Extensions/`. Abstractions define contracts; implementation packages provide DI registration and adapters. Sample projects (`*.Sample`) demonstrate real usage.

---

## Package Map

| Area | Abstraction | Implementations | Doc |
|------|-------------|-----------------|-----|
| CQRS | `Kootam.Cqrs.Abstractions` | `Kootam.Cqrs` | [cqrs.md](./cqrs.md) |
| Authentication | `Kootam.Authentication.Abstractions` | `Kootam.Authentication`, `.Jwt`, `.SqlServer`, `.Redis`, `.InMemory`, `.SignIn`, `.Credentials` | [authentication.md](./authentication.md), [sign-in.md](./sign-in.md) |
| Send | `Kootam.Email.Abstractions`, `Kootam.Sms.Abstractions`, `Kootam.Push.Abstractions` | `Kootam.Email`, `Kootam.Sms`, `Kootam.Push.Fcm` | [email.md](./email.md), [sms.md](./sms.md), [push.md](./push.md) |
| Caching | `Kootam.Caching.Abstractions` | `Kootam.Caching.InMemory`, `.Redis`, `.Sql` | [caching.md](./caching.md) |
| Auto Mapping | `Kootam.AutoMap.Abstractions` | `Kootam.AutoMap.AutoMapper`, `Kootam.AutoMap.Mapster` | [automap.md](./automap.md) |
| Message Broker | `Kootam.MessageBroker.Abstractions` | `Kootam.MessageBroker.RabbitMQ`, `.Kafka`, `.AzureServiceBus` | [message-broker.md](./message-broker.md) |
| Outbox | — | `Kootam.Outbox` | [outbox.md](./outbox.md) |
| Jobs | `Kootam.Jobs.Abstractions` | `Kootam.Jobs` | [jobs.md](./jobs.md) |
| Modules | — | `Kootam.Modules` | [modules.md](./modules.md) |
| Postgres | — | `Kootam.Persistence.Postgres` | [postgres.md](./postgres.md) |
| Payments | — | `Kootam.Payments.Flonixo` | [flonixo.md](./flonixo.md) |
| Translation | `Kootam.Translator.Abstractions` | `Kootam.Translator.Json`, `Kootam.Translator.Database` | [translator.md](./translator.md) |
| User Management | `Kootam.UserManagement.Abstractions` | `Kootam.UserManagement` | [user-management.md](./user-management.md) |
| Shared contracts | `Kootam.Abstractions/*` | — | [abstractions.md](./abstractions.md) |

---

## Folder Layout

```
Extensions/
├── Kootam.Abstractions/     # Shared interfaces (no implementation)
├── Cqrs/
├── Authentication/
├── Send/
│   ├── Email/
│   └── Sms/
├── Chaching/                # Note: folder name uses "Chaching"
├── AutoMap/
├── MessageBroker/
├── Jobs/
├── Modules/
├── Payments/               # Flonixo merchant API client
├── Translator/
├── UserManagement/
├── Serializers/             # Work in progress
└── docs/                    # This documentation
```

Each extension follows a common structure:

```
{ExtensionName}/
├── src/
│   ├── {PackageName}/           # Class library
│   └── {PackageName}.Sample/    # Reference host app
├── {PackageName}.sln
└── pack.ps1
```

---

## Quick Start (Any Extension)

1. **Pack** extensions locally (if not on a remote feed):

   ```powershell
   .\script\win\dotnet_pack.bat 1.2.0      # Linux: ./script/linux/dotnet_pack.sh 1.2.0
   ```

2. **Reference** the abstraction + one implementation in your service project.

3. **Register** via the extension's `Add*` / `Use*` method in `Program.cs`.

4. **Consult** the matching `*.Sample` project before writing new integration code.

---

## Choosing an Implementation

| Need | Recommended package |
|------|---------------------|
| Commands & queries with validation | `Kootam.Cqrs` |
| Cookie / header JWT auth | `Kootam.Authentication` + `Kootam.Authentication.Jwt` |
| Contact OTP and external sign-in | `Kootam.Authentication.SignIn`. The host adds Kootam email and SMS when those channels are enabled. |
| Branded email | `Kootam.Email` |
| SMS | `Kootam.Sms` |
| Push notifications | `Kootam.Push.Fcm` |
| Refresh tokens in SQL Server | `Kootam.Authentication.SqlServer` |
| Refresh tokens in Redis | `Kootam.Authentication.Redis` |
| Dev/test caching | `Kootam.Caching.InMemory` |
| Production distributed cache | `Kootam.Caching.Redis` |
| Object mapping (performance) | `Kootam.AutoMap.Mapster` |
| Object mapping (convention) | `Kootam.AutoMap.AutoMapper` |
| Event-driven messaging | `Kootam.MessageBroker.RabbitMQ` |
| In-process recurring jobs | `Kootam.Jobs` |
| One schema per module | `Kootam.Modules` |
| PostgreSQL EF Core | `Kootam.Persistence.Postgres` |
| Static JSON translations | `Kootam.Translator.Json` |
| Database-driven i18n | `Kootam.Translator.Database` |

---

## Agent Guidelines

When adding or modifying extension usage in a backend service:

- Reference **abstractions** in Application layer; reference **implementations** only in Infrastructure or `Program.cs`.
- Pick **one implementation per abstraction** (e.g. one cache backend, one mapper).
- Copy patterns from the relevant `*.Sample` project — do not invent new DI registration shapes.
- Use the extension's `Result<T>`, `ICacheStore`, `IMessagePublisher`, etc. — do not wrap with custom abstractions unless the service already does.
- Check `nuget.config` — local packages come from `./nugets`.

---

## Related

- [Root README](../../README.md) — Core framework (Domain, Infrastructure, Presentations)
- Pack scripts: `script/win/dotnet_pack.bat`, `script/linux/dotnet_pack.sh` ([script/README.md](../../script/README.md))

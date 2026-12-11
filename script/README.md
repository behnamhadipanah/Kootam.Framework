# Packing the Kootam NuGet packages

Every library project in this repository is published as a NuGet package into
the local feed `<repo>/nugets`. Kootam projects never reference each other by
path: a project that needs another Kootam library installs it as a package
(`<PackageReference Include="Kootam.X" Version="$(KootamVersion)" />`), and
`nuget.config` maps every `Kootam.*` package to the `nugets` folder.

Sample projects (`*.Sample`) and test projects (`*.UnitTest`, `*.Tests`,
anything under `tests/`) are never packed. They may keep a `ProjectReference`
to the library of their own solution, so they always test the current source;
every other Kootam library they use comes in as a package.

## Usage

The version is passed on the command line. It becomes the version of every
package and of every `Kootam.*` dependency inside them.

Windows:

```bat
script\pack-nugets.bat 1.2.0
script\pack-nugets.bat 1.2.0 -DryRun
```

Linux / macOS:

```bash
./script/pack-nugets.sh 1.2.0
./script/pack-nugets.sh 1.2.0 --dry-run
```

`-DryRun` / `--dry-run` only prints the pack order.

What a run does:

1. Finds every `*.csproj` that is not a sample or test project.
2. Reads its `Kootam.*` `PackageReference`s (and any leftover `ProjectReference`)
   and sorts the projects so each package is packed after the packages it
   depends on. A circular dependency stops the run.
3. For each project, in that order: removes the old `.nupkg` of this version
   from `nugets` and from the NuGet global cache, then runs
   `dotnet pack -c Release -o nugets --force -p:KootamVersion=<version>`.
   The restore inside the pack picks up the packages created a moment earlier.
   The first failure stops the run, because its dependents could not restore.
4. Sets the default `KootamVersion` in `Directory.Build.props` to the new
   version, so builds from the IDE restore the packages just created.

The order is computed on every run, so a new project or a new reference needs
no change to the scripts.

## Current dependency order

Packages on the same level do not depend on each other.

| Level | Package | Depends on |
|-------|---------|------------|
| 0 | `Kootam.Authentication.Abstractions` | - |
| 0 | `Kootam.AutoMap.Abstractions` | - |
| 0 | `Kootam.Caching.Abstractions` | - |
| 0 | `Kootam.Cqrs.Abstractions` | - |
| 0 | `Kootam.DependencyInjection.Abstractions` | - |
| 0 | `Kootam.Email.Abstractions` | - |
| 0 | `Kootam.Framework.Domain` | - |
| 0 | `Kootam.Framework.Utilities` | - |
| 0 | `Kootam.Framework.Utilities.Tools` | - |
| 0 | `Kootam.Jobs.Abstractions` | - |
| 0 | `Kootam.MessageBroker.Abstractions` | - |
| 0 | `Kootam.Persistence.Postgres` | - |
| 0 | `Kootam.Push.Abstractions` | - |
| 0 | `Kootam.Serializers.Abstractions` | - |
| 0 | `Kootam.Sms.Abstractions` | - |
| 0 | `Kootam.Translator.Abstractions` | - |
| 0 | `Kootam.UserManagement.Abstractions` | - |
| 0 | `Kootam.Utilities.OpenTelemetry` | - |
| 0 | `Kootam.Utilities.ScalarRegistration` | - |
| 1 | `Kootam.Authentication` | `Kootam.Authentication.Abstractions` |
| 1 | `Kootam.Authentication.Credentials` | `Kootam.Authentication.Abstractions`, `Kootam.Caching.Abstractions` |
| 1 | `Kootam.Authentication.InMemory` | `Kootam.Authentication.Abstractions` |
| 1 | `Kootam.Authentication.SignIn` | `Kootam.Authentication.Abstractions`, `Kootam.Caching.Abstractions`, `Kootam.Email.Abstractions`, `Kootam.Sms.Abstractions` |
| 1 | `Kootam.Authentication.SqlServer` | `Kootam.Authentication.Abstractions` |
| 1 | `Kootam.AutoMap.AutoMapper` | `Kootam.AutoMap.Abstractions` |
| 1 | `Kootam.AutoMap.Mapster` | `Kootam.AutoMap.Abstractions` |
| 1 | `Kootam.Caching.InMemory` | `Kootam.Caching.Abstractions` |
| 1 | `Kootam.Caching.Redis` | `Kootam.Caching.Abstractions` |
| 1 | `Kootam.Caching.Sql` | `Kootam.Caching.Abstractions` |
| 1 | `Kootam.Cqrs` | `Kootam.Cqrs.Abstractions` |
| 1 | `Kootam.Email` | `Kootam.Email.Abstractions` |
| 1 | `Kootam.Framework.Abstractions` | `Kootam.Cqrs.Abstractions` |
| 1 | `Kootam.Framework.Application` | `Kootam.Cqrs.Abstractions`, `Kootam.Framework.Domain` |
| 1 | `Kootam.Jobs` | `Kootam.Jobs.Abstractions` |
| 1 | `Kootam.MessageBroker.AzureServiceBus` | `Kootam.MessageBroker.Abstractions` |
| 1 | `Kootam.MessageBroker.Kafka` | `Kootam.MessageBroker.Abstractions` |
| 1 | `Kootam.MessageBroker.RabbitMQ` | `Kootam.MessageBroker.Abstractions` |
| 1 | `Kootam.Outbox` | `Kootam.MessageBroker.Abstractions` |
| 1 | `Kootam.Push.Fcm` | `Kootam.Push.Abstractions` |
| 1 | `Kootam.Sms` | `Kootam.Sms.Abstractions` |
| 1 | `Kootam.Translator.Database` | `Kootam.Translator.Abstractions` |
| 1 | `Kootam.Translator.Json` | `Kootam.Translator.Abstractions` |
| 1 | `Kootam.UserManagement` | `Kootam.UserManagement.Abstractions` |
| 1 | `Kootam.Utilities.SerilogRegistration` | `Kootam.UserManagement.Abstractions` |
| 2 | `Kootam.Authentication.Jwt` | `Kootam.Authentication`, `Kootam.Authentication.Abstractions` |
| 2 | `Kootam.Authentication.Redis` | `Kootam.Authentication`, `Kootam.Authentication.Abstractions`, `Kootam.Caching.Redis` |
| 2 | `Kootam.Framework.Infrastructure` | `Kootam.Framework.Abstractions`, `Kootam.Framework.Domain`, `Kootam.Framework.Utilities`, `Kootam.UserManagement.Abstractions` |
| 2 | `Kootam.Framework.Presentations` | `Kootam.Authentication.Abstractions`, `Kootam.Cqrs.Abstractions`, `Kootam.Framework.Application`, `Kootam.Framework.Utilities` |
| 3 | `Kootam.Modules` | `Kootam.Framework.Infrastructure` |

So, for example, `Kootam.Caching.Abstractions` is packed before
`Kootam.Caching.Redis`, which is packed before `Kootam.Authentication.Redis`.
This table is a snapshot; `--dry-run` always shows the order of the current code.

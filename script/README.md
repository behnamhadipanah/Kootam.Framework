# Building and packing the Kootam NuGet packages

Every library project in this repository is published as a NuGet package into
the local feed `<repo>/nugets`. Kootam projects never reference each other by
path: a project that needs another Kootam library installs it as a package
(`<PackageReference Include="Kootam.X" Version="$(KootamVersion)" />`), and
`nuget.config` maps every `Kootam.*` package to the `nugets` folder.

Sample projects (`*.Sample`) and test projects (`*.UnitTest`, `*.Tests`,
anything under `tests/`) are never built or packed by these scripts. They may
keep a `ProjectReference` to the library of their own solution, so they always
test the current source; every other Kootam library they use comes in as a
package.

## Layout

```
script/
├── common/
│   ├── kootam-projects.sh    # shared by the Linux scripts: finds projects, computes the order
│   └── kootam-projects.ps1   # same logic for the Windows scripts
├── linux/
│   ├── dotnet_pack.sh
│   └── dotnet_build.sh
└── win/
    ├── dotnet_pack.bat       # runs dotnet_pack.ps1
    ├── dotnet_pack.ps1
    ├── dotnet_build.bat      # runs dotnet_build.ps1
    └── dotnet_build.ps1
```

Both commands use the same dependency order, computed on every run from the
project files, so a new project or a new reference needs no change to the
scripts. Keep `kootam-projects.sh` and `kootam-projects.ps1` equivalent.

## dotnet_pack: create the packages

The version is passed on the command line. It becomes the version of every
package and of every `Kootam.*` dependency inside them.

```bat
script\win\dotnet_pack.bat 1.2.0
script\win\dotnet_pack.bat 1.2.0 -DryRun
```

```bash
./script/linux/dotnet_pack.sh 1.2.0
./script/linux/dotnet_pack.sh 1.2.0 --dry-run
```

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

## dotnet_build: build in dependency order

Builds the same projects in the same order with
`dotnet build -c Release -p:KootamVersion=<version>`, and stops at the first
failure. The version is optional and defaults to the `KootamVersion` in
`Directory.Build.props`.

The `Kootam.*` dependencies are restored from `nugets`. When `nugets` has no
package of that version for a project yet (for example on a fresh clone), the
build packs the project there right after building it, so the projects that
depend on it can restore it. A clean clone therefore builds with no earlier
`dotnet_pack` run. Packages that already exist are left as they are; run
`dotnet_pack` to recreate them from the current code.

```bat
script\win\dotnet_build.bat
script\win\dotnet_build.bat 1.2.0
script\win\dotnet_build.bat -DryRun
```

```bash
./script/linux/dotnet_build.sh
./script/linux/dotnet_build.sh 1.2.0
./script/linux/dotnet_build.sh --dry-run
```

`-DryRun` / `--dry-run` only prints the order.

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

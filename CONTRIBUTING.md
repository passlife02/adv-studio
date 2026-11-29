# Contributing

Thanks for taking a look at ADV Studio Native.

## Before you start

- Open an issue for large features or behaviour changes so the design can be discussed first.
- Keep pull requests focused; avoid unrelated formatting churn.
- Do not commit API keys, tokens, private assets, `third_party/`, build outputs or local `saves/`.

## Development setup

Requirements:

- Windows 10/11
- .NET 8 SDK
- WPF workload (included in the Windows .NET SDK)

Build from the repository root:

```powershell
$env:DOTNET_CLI_HOME="$pwd\.dotnet"
$env:NUGET_PACKAGES="$pwd\.nuget"
dotnet build native\AdvCore\AdvCore.csproj -c Release
dotnet build native\AdvRuntime\AdvRuntime.csproj -c Release
dotnet build native\AdvStudio\AdvStudio.csproj -c Release
```

`AdvStudio` / `AdvPlayer` 通过 `HintPath` 引用 Release 目录里的 `AdvCore.dll` / `AdvRuntime.dll`，所以先构建前两个库。

Run the Studio:

```powershell
.\ADVStudio.exe
```

The release binaries are generated locally and ignored by Git. See `native/build-singlefile.ps1` for packaging details.

## Project layout

```text
native/AdvCore/     script compiler, project store, build/export
native/AdvRuntime/  WPF ADV player control
native/AdvStudio/   editor application
native/AdvPlayer/   standalone player
docs/               screenshots and user/technical docs
projects/           sample projects (sources only)
```

## Pull requests

- Describe the user-visible change and the files touched.
- Include manual verification steps.
- Add or update docs when behaviour changes.
- Keep `story.adv` and sample project data intact unless the change specifically requires it.

## Reporting bugs

Use GitHub Issues and include:

- Windows version and .NET version
- exact steps to reproduce
- expected vs actual behaviour
- relevant log/error text
- a minimal sample project when possible

## License

By contributing, you agree that your contributions are licensed under the MIT License in `LICENSE`.

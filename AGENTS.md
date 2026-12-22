# Shared Agent Instructions

This file is the canonical instruction source for Codex, Claude Code, and GitHub Copilot CLI.

## Maintenance

- Keep this file synchronized with the repository's verified behavior.
- Update this file in the same change when build commands, validation steps, architecture constraints, workflows, or conventions change.
- Remove obsolete instructions instead of appending corrections.
- Record only durable facts that are not obvious from the codebase.
- Replace an `OPEN` entry as soon as the decision is made or the fact becomes verifiable.
- Tool-specific instruction files contain only a pointer to this file and genuine tool-specific exceptions.

## First-use onboarding

If any `[TO FILL]` entry remains, complete this onboarding before implementing the user's first task:

1. Inspect the repository and determine every project fact that can be verified from existing files and commands.
2. Do not ask the user for information that can be discovered reliably from the repository.
3. Briefly present the discovered facts, then ask guided questions only for the remaining decisions or unknowns.
4. Ask one focused question or one closely related group of no more than three questions at a time. Explain why each answer matters and offer a recommended option when useful while allowing a free-form answer.
5. Cover the remaining topics in the order of the project facts list: purpose and scope, languages, runtimes and platforms, GUI, build and validation commands, environment requirements, then entry points, architecture, and generated-file constraints.
6. After the user answers, replace the applicable placeholders with concise verified facts, remove entries that do not apply, and record unresolved decisions explicitly as `OPEN` rather than inventing an answer.
7. Summarize what was written to this file, then continue with the user's original task.

If the user cannot be asked (non-interactive run, CI, issue-driven agent, subagent), fill every verifiable fact, mark the rest `OPEN`, and proceed with the task.

## Communication

- Respond to the user in the language the user writes in, including onboarding questions.
- Project artifacts stay in English as defined below.

## Implementation

- Implement only what the current requirement needs.
- Prefer editing existing code over adding files, layers, helpers, or abstractions.
- Use the standard library and existing dependencies before writing custom implementations.
- Do not add speculative extension points, configuration, parameters, or abstractions.
- Add a dependency only when it provides a concrete benefit and does not duplicate existing functionality.
- Preserve validation, security, accessibility, error handling, and data-integrity safeguards.

## Language and comments

- Use English for source code, identifiers, comments, tests, documentation, logs, and commit messages.
- Comments explain why a decision, constraint, workaround, or non-obvious trade-off exists.
- Do not comment what readable code already expresses.
- Prefer clear naming and small functions over explanatory comments.

## Git

- Commit coherent, verified units of work such as a finished feature, fix, or refactoring step, not every individual edit.
- Group related changes into one commit; keep unrelated changes in separate commits.
- Keep commit messages limited to change- and process-related content.
- Never add AI attribution or co-author trailers such as `Co-Authored-By: Copilot`, Claude, Codex, or similar, in commits or pull requests.

## GUI applications

Apply this section when the project has or adds a graphical user interface.

Required features:

- Versioning: one single source for the version number (Semantic Versioning), shown in the UI and embedded in build artifacts.
- About dialog: application name, version, copyright, license, and credits for every third-party library with its license.
- Auto-update: check for updates over HTTPS, verify the update's signature or checksum before installing, let the user postpone or disable automatic checks, and never lose unsaved data during an update.

Design:

- Plan the layout, navigation, and main user flows before implementing screens.
- Follow the platform's current design system: Fluent 2 on Windows, Apple Human Interface Guidelines on macOS and iOS, Material 3 on Android and where no platform system applies.
- Use native or toolkit-standard controls instead of custom widgets.
- Use a consistent spacing grid (multiples of 4 or 8 px), a limited type scale, and the system font unless the brand requires otherwise.
- Support light and dark mode and follow the system setting by default.
- Keep a clear visual hierarchy: one primary action per view, secondary actions visually subordinate, generous whitespace instead of borders and boxes.
- Design empty, loading, and error states; errors say what happened and what the user can do.
- Keep the UI responsive: run long operations in the background with progress indication and cancellation.
- Prefer undo over confirmation dialogs for reversible actions.
- Adapt to window sizes and display scaling (high DPI) without clipping or overlapping content.
- Accessibility: meet WCAG 2.2 AA contrast, provide full keyboard navigation with visible focus, label controls for screen readers, and respect reduced-motion settings.
- Keep animations short and purposeful.
- Keep user-facing strings out of code logic so they can be localized.
- Remember window size, position, and user preferences between sessions.

## Working method

- Inspect the relevant implementation and existing conventions before editing.
- Search for an existing implementation before creating a new one.
- Make the smallest coherent change that fully satisfies the request.
- Preserve unrelated user changes.
- Do not perform unrelated refactoring during a focused change.
- Ask before destructive, irreversible, security-sensitive, or materially out-of-scope actions.

## Verification

- Run the narrowest relevant test, build, lint, format, or executable check after the last change.
- Add or update tests for non-trivial behavior changes and bug fixes.
- Do not claim success without current verification evidence.
- Report what was verified and what could not be verified.
- Distinguish product failures from environment, permission, network, and tooling failures.

## Security

- Never commit, print, store, or document secrets, tokens, credentials, or private keys.
- Validate data at user, file, environment, process, and network boundaries.
- Preserve authentication, authorization, escaping, permission checks, and safe defaults.
- Do not weaken security controls to make tests or local execution pass.

## Project facts

- Purpose and scope: Torray, a Windows tray flyout that manages a remote Transmission daemon over RPC. `REQUIREMENTS.md` is the spec; implement its milestones (section 10) in order. The spec's working title "Transmission Flyout" is replaced by "Torray" everywhere.
- License: MIT, copyright Diddlik. Repository: https://github.com/Diddlik/Torray.
- Primary languages and runtimes: C# on .NET 10. `Torray.Domain` and `Torray.Application` target `net10.0`; everything else targets `net10.0-windows` (DPAPI, WPF).
- Transmission RPC: own client in `Torray.Infrastructure` (no third-party RPC library), supporting Transmission 4.0+. It probes with the legacy protocol and switches to JSON-RPC 2.0 when `rpc_version_semver` is 6.0.0 or higher (Transmission 4.1+). Build request bodies with `JsonObject`, not reflection serialization. Argument names are not uniformly camelCase in the legacy dialect: `torrent-add` takes `download-dir` while `torrent-get` returns `downloadDir`; check each new argument against a 4.0 server. Verified against linuxserver/transmission 4.0.6 and 4.1.3. In those containers the daemon runs as user `abc`; test fixtures created with `docker exec` must be `chown abc:abc`, otherwise delete-local-data silently leaves them on disk. Destructive tests use generated fixtures only.
- Platform-specific constraints: Windows 11 x64 primary. No admin rights needed at runtime. App data under `%LOCALAPPDATA%\Torray\`.
- GUI toolkit, update mechanism, and distribution: WPF with the built-in Fluent theme (`ThemeMode="System"`, experimental warning WPF0001 suppressed), CommunityToolkit.Mvvm, and the WinForms `NotifyIcon` for the tray. Velopack provides the installer and auto-update from GitHub Releases (`UpdateService`: daily check when enabled, manual check in Settings, "Restart to update" in the flyout, otherwise applied silently on exit). `VelopackApp.Build().Run()` must stay the first call in `Program.Main`; it also removes the autostart Run key on uninstall. `app.manifest` declares PerMonitorV2 DPI awareness; flyout placement works in physical pixels of the monitor under the cursor. The global hotkey uses `RegisterHotKey` on a message-only window (`GlobalHotkey`); notifications are `NotifyIcon` balloon tips, which Windows shows as native notifications.
- Releases: push a SemVer tag `vX.Y.Z`; `.github/workflows/release.yml` extracts the version from the tag, passes it to `./scripts/pack.ps1 -KeepReleases -Version <version>` (which passes `-p:Version=<version>` to `dotnet publish` and `--packVersion <version>` to `vpk pack`), packs with deltas, and publishes the GitHub release that installed apps update from. `.github/workflows/build.yml` builds, tests, and checks formatting on pushes and pull requests.
- Release notes: Every change users can notice adds a release note in the same change: `release-notes/<issue id>.md` (for work without a ticket, a short descriptive name), one bullet per line, in English. Say what the user notices, not how it was built, and never copy the ticket text. A change users do not notice (tests, refactoring, CI) gets no file. Leave released files in place: `scripts/release-notes.ps1` publishes only the files added since the previous `v*` tag as the GitHub release body.
- Version: derived from the pushed `vX.Y.Z` tag in CI releases; `Directory.Build.props` (`<Version>`) provides the default version for local builds.
- Build command: `dotnet build Torray.slnx`
- Test command: `dotnet test Torray.slnx` (xUnit v3)
- Lint and format command: `dotnet format Torray.slnx --verify-no-changes`
- Local run command: `dotnet run --project src/Torray.App`
- Installer command: `./scripts/pack.ps1` (vpk as a local dotnet tool, output in `artifacts/releases`). It installs to `%LOCALAPPDATA%\TorrayApp`. That folder must never be the data folder `%LOCALAPPDATA%\Torray`, because uninstalling deletes the install folder. The vpk tool version must match the `Velopack` package version.
- Required environment: Windows, .NET 10 SDK.
- Important entry points: `src/Torray.App/Program.cs` (Velopack hook, single instance, host), `src/Torray.App/App.xaml.cs` (tray and flyout).
- Architecture constraints: layered as in `REQUIREMENTS.md` section 7 with a `Torray.` prefix. Domain has no dependencies. Infrastructure implements Domain interfaces. App composes everything with `Microsoft.Extensions.Hosting`. `Torray.Application` holds `TorrentService` (refresh loop and commands), `WatchFolderService` (watch folders; the scan is the only place that decides, file system events only wake it), input validation, and display formatting; it targets `net10.0`. Inside `Torray.App`, write `System.Windows.Application` fully qualified, because the `Torray.Application` namespace shadows it. User-facing strings live in `src/Torray.App/Resources/Strings.xaml`. Server profiles are `AppSettings.Connections` with `ActiveConnectionId`; `JsonSettingsStore` migrates the pre-0.6.0 single `Connection` on load. Switching servers or opening settings dialogs is blocked while any dialog is open (`App.IsBusy`), so a pending remove can never run against a different server.
- Generated files: `bin/` and `obj/`. `src/Torray.App/Assets/Torray.ico` is rendered from `Torray.svg`; the command is in `Torray.App.csproj`.
- Files or directories not to edit manually: none.

## Definition of done

A change is complete when:

- The requested behavior is implemented.
- Relevant verification passes after the final edit.
- Appropriate error paths and edge cases are handled.
- Documentation and this file reflect changed behavior or workflows.
- No unrelated files, abstractions, or dependencies were introduced.
- Remaining limitations and unverified points are stated clearly.

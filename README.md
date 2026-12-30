# Recordum

> *Record your existence.*

Recordum is an **open-source, offline-first habit editor** for Windows, Linux and Android. It rejects the reductive
*done / not-done* model: it is built for people tracking chronic health, training, writing, abstinence, and anything else that
doesn't fit a checkbox.

Habits come in **five composable types** — *action*, *counter*, *abstinence*, *journal*, *state* — and nest into groups, so complex
needs are expressed by *composing simple habits* rather than by bloating a single habit with options.

Everything you record stays on your device, in an encrypted database. No account, no server, no gamification.

> **Not released yet.** Version 1.0 is being finished: there is nothing to download, only the source. See
> [Project status](#project-status).

---

## What it does

- **Home** — every habit in one list with its last days; record with one click, for today or for another day.
- **The screen of a habit** — figures, a map of the days, history, charts, notes and every setting, in columns that open side by side.
- **Groups with a goal of their own** — choose which habits count and how many a day asks for: "at least 2 of 3".
- **Journal** — Markdown with tags, photos and earlier versions, from a column up to the full screen.
- **Statistics** — charts of your own, with several habits together.
- **Backup, restore and export** — encrypted backups; PDF, web page, Markdown, CSV and JSON for everything else.
- **Sync without a server** — devices exchange encrypted files through a folder you already keep in step
  ([format](docs/formats/sync-file.md)); on the computer it is built and being tried out, on the phone it comes later.
- English and Italian, light and dark; every command has a key or a place in the tab order, and a name for screen readers.

The phone records, writes the journal and makes backups; it does not show statistics or export yet.

---

## Principles (non-negotiable)

1. **Offline-first.** Your data lives on your device. Sync is optional and goes through a cloud folder of yours — the app will never
   depend on a server of ours.
2. **No mandatory account.**
3. **Privacy by default.** AI is off on first run. Nothing leaves the device without informed consent.
4. **Complexity through composition**, not through options piled onto one habit.
5. **Depth without intimidation.** Basic use in 30 seconds; the rest is there but stays out of the way (progressive disclosure).
6. **Open source.** No paywall on core features.
7. **English-first.** All user-facing strings live in `.resx` (English first, then Italian).
8. **A template is a saved composition.** What a template does you can do yourself, and whatever you compose can become a template.

---

## Tech stack

| Area | Technology |
|---|---|
| Language / runtime | C# / .NET 10 |
| Interface | [Avalonia 12](https://avaloniaui.net/) + [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet), one library shared by desktop and phone |
| Persistence | EF Core 10 + SQLite, encrypted by [SQLite3 Multiple Ciphers](https://utelle.github.io/SQLite3MultipleCiphers/) in the SQLCipher 4 format |
| Markdown editor | [AvaloniaEdit](https://github.com/AvaloniaUI/AvaloniaEdit) |
| Charts | our own geometry (`Recordum.Plugins.ChartEngine`), drawn with Avalonia |
| PDF export | [QuestPDF](https://www.questpdf.com/) |
| Tests | xUnit + FluentAssertions, Avalonia headless for the interface |

The database is **encrypted at rest**. Its key always comes from an `IDbKeyProvider` and is never hardcoded: DPAPI on Windows, a
passphrase (Argon2id) elsewhere, which the system keyring can remember. A lost passphrase means lost data.

---

## Solution layout

See [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) for the full picture.

| Project | Responsibility |
|---|---|
| **Recordum.Core** | Domain models and abstractions. Pure C#, zero UI/EF dependencies. |
| **Recordum.Data** | EF Core context, migrations, services, queries, backup, export data, sync. |
| **Recordum.Plugins.Contracts**, **.Plugins** | Plugin contracts and the in-process host. |
| **Recordum.Plugins.ChartEngine**, **.ExportEngine** | First-party plugins: chart geometry, and PDF / HTML / Markdown / CSV / JSON documents. |
| **Recordum.Presentation** | ViewModels, strings and bootstrap. `net10.0`, no UI types: the compiler enforces it. |
| **Recordum.UI** | The Avalonia library: views, themes, and the phone's frame under `Phone/`. |
| **Recordum.Desktop** | The head for Windows and Linux. |
| **Recordum.Android** | The head for Android 11 and later. Not in `Recordum.slnx`: it needs the Android workload. |

Tests live under `tests/`, one project per library.

---

## Getting started

**Prerequisites:** the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows or Linux. (macOS builds and runs the tests, but it
is not a supported target.)

```bash
# Build
dotnet build Recordum.slnx

# Run with demo data, in a throwaway folder
dotnet run --project src/Recordum.Desktop -- --data-dir /tmp/recordum-demo --seed-demo

# Test (on Linux and macOS leave out what needs Windows)
dotnet test tests/Recordum.Presentation.Tests
dotnet test tests/Recordum.Data.Tests --filter "Category!=WindowsOnly"
```

Without `--data-dir` the app uses your own folder: `%LocalAppData%\Recordum` on Windows, `~/.local/share/Recordum` on Linux.

On Linux, `scripts/install-linux.sh` installs a release build of `main` with its menu entry. The Android app needs
`dotnet workload install android` and a JDK 21: `dotnet build src/Recordum.Android/Recordum.Android.csproj -c Release`.

---

## Project status

Recordum is **on its way to version 1.0**. The features above are built and covered by tests; what is left is trying them on real screens,
living with the app every day for a few weeks, packages, and a first-run introduction. Reminders and AI are not there yet, and the app
doesn't show what it doesn't have.

The road ahead is in [`docs/ROADMAP.md`](docs/ROADMAP.md), the known issues in [`docs/phase-4-issues.md`](docs/phase-4-issues.md), what
happened so far in [`docs/MILESTONES.md`](docs/MILESTONES.md).

---

## Documentation

Most of it is in Italian, the author's language; `ARCHITECTURE.md` is in English.

- [`docs/PRODUCT.md`](docs/PRODUCT.md) — why Recordum exists and who it is for.
- [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) — how the pieces fit together (start here to read the code).
- [`docs/GLOSSARY.md`](docs/GLOSSARY.md) — the words of the interface, in both languages.
- [`CLAUDE.md`](CLAUDE.md) — invariants, conventions and the traps already paid for.
- [`docs/`](docs/README.md) — index of everything else: how each part works today (`docs/manuali/`), open plans and specs
  (`docs/superpowers/`), the plugin API (`docs/plugin-api.md`), design mockups (`docs/design/`), and where the archive is.

---

## Contributing

- **MVVM** with `CommunityToolkit.Mvvm`: ViewModels live in `Recordum.Presentation` and never touch a UI type.
- **Dependency injection everywhere**; never read the clock statically — inject `IClock`.
- **User-facing strings** go in `.resx` (English first, then Italian), with the words of the glossary — never hardcoded.
- **Cascade rules and indexes** are always declared explicitly in Fluent API, never left to EF defaults.
- **Tests** come with every behavioral change, and a regression test is seen failing on the broken code.
- EF migrations: `dotnet ef migrations add <Name> --project src/Recordum.Data --startup-project src/Recordum.Data`. Never hand-edit the
  generated `*.Designer.cs` / `*ModelSnapshot.cs` files.

---

## License

Recordum is released under the **MIT License** — SPDX `MIT`. See [`LICENSE`](LICENSE). You may use, copy, modify, and distribute the
software freely, provided the copyright notice and permission notice are kept; it comes with no warranty. The components it ships
with keep their own licenses: [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).

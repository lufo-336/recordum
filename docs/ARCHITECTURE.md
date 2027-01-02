# Architecture

This document explains how Recordum is put together, for someone reading the codebase for the first
time. It complements [`../CLAUDE.md`](../CLAUDE.md) (the dense invariants digest) with a narrative
overview.

## The big picture

Recordum is a layered .NET solution. The lower layers know nothing about the UI, so they can be
reused unchanged by any front-end (desktop, mobile, future web).

```
Recordum.Desktop ──┐       (Windows, Linux: Program, DesktopHead)
                   ├──► Recordum.UI ─────► Avalonia 12 UI library (Views, Phone/, AppStartup, IAppHead)
Recordum.Android ──┘       │               (ViewModels in Recordum.Presentation)
(net10.0-android APK:      │
 AndroidHead, Keystore)    ├──► Recordum.Data ────► EF Core + SQLite3MC (SQLCipher 4 format): DbContext, migrations, service impls
                           │        │
                           │        └──► Recordum.Core ─► domain models + abstractions (interfaces, IClock). Pure C#.
                           │
                           └──► Recordum.Plugins ─► plugin runtime (in-process host, event bus, extension points)
                                    │
                                    └──► Recordum.Plugins.Contracts ─► the stable plugin-facing surface. ─► Core
```

**Dependency rule:** dependencies point *downward* only. `Recordum.Core` has no dependency on EF,
the UI, or anything else — it is the shared vocabulary. `Recordum.Data` implements Core's service
interfaces against EF Core. `Recordum.UI` composes everything via dependency injection.

## Layer by layer

### Recordum.Core — the domain
Plain C# domain models and the abstractions everything else depends on. Two abstractions worth
knowing immediately:

- **`IClock`** — the *only* source of time. Nothing anywhere calls `DateTime.Now`/`UtcNow` directly;
  this keeps behavior deterministic and testable (tests inject a `FakeClock`).
- **Service interfaces** (`IHabitNodeService`, `ICompletionService`, `IAbstinenceService`, …) —
  implemented in `Recordum.Data`, consumed by ViewModels.
- **The bridge** (`Recordum.Core.Bridge`, `Recordum.Data/Bridge`) — temporary. Habits are moving from a fixed *type* to the
  elements they are made of (`Recordum.Core.Content`); until every screen is rewritten, today's screens see habits in their old shape,
  as copies that the bridge services translate to and from the real rows. Presentation and UI reach it through `BridgeAliases.cs`;
  new code never uses it, and `BridgeUsageGuardTests` only lets the number of lines that do go down.

### Recordum.Data — persistence
EF Core over SQLite, **encrypted in SQLCipher 4 format via SQLite3 Multiple Ciphers** (the format is declared
with every key in `Security/CipherPragmas`). Highlights:

- **`RecordumDbContext`** with Fluent configurations. All cascade rules and indexes are declared
  **explicitly** — never left to EF defaults.
- **Migrations** are the source of truth for the schema (currently **v3.0**, a single `InitialSchema`; data of 1.x and 2.x, from the trial versions, is refused and never touched). Add one with
  `dotnet ef migrations add <Name> --project src/Recordum.Data --startup-project src/Recordum.Data`,
  and verify the generated SQL against the schema docs before applying. The generated
  `*.Designer.cs` / `*ModelSnapshot.cs` files are **never** hand-edited (a repo hook enforces this).
- **`DatabaseUpdater`** applies them at startup, to a copy that replaces the database in a single rename once it is complete.
  The previous file stays in the backups folder (`pre-update-*`, the last two). When nothing is pending `MigrateAsync` is not
  called at all: EF writes a lock row on every call and waits for it forever, so a killed process would block every later start.
- **`TimestampInterceptor`** auto-populates `CreatedAt` / `UpdatedAt` / `UpdatedAtMs` (and plugin
  provenance) on save, so services don't set timestamps by hand.
- **Soft delete** is a global query filter on `HabitNode` (`DeletedAt == null`). Use
  `IgnoreQueryFilters()` for Trash / diagnostics.
- The **encryption key** comes from an injected `IDbKeyProvider` (DPAPI by default, opt-in Argon2id
  passphrase). Losing a passphrase means losing the data — there is no server-side recovery.
- **Units of measure**: `IUnitOfMeasureService` creates and corrects the user's own units, never the official ones; the form refuses
  a name already in the list. It has no delete: the foreign key forbids removing a unit in use, and through "Unisci" a delete
  would take the field and its values away on the other device.
- **Templates** store a composition as a JSON payload, format 3. `TemplatePayloadJson` (`Recordum.Core.Templates`) is the only
  reader and the only writer (`TemplateFormatGuardTests`); anything else, older or newer, is a `NotSupportedException` and the
  picker shows that template without offering it. `node` is a habit (`elements`, `blocks`, `rules`, `prefs`, `goal`) or a group
  (`children`, whose goal counts `habits` by position in tree order). Blocks are written once, with their real id: using a template
  finds the block already in the library **as it is now**, or brings it back. Loose elements get new ids every time. Units and
  scales are named by code; the user's own travel with their definition. `HabitTemplateService` makes the whole tree in one save.

#### `habit_node.ui_prefs_json` keys (per-node presentation prefs)

Serialized from `HabitUiPrefs` (`Recordum.Core.Models`) via `IHabitUiPrefsService`. NULL column
or absent key = fall back to the habit type's default. Governance: every key lives here.

| Key | Type | Meaning | Introduced |
|---|---|---|---|
| `keyFigure` | string | Home-row key figure id (per-type set) | Onda 2 |
| `strip` | enum `None`/`Days7`/`Days14` | Home-row strip length | Onda 2 |
| `openColumns` | string[] | Per-habit open workspace columns | Onda 2 |
| `journalGesture` | `"Diary"` \| `"QuickNote"` | Gesto primario di un habit journal: scrivere la voce di oggi nell'editor Markdown, oppure il composer nota veloce con foto. Assente = `Diary`. | Onda 2.4 |

### Recordum.Plugins(.Contracts) — extensibility
First-party features (the chart engine, the export engine) are themselves plugins that register
capabilities through extension points, rather than reaching into the core directly. `Contracts`
is the stable surface plugins compile against; `Recordum.Plugins` is the runtime (in-process host,
`EventBus`, `ExtensionPointRegistry`, API router). A sandboxed WebView2 host is planned for later.

- **Chart engine**: `Recordum.Plugins.ChartEngine/Layout` is pure geometry (a `ChartRenderModel` in, positions out, no UI
  types). `AvaloniaChartRenderer` (`Recordum.UI/Charts`) draws it with Avalonia primitives, and views look it up through
  `ChartHost.Registry`, an inherited property the window hands to its children. No charting package. One service gives the
  numbers, day by day (`IHabitSeriesQueryService`); `ChartComposer` (Presentation) turns them into what a chart says, so
  Dettaglio, Statistics and the map of the year tell the same figures in the same words.
- **Export engine**: formatters (PDF, HTML, Markdown, CSV, JSON) lay out an `ExportModel` whose words were already written in the
  app's language by `ExportReadingBuilder`; JSON is the raw data. `ExportFileWriter` writes beside the destination and then
  moves, so a failure half way never spoils the previous file.
- Both engines are referenced by `Recordum.Desktop` only. `FirstPartyEnginesStep` activates them at startup; one that fails is
  logged and the app starts without it.
- **Events**: `habit.created`, `habit.updated`, `habit.moved`, `habit.deleted`, plus completions, timers and
  `app.day_start.changed`. Open screens follow the habit through them; a move announces only itself. A merge writes past the
  services, so it announces once per round that brought something (`app.data.merged`) and open screens read their data again.

### Recordum.UI, Recordum.Desktop, and Recordum.Android — the UI library and heads
`Recordum.UI` is a `net10.0` Avalonia 12 library holding all shared views, the mobile shell (`Phone/`),
the off-UI-thread startup pipeline (`AppStartup`), and the head abstraction (`IAppHead`).
ViewModels (`CommunityToolkit.Mvvm`) live in `Recordum.Presentation`, which has no UI reference
(`PlatformNeutralityTests` and `NoWpfReferenceTests` assert no `TargetPlatformAttribute` on shared assemblies).
Two thin heads implement `IAppHead`: `Recordum.Desktop` (Windows, Linux: `Program`, `DesktopHead`,
`DesktopStartupHost`) and `Recordum.Android` (`net10.0-android`, `minSdk` 30: `RecordumAndroidApplication`,
`MainActivity`, `AndroidHead`). The old WPF shell was removed on 2026-11-24.

## The domain model

Everything is a **`HabitNode`** — both habits and groups — arranged in a recursive tree via
`parent_id`.

- A **group** aggregates children and can carry its own goal; it is not directly completable. Its goal says which of its
  habits count (`goals.counted_habits_json`, null = all of them, later ones included) and how many a day needs
  (`goals.required_count`, null = all). `GroupGoalRule` (Core) is the only place that decides whether a day is kept: Configure
  writes it, the figures in the group's head read it.
- A **habit** has a `habit_type` and its own completion history, config, streak, goal, and
  notifications. The five types:

  | Type | Meaning |
  |---|---|
  | `action` | binary done / not-done |
  | `counter` | occurrences / measured values; supports named session segments |
  | `resistance` | **abstinence** — see below |
  | `journal` | a dated writing habit (Markdown notes) |
  | `state` | a value on a scale (e.g. mood 1–5) |

**Abstinence (`resistance`) is an explicit-state model** (added July 2026). Instead of completions,
it uses the `abstinence_period` table — one row per attempt (`started_at_ms` + optional
`ended_at_ms`) — behind `IAbstinenceService` (Start / Lapse / DeletePeriod / GetState / ListPeriods).
The current state is *derived*: an open period ⇒ *Abstaining*; the most recent closed one ⇒
*Relapsed*; none ⇒ *NotStarted*. The streak engine, the quick-add (with its live stopwatch), the Home
row, the calendar, and the Cronologia "records" list all read from these periods.

**What a goal or a chart line is about** is one thing: an element (its values), a block (how many rounds) or how many times it was done, each set
being one as in the calendar (`ck_goal_target`, `ck_chart_series_target`). A chart line without a habit adds up every habit that recorded that element or block.

**A block is one for every habit that uses it** (`IBlockService`): changing it in one changes it in all. Detaching gives this habit a copy whose block and
elements remember where they come from (`origin_block_id`, `origin_element_id`); `ElementLineage` is the only place that follows those links, so inside the
habit the old and the new values read as one measure, while the totals of the old block stay as they were. Goals, chart lines and a running timer of that habit
move to the copy. A block leaves the library only when no habit has it; if something was recorded with it, the row stays.
`HabitSeriesQueryService` reads both, so a goal, the export and a chart never disagree. Whether the values of an element add up or are
read one by one comes from its unit (`units_of_measure.nature`).

Other domain concepts to know: **config versioning** (every `HabitConfig` change snapshots into
`HabitConfigHistory`), the **`reset_time` cascade** (a habit's streak day-boundary falls back through
ancestor groups to a global default), and **scales** (`scale_anchors` is the only source of the names on a
scale; the stored value is the true one, in `value_decimal`, even between two anchors).

## The desktop UI shape

`Recordum.UI` is organized around a **workspace shell**. A narrow bar on the left switches between the home tree, the diary,
**Statistics** (`ChartsView`, Ctrl+4) and Settings; habits open as tabs beside the tree. The lit row of the tree is always the
one of the tab in front (`MainWindowViewModel`), so recording in one tab, searching or closing a tab never swaps what is
being read.

A habit's screen has a **head** — name, the figures that matter for its type, and the command that records — and side-by-side
**columns** that can be toggled, each with its own ViewModel:

- **Cronologia** — the map (week, month, three months, year, everything, or two dates; `HistoryMapView` and, for the long
  periods, the drawn `HeatGrid`), the chosen day with its records, and the list of the period. Every day of the map has a
  sentence of its own (`HistoryDayCell.AccessibleName`), the same the tooltip shows.
- **Dettaglio** — how far the goal is, the trend in a measure of choice, the longest runs, the usual hour. It reads its data
  only once it is open, and leaves out what makes no sense for the type.
- **Diario** — the same writing surface in three sizes: column, whole window, full screen (F11). Esc steps back one size at a
  time and the draft moves along. "Diario" in the bar opens today's page.
- **Note** and **Configura** (five blocks shared with the creator, `HabitBuilderView`). What a choice asks for sits right under
  that choice; there is no "Advanced" section.

A **group's** screen has the same frame: its days complete, "Insieme" (one row per habit) and its own goal.

**Settings** is a list of categories (`SettingsCategoryId`: General, Appearance, Diary and photos, Data and backup, Security,
Unisci, About). `SettingsPageFactory` builds the page from its ViewModel, and the phone pushes the same pages.

Rules that keep the screens honest, each with a guard test:

- One drop-down for the whole app, `ChoiceBox`: it binds `Value` and never writes back when the value is not in its list. A plain
  `ComboBox` there rewrote data just by opening a screen.
- Dates and hours come from `DayText` and the country's order; text drawn by hand takes the font from its parent.
- Every PNG of the headless tests also checks that controls have an accessible name and icons are centred.
- A command that does nothing yet is not shown.

Cross-cutting concerns: theming (light/dark), an `IClock`-driven live clock shared by the figures, the head and the records, and
the `EventBus` that lets one mutation refresh whatever else is open.

## The Android head and mobile UI

`Recordum.Android` (`io.github.lufo336.recordum`) reuses the same domain, data, and ViewModel layers
while adapting navigation, storage pickers, security, and lifecycle to Android.

- **`IAppHead` and shared startup (`AppStartup`, `IStartupHost`)**:
  - `AppStartup` runs slow initialization steps off the UI thread (`Task.Run`) behind `WaitingView`
    and marshals UI transitions (`ShowWaiting`, `UnlockAsync`, `ShowFatal`, `ShowMain`) via
    `IStartupHost` (`DesktopStartupHost` on desktop, `PhoneStartupHost` on Android).
  - `IAppHead` isolates head differences: `AndroidHead` supplies empty CLI args,
    `RecordumOptions.Default()` (private app storage under `FilesDir`), `AndroidKeystoreSecretStore`,
    `StoredKeyCap = Timeout.InfiniteTimeSpan`, `UsesWindowsDpapi = false`,
    `ShowsDeviceKeyInBackupPage = false`, `HomeRows.Compact` as `DefaultHomeRows`,
    `AddRecordumPhoneShell()` plus Android services (`AndroidApplicationLifetime`,
    `AndroidDeviceKeyAccess`), `RunsSync = false` (until a SAF `ISyncFileStore` is added),
    device-probed `ProposedUnlockMode` / `DefaultRememberOnDevice` / `DeclinedUnlockMode`,
    `ElapsedSinceProcessStart()` (via `SystemClock.ElapsedRealtime() - Process.StartElapsedRealtime`),
    and `Report()` writing to both Android `logcat` (`"Recordum"`) and `CrashLogger`.
- **Navigation frame (`TabbedPage` / `NavigationPage`) and pages**:
  - `PhoneShell` wraps a `PageNavigationHost` containing a bottom `TabbedPage` (`TabPlacement.Bottom`)
    with four `NavigationPage` tabs: **Today** (`HomeView` + `TimerStatusBarView` above the tab bar),
    **Search** (`ComingSoonPage`), **Statistics** (`ComingSoonPage`), and **Settings**
    (`PhoneSettingsPage`). `PhoneShell` activates touch-sized row targets (`HomeRowsMetrics.SetTouch(this, true)`).
  - `PhoneNavigator` implements `IHabitNavigator`, `IHabitTemplatePickerLauncher`,
    `IHabitBuilderLauncher`, and `ISettingsWindowLauncher` by pushing `ContentPage` instances onto
    `Today` or `Settings` and disposing each page's DI scope on pop:
    - Tapping a habit/group pushes `PhoneHabitPage` (`PhoneHabitView`: header with two-row figures,
      segmented `RadioButton` switcher showing one section at a time among Panoramica, Diario,
      Cronologia, Note, and Configura, and a bottom command bar that runs one-tap actions or opens
      the quick-add/type view inside `SheetHost`).
    - `+` on Today pushes `PhoneTemplatePickerPage` (`HabitTemplatePickerView`) and replaces it with
      `PhoneCreatorPage` (`HabitBuilderView`) for "from scratch" or "customize".
    - `PhoneSettingsPage` renders categories from `SettingsWindowViewModel.Categories`; openable
      categories (`General`, `Appearance`, `Diary`, `Backup`, `Security`, `About`) push `PhoneSettingsCategoryPage` (holding a
      per-page `IServiceScope`). `PhoneBackupLauncher` pushes `PhoneBackupPage` /
      `PhoneRestorePage` / `PhoneBackupPassphrasePage`; `PhoneOpenFileDialog` and `PhoneBackupSaveFileDialog` copy SAF
      `content://` documents through `TempDirectory` with `SecureWipe` cleanup (the phone never picks folders:
      `NullFolderPicker` / `NullFolderOpener`).
- **Automatic backups (`IAutoBackupDestination`)**:
  - `BackupScheduler` decides when, the head decides where: `FolderBackupDestination` on the computer (a folder, one dated file
    per backup), `PhoneBackupDocuments` on the phone. `AutoBackupGate` lets one run through at a time.
  - On the phone the user picks two documents once, usually on Google Drive (`SaveFilePickerAsync`, permission kept with
    `SaveBookmarkAsync`). Rewriting a document empties it first, so **the last good file is never touched**: a run writes the
    other one from a temporary copy, reads it back, compares the SHA-256, and only then marks it as the last good one.
  - The two bookmarks and which one is good live in `backup.auto.documents`, a local setting: a restore keeps the phone's own.
  - With the app closed the database is locked, so runs happen while it is open: 10 seconds after start-up, every half hour, and
    on each return to the app once it is unlocked. A successful run reports its size and duration to the log.
- **Bottom sheets (`SheetHost`) and confirmations (`PhoneConfirmationDialog`)**:
  - `SheetHost` is a `Panel` layered above `PageNavigationHost` in `PhoneShell`. It renders a
    theme-aware scrim (tapping dismisses with `null`) and a bottom-docked elevated surface with a
    drag handle, accepting Avalonia `Control` instances via `ShowAsync(Control)`.
  - Because `targetSdk` 36 edge-to-edge ignores `AdjustResize`, `PhoneShell` (on
    `NavigationHost.Margin` when no sheet is open) and `SheetHost` (`BottomInset`) listen to
    `TopLevel.InputPane` (`OccludedRect`) and `InsetsManager.SafeAreaPadding` to stay above the
    keyboard and system navigation bar.
  - `PhoneConfirmationDialog` implements `IConfirmationDialog` inside `SheetHost`, stacking the
    action-verb button above `Strings.Dialog_Cancel` without decorative red styling.
  - Back handling (`PhoneShell.HandleBack()` via `TopLevel.BackRequested`): closes an open
    `SheetHost` first, absorbs while `IsNavigating` or backup/restore is running, pops a pushed
    page on the active `NavigationPage` (disposing its scope), switches back to Today from another
    tab's root, and leaves Today's root unhandled so `MainActivity.Finish()` calls
    `MoveTaskToBack(true)`.
- **Security (fingerprint, screen lock, passphrase, Keystore)**:
  - `DeviceUnlockMode` supports `Biometric` (strong fingerprint only, invalidated on new biometric
    enrollment), `ScreenLock` (strong biometric or device PIN/pattern/password, survives new
    enrollments), `Remembered` (no prompt, relies on phone screen lock), and
    `PassphraseEachTime` (no stored key; Argon2id passphrase every launch), coordinated through
    `IDeviceKeyAccess` (`AndroidDeviceKeyAccess`) and `SecuritySettingsViewModel`.
  - `AndroidKeystoreSecretStore` stores encrypted blobs under `keystore/` in the private data
    directory (`dbkey.bio`, `dbkey.lock`, `dbkey.plain`, and `autobackup.plain` always encrypted
    with `recordum.plain`). Interactive aliases (`recordum.bio`, `recordum.lock`) use RSA-2048 OAEP
    (`SHA-256`, MGF1 `SHA-1`): writing encrypts with the public key without a prompt (after probing
    the private key for `KeyPermanentlyInvalidatedException`), while reading decrypts via
    `BiometricPrompt` + `CryptoObject` on the UI thread through `BiometricGate`. `recordum.plain`
    uses AES-256-GCM without authentication.
  - Cancelled, locked-out, or invalidated reads throw `SecretStoreUnavailableException` with
    `SecretDeclineReason`, surfacing the reason and re-enable checkbox in `UnlockViewModel`.
  - While running, `SecurityPreferences` (local `app_settings` keys, never synced and preserved
    across restores by `RestoreService`), `AccessPolicy`, `AppLockViewModel`, and `LockOverlay`
    cover the shell after `RelockMinutes` in the background (keeping the database open, disabling
    the shell underneath, closing any open sheet, and unlocking via `ConfirmUserAsync` or
    `IPassphraseCheck` with `PassphraseAttempts` backoff). On API 33+, `MainActivity` toggles
    `SetRecentsScreenshotEnabled(!HideInRecents)` without blocking screenshots (`FLAG_SECURE`).
    `PassphraseReminderViewModel` / `PassphraseReminderPage` offer optional periodic passphrase
    checks (off by default).
  - The overlay asks for the fingerprint again on every return: a file picker, or leaving the app, cancels the system prompt.
    Where the prompt itself pauses the app (device PIN), it is repeated only once.
  - Every secret is typed in a `SecretTextBox`: it exposes only its dots to accessibility services, and tells the on-screen
    keyboard that it is a password (`TextInputOptions`). A plain covered `TextBox` lets the phone's keyboard autocorrect a
    passphrase under the dots, and learn it.
- **Lifecycle (process vs. activity, restart)**:
  - `RecordumAndroidApplication` (`AvaloniaAndroidApplication<App>`) owns the process-wide
    `DataDirectoryLock`, unlocked key, DI container, `AppStartup`, and `PhoneStartupHost`.
  - `MainActivity` (`LaunchMode.SingleTop`, handling `Orientation | ScreenSize | UiMode |
    ScreenLayout | SmallestScreenSize` configuration changes) tracks `MainActivity.Current` for
    `BiometricGate`, forwards `OnPause`/`OnResume` to `PhoneStartupHost`, and on any `OnCreate`
    after the first in the same process calls `PhoneStartupHost.RebuildShell()` so a recreated
    activity gets a fresh `PhoneShell` over the same `HomeViewModel`, `TimerStatusBarViewModel`,
    `AppLockViewModel`, and services (disposing the old shell and any pushed page scopes).
  - Startup runs once per process: if it failed, leaving the app ends the process (`MainActivity.OnStop`), so opening it
    again really tries again.
  - A running timer has a notification. `TimerNotifications` (`Recordum.UI`, no Android in it) reads `active_timer` again on timer,
    habit and merge events, at startup and on every resume, one pass at a time, and tells `ITimerNotifier` what to show; a read that
    fails changes nothing. `AndroidTimerNotifier` posts one silent notification per habit (its tag is the habit id), with a chronometer
    that Android draws: no foreground service, nothing of ours runs while the app is closed. A tap carries `recordum://timer/{id}`,
    which `MainActivity` hands to `PhoneStartupHost.OpenHabitWhenReady`: it waits for the Home and for the lock.
  - After a database restore, `AndroidApplicationLifetime.Shutdown()` starts `RestartActivity` in an
    isolated `:restart` process (where `RecordumAndroidApplication` sets `Head = null` to avoid
    acquiring `DataDirectoryLock`), kills the main PID, and relaunches `MainActivity`.

## Backup files (`.recbak`)

A backup is one encrypted file that restores on any device: the whole database in plaintext (photos included), zipped with
a manifest, inside a passphrase-protected envelope. Public contract: [`formats/backup-file.md`](formats/backup-file.md).

- **Envelope (`AesGcmBackupCipher`, `ChunkedAesGcmEnvelope`, `EnvelopeHeader`)**: version 2 is the same chunked envelope as
  `.rcsync` (Argon2id + AES-256-GCM, 1 MiB chunks), plus a 16-byte passphrase check after the header, so a wrong passphrase
  (`invalid_passphrase`) and a damaged file (`damaged`) are told apart. Version 1 (`AesGcmEnvelope`, one block held in memory)
  is read forever and no longer written.
- **Constant memory (`DatabaseCopy`)**: going from the device key to plaintext and back is `VACUUM INTO`, page by page, with
  the key of the copy in the target's address (`CipherPragmas.KeyedAddress`). `PRAGMA rekey` would rebuild the database in
  memory (930 MiB to restore 412). SQLite repeats that address, key included, when the target does not open: `DatabaseCopy`
  passes on the error code only.
- **On disk**: plaintext copies live only in `TempDirectory` and are destroyed by `SecureWipe` as soon as the next step no
  longer needs them. A restore checks the free space before extracting (`no_space`), builds the new database as
  `.restore-new-*` next to the live one, opens it with the device key and flushes it to disk before `CommitSwap`. What an
  interrupted run leaves behind is listed at the next start, before the app creates files of its own, and then destroyed
  (`BackupSchedulerHost.FindLeftovers`).

## Sync ("Unisci")

Cross-device synchronization relies on encrypted `.rcsync` exchange files on a shared folder
(computer) or SAF documents (phone), without a central server
(spec `docs/superpowers/specs/2026-11-22-unisci-design.md`).

- **Catalog (`SyncCatalog`)**: frozen contract of what travels (26 user data entities and
  only the `daily_reset_time`, `monthly_summary_day`, `monthly_summary_time` keys of
  `app_settings`) and what stays local to the device (`active_timer`, `record_drafts`, `backup_log`,
  `export_jobs`, `ai_insights`, `sync_meta`, `sync_tombstone`, `sync_base`, `sync_field_ms`,
  local settings, and `sync.*`). Maps internal columns to stable public `snake_case` names,
  separating the format from the SQLite schema. Guard tests on the EF model fail if a
  table, column, `app_settings` key, or unique index is not classified.
- **Triggers (`SyncTriggerInstaller`, `SyncConnectionInterceptor`, `SyncConnectionState`)**: because
  dozens of writes (`ExecuteUpdate`/`ExecuteDelete`, raw SQL, cascades) bypass
  `TimestampInterceptor`, capture happens in the database. `SyncTriggerInstaller.EnsureAsync`
  recreates at every startup the `trg_sync_del_*`, `trg_sync_upd_*`, `trg_sync_ins_*`, and
  `trg_sync_fms_*` triggers on catalog tables. Triggers write tombstones to `sync_tombstone`,
  advance `updated_at_ms` (`MAX(recordum_now_ms(), OLD.updated_at_ms + 1)`), and record in
  `sync_field_ms` the prior timestamp of unmodified fields. The timestamp comes from `IClock` via
  the per-connection SQLite function `recordum_now_ms()`, registered at connection open by
  `SyncConnectionInterceptor` alongside `recordum_sync_applying()`. During merge,
  `SyncConnectionState.Applying` (on the connection opened by EF) disables triggers to preserve
  remote timestamps and avoid generating tombstones. A tombstone also keeps, on this device only, the row it was part of
  (`owner_id`, from `SyncEntity.OwnerColumns`): deleting the whole forgets the tombstones of its parts, so a recording
  edited later elsewhere comes back entire.
- **Format (`SyncFileCipher`, `SyncArchiveWriter`, `SyncArchiveReader`, `SyncRowCodec`)**: every
  device writes its full state into an `.rcsync` file. On the outside, `SyncFileCipher`
  applies the authenticated `RCSY` envelope (Argon2id + AES-256-GCM, with in-memory caching of
  derived keys per salt). Inside is a ZIP archive containing `manifest.json`, one JSON Lines file
  `data/<entity>.jsonl` per entity (with timestamps of individual fields in `_field_ms` when lower than
  `updated_at_ms`), `tombstones.jsonl`, and binaries in `photos/`. Full public contract
  specifications: [`formats/sync-file.md`](formats/sync-file.md).
- **Engine (`SyncMerger`, `TextConflictBlock`, `NaturalKeyUnifier`, `DomainInvariantRepair`,
  `SyncFieldTimes`)**: applies a peer's snapshot in a single transaction with parameterized SQL
  built from the catalog, without EF tracking. Fields with their own timestamp (local
  `sync_field_ms`, `_field_ms` in the file) merge field-by-field under the LWW rule (Ruling 20); on
  timestamp ties, the value with the smaller canonical UTF-8 representation wins (for photos, the
  smaller hexadecimal SHA-256 hash). The per-peer base (`sync_base`) and the manifest's
  `merged_from` map are used only for rule B of free text (`note.body_md`) and
  for rescuing as a quick note deleted text that the deleter had not seen: if both sides
  have new text, `TextConflictBlock` appends the losing version to the same entry
  (`— <device> · yyyy-MM-dd HH:mm —`). `NaturalKeyUnifier` merges duplicates by natural key
  (`tag.name`, `unit_of_measure.code`, `scale_template.code`, `scale_anchor`) onto the smaller
  GUID, rewrites foreign keys, and records a tombstone with `alias_of`. At the end of the merge,
  `DomainInvariantRepair` closes excess open abstinence periods to zero duration (keeping open
  the one started earlier) and breaks cycles in `habit_nodes.parent_id` by reverting the most
  recent move (preserving field timestamps via `SyncFieldTimes`).
- **Service and scheduler (`SyncService`, `FolderSyncFileStore`, `SyncSchedulerHost`)**: only
  one run at a time across the entire process (`SyncRunState`). On a computer, `FolderSyncFileStore`
  reads others' `.rcsync` files in the folder and atomically writes its own (`.tmp` with disk
  flush and rename), skipping the write if the state signature is unchanged; plaintext
  temporaries reside only in `TempDirectory` and are destroyed with `SecureWipe`.
  Identity (`device_id`, `device_name`) lives in `sync_meta` and regenerates, zeroing `sync_base`,
  after a restore or if the machine name changes (also detecting a local file written by a
  clone with the same identity). On the first connection of a database with user data
  (`JoinAsync`), the user chooses whether to start from others' data or also keep their own,
  always after an automatic backup encrypted with the sync passphrase. `SyncSchedulerHost` starts a
  run at startup, every 5 minutes, upon prompt (`Nudge` with a 30 s cooldown), and at shutdown
  (`FlushAsync`).

## Conventions cheat-sheet

- Time only via `IClock`; timers go through `ITickSource`
  (so headless unit tests stay deterministic).
- User strings in `.resx` (English first). Adding one = an entry in `Strings.resx` + `Strings.it.resx`
  + one accessor line in `Strings.Designer.cs` (this designer is hand-maintained, not codegen).
- DI everywhere; ViewModels take interfaces, never concrete services.
- Tests accompany behavioral changes; the data layer and streak engine are covered against a real
  in-memory database, not mocks.

For the exhaustive, always-current list of invariants (schema deltas, provenance rules, build/RID
notes, hooks), read [`../CLAUDE.md`](../CLAUDE.md).

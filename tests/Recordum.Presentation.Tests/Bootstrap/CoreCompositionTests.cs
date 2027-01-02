using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Theming;
using Recordum.Core.Backup;
using Recordum.Data.Sync;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.Presentation.ViewModels.Export;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.TestKit;
using Xunit.Abstractions;

namespace Recordum.Presentation.Tests.Bootstrap;

[Collection(SqlitePoolCollection.Name)]
public sealed class CoreCompositionTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "recordum-core-" + Guid.NewGuid().ToString("N"));

    /// <summary>Opzioni puntate a una cartella temporanea. NON <c>RecordumOptions.Default()</c>, che
    /// crea cartelle nel profilo vero dell'utente.</summary>
    private RecordumOptions Options() => RecordumOptions.Resolve([RecordumOptions.DataDirectoryArgument, _dir], _ => null);

    public void Dispose()
    {
        // Le connessioni SQLite sono in pool: senza questo il file resta aperto e la cartella non si cancella.
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }

    [Fact]
    public void Photo_importer_resolves_to_the_skia_implementation()
    {
        var services = new ServiceCollection();
        services.AddRecordumCore(Options());
        services.AddShellDoubles();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<Data.Services.SkiaPhotoImporter>(scope.ServiceProvider.GetRequiredService<IPhotoImporter>());
    }

    [Fact]
    public void Counter_quick_action_resolves_from_core_with_the_session_switch_off()
    {
        // Il computer: senza una testa che lo accenda, il tocco su una sessione conta uno come prima (onda 5, Task 1).
        var services = new ServiceCollection();
        services.AddRecordumCore(Options());
        services.AddShellDoubles();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<Recordum.Presentation.ViewModels.Quick.QuickActionOptions>()
            .SessionTimerFromHome.Should().BeFalse();
        scope.ServiceProvider.GetServices<Recordum.Presentation.ViewModels.Quick.IQuickActionHandler>()
            .Should().Contain(h => h is Recordum.Presentation.ViewModels.Quick.CounterQuickActionHandler);
    }

    /// <summary>Le schermate nuove le chiederanno direttamente: finché nessuno le usa, una registrazione dimenticata non si vedrebbe.</summary>
    [Theory]
    [InlineData(typeof(IHabitContentService))]
    [InlineData(typeof(IBlockService))]
    [InlineData(typeof(Recordum.Core.Recordings.IRecordingService))]
    public void The_services_without_a_type_resolve_from_core(Type service)
    {
        var services = new ServiceCollection();
        services.AddRecordumCore(Options());
        services.AddShellDoubles();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService(service).Should().NotBeNull();
    }

    [Fact]
    public void Scale_template_service_resolves_from_core()
    {
        var services = new ServiceCollection();
        services.AddRecordumCore(Options());
        services.AddShellDoubles();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<Data.Services.ScaleTemplateService>(scope.ServiceProvider.GetRequiredService<Recordum.Core.Abstractions.Services.IScaleTemplateService>());
    }

    /// <summary>In Configura il servizio delle unità è un parametro facoltativo: se non è registrato, «Nuova unità…» sparisce e basta.</summary>
    [Fact]
    public void Unit_service_reaches_the_editor()
    {
        var services = new ServiceCollection();
        services.AddRecordumCore(Options());
        services.AddShellDoubles();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<Data.Services.UnitOfMeasureService>(scope.ServiceProvider.GetRequiredService<Recordum.Core.Abstractions.Services.IUnitOfMeasureService>());
    }

    [Fact]
    public void SyncServicesResolve()
    {
        var services = new ServiceCollection();
        services.AddRecordumCore(Options());
        services.AddShellDoubles();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.IsType<Data.Sync.SyncService>(scope.ServiceProvider.GetRequiredService<ISyncService>());
        Assert.Same(
            provider.GetRequiredService<Data.Sync.SyncRunState>(),
            scope.ServiceProvider.GetRequiredService<Data.Sync.SyncRunState>());
        Assert.Same(
            provider.GetRequiredService<Data.Sync.SyncFileCipher>(),
            scope.ServiceProvider.GetRequiredService<Data.Sync.SyncFileCipher>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Recordum.Presentation.ViewModels.Settings.SyncSettingsViewModel>());
    }

    [Fact]
    public async Task SyncSchedulerHost_receives_the_database_gate_singleton()
    {
        var spySync = new CountingSyncService();
        var services = new ServiceCollection();
        services.AddRecordumCore(Options());
        services.AddShellDoubles();
        services.AddScoped<ISyncService>(_ => spySync);
        services.AddScoped<IAppSettingService>(_ => new FakeAppSettingService());
        await using var provider = services.BuildServiceProvider();

        var host = provider.GetRequiredService<SyncSchedulerHost>();
        var gate = provider.GetRequiredService<Recordum.Data.Interceptors.DatabaseGate>();

        await host.StartAsync(CancellationToken.None);
        Assert.Equal(1, spySync.RunCalls);

        using (var quiet = await gate.QuiesceAsync(TimeSpan.FromSeconds(1))) quiet.KeepClosed();
        await host.FlushAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(1));

        Assert.Equal(1, spySync.RunCalls);
        gate.Reopen();
    }

    [Fact]
    public void Every_service_registered_by_core_resolves_with_shell_doubles()
    {
        var services = new ServiceCollection();
        services.AddRecordumCore(Options());
        var coreDescriptors = services.ToList();          // fotografia PRIMA dei doppi: solo ciò che registra core
        services.AddShellDoubles();
        // Come WPF: BuildServiceProvider() senza validazione degli scope (decisione D9). I ViewModel
        // transient prendono servizi scoped dal root: uno smell già esistente, non un difetto qui.
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var resolved = new List<Type>();
        foreach (var d in coreDescriptors)
        {
            if (d.ServiceType.IsGenericTypeDefinition) continue;   // ILogger<>, IOptions<>: non istanziabili da soli
            var instance = d.IsKeyedService
                ? scope.ServiceProvider.GetRequiredKeyedService(d.ServiceType, d.ServiceKey)
                : scope.ServiceProvider.GetRequiredService(d.ServiceType);
            Assert.NotNull(instance);
            resolved.Add(d.ServiceType);
        }

        output.WriteLine($"risolti {resolved.Count} servizi");
        // Non vuoto per costruzione: un loop che non gira passerebbe in silenzio.
        Assert.True(resolved.Count > 100, $"attesi >100 servizi core, trovati {resolved.Count}");
        Assert.Contains(typeof(MainWindowViewModel), resolved);
        Assert.Contains(typeof(HomeViewModel), resolved);
        // Bus e sorgente di battito: un costruttore nuovo che non si risolve muore all'avvio.
        Assert.Contains(typeof(Recordum.Presentation.ViewModels.Timer.TimerStatusBarViewModel), resolved);
        // Il costruttore a 26 dipendenze che si apre al click su una riga Home.
        Assert.Contains(typeof(HabitScreenViewModel), resolved);
        Assert.Contains(typeof(HabitEditorViewModel), resolved);
        Assert.Contains(typeof(HabitBuilderViewModel), resolved);
        Assert.Contains(typeof(IGroupHistoryQueryService), resolved);
        Assert.Contains(typeof(IHabitStartQueryService), resolved);
        // Il parametro opzionale compila anche se nessuno lo fornisce: la funzione resterebbe spenta, in silenzio.
        var screen = scope.ServiceProvider.GetRequiredService<HabitScreenViewModel>();
        Assert.NotNull(screen.GroupFigures);
        Assert.True(screen.HasStartQuery, "UX2A-1: senza IHabitStartQueryService la schermata riparte dalla creazione");
        // La Panoramica piena (righe segnabili, "Insieme", mappa) vuole IPurgeService e IGroupHistoryQueryService insieme:
        // senza uno dei due si costruisce quella spoglia e la colonna del gruppo resta vuota, in silenzio.
        Assert.True(screen.Panoramica.HasHomeServices, "senza IPurgeService o IGroupHistoryQueryService la colonna del gruppo è vuota");
        Assert.True(scope.ServiceProvider.GetRequiredService<HomeViewModel>().CanAsk, "senza conferma «Elimina definitivamente» non fa niente");
        // Senza il creatore "Usa questo modello" ripiega su InstantiateAsync e il dettaglio della scheda resta vuoto (3a, task 6).
        Assert.True(scope.ServiceProvider.GetRequiredService<HabitTemplatePickerViewModel>().HasBuilderFactory,
            "il selettore dei modelli vuole Func<HabitBuilderViewModel> dalla DI");
    }

    [Fact]
    public void Core_does_not_register_the_platform_services()
    {
        var services = new ServiceCollection();
        services.AddRecordumCore(Options());
        var registered = services.Select(d => d.ServiceType).ToHashSet();

        // Ciò che ogni shell deve fornire da sé. Se core ne registrasse uno, la shell che ne mette la
        // propria versione lo sovrascriverebbe in silenzio (vince l'ultima registrazione) — o peggio,
        // una shell che se lo dimentica avrebbe un default sbagliato invece di un errore di risoluzione.
        Type[] platform =
        [
            typeof(IDbKeyProvider), typeof(IThemeService), typeof(ITickSourceFactory),
            typeof(IApplicationLifetime), typeof(IConfirmationDialog), typeof(IHabitTemplatePickerLauncher),
            typeof(IHabitBuilderLauncher), typeof(ISettingsWindowLauncher), typeof(IExportDialogLauncher),
            typeof(IBackupDialogLauncher), typeof(ISaveFileDialog), typeof(IBackupSaveFileDialog),
            typeof(IOpenFileDialog), typeof(IClipboard), typeof(IScreenColorPicker),
            typeof(IAutoBackupKeyStore), typeof(IEditorAvailability), typeof(IFolderPicker), typeof(IFolderOpener),
            typeof(IHabitNavigator), typeof(ICameraCapture), typeof(IAutoBackupDestination), typeof(IAutoBackupDocuments),
        ];
        Assert.All(platform, t => Assert.DoesNotContain(t, registered));
    }

    [Fact]
    public void Without_the_shell_doubles_the_graph_does_not_resolve()
    {
        // La prova che il test di sopra non è verde per costruzione: tolti i doppi, MainWindowViewModel
        // (che dipende da IApplicationLifetime, ISettingsWindowLauncher…) non si risolve.
        var services = new ServiceCollection();
        services.AddRecordumCore(Options());
        using var provider = services.BuildServiceProvider();

        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<MainWindowViewModel>());
    }

    [Fact]
    public async Task Saving_a_text_change_resolves_the_device_identity_without_a_DI_cycle()
    {
        // DeviceIdentity chiede la factory del contesto, le cui opzioni contengono TimestampInterceptor, che chiede
        // IDeviceIdentity: il ciclo si rompe leggendo la factory in modo pigro, alla prima nota con testo.
        var options = Options();
        var key = new byte[KeyMaterial.LengthBytes];
        for (var i = 0; i < key.Length; i++) key[i] = (byte)(i + 1);
        var services = new ServiceCollection();
        services.AddRecordumCore(options);
        services.AddShellDoubles(new FixedKeyProvider(key));
        await using var provider = services.BuildServiceProvider();
        await provider.GetRequiredService<CoreInitializer>().InitializeAsync();

        var habitId = Guid.NewGuid();
        var completionId = Guid.NewGuid();
        await using var db = await provider.GetRequiredService<IDbContextFactory<Recordum.Data.RecordumDbContext>>().CreateDbContextAsync();
        db.HabitNodes.Add(new Recordum.Core.Models.HabitNode { Id = habitId, NodeType = Recordum.Core.Enums.NodeType.Habit, HabitType = Recordum.Core.Bridge.HabitType.Journal, Name = "j" });
        db.Completions.Add(new Recordum.Core.Models.Completion { Id = completionId, HabitNodeId = habitId, CompletedAt = DateTime.UnixEpoch, CompletedAtMs = 0 });
        db.Notes.Add(new Recordum.Core.Models.Note { Id = Guid.NewGuid(), HabitNodeId = habitId, BodyMd = "testo" });
        await db.SaveChangesAsync();

        var saved = await db.Completions.AsNoTracking().SingleAsync(c => c.Id == completionId);
        Assert.True(saved.UpdatedAtMs > 0);
        Assert.Null((await db.Notes.AsNoTracking().SingleAsync()).LastEditedDeviceName); // nessuna identità creata: sync_meta è vuota
        Assert.Same(provider.GetRequiredService<IDeviceIdentity>(), provider.GetRequiredService<Recordum.Data.Sync.DeviceIdentity>());
    }

    [Fact]
    public async Task The_database_gate_singleton_is_among_the_interceptors_of_the_context_factory()
    {
        // F2c-2: se la factory avesse un'altra istanza (o nessuna), il restore chiuderebbe un cancello che nessuna
        // connessione attraversa, e lo scambio dei file correrebbe con il database aperto.
        var options = Options();
        var key = new byte[KeyMaterial.LengthBytes];
        for (var i = 0; i < key.Length; i++) key[i] = (byte)(i + 1);
        var services = new ServiceCollection();
        services.AddRecordumCore(options);
        services.AddShellDoubles(new FixedKeyProvider(key));
        await using var provider = services.BuildServiceProvider();
        await provider.GetRequiredService<CoreInitializer>().InitializeAsync();

        var gate = provider.GetRequiredService<Recordum.Data.Interceptors.DatabaseGate>();
        await using var db = await provider.GetRequiredService<IDbContextFactory<Recordum.Data.RecordumDbContext>>().CreateDbContextAsync();
        await db.Database.OpenConnectionAsync();

        await Assert.ThrowsAsync<TimeoutException>(() => gate.QuiesceAsync(TimeSpan.FromMilliseconds(200)));
    }

    [Fact]
    public async Task CoreInitializer_migrates_an_encrypted_database_and_runs_the_startup_steps()
    {
        var options = Options();
        var key = new byte[KeyMaterial.LengthBytes];
        for (var i = 0; i < key.Length; i++) key[i] = (byte)(i + 1);
        var steps = new SpyStartupStep();
        var services = new ServiceCollection();
        services.AddRecordumCore(options);
        services.AddShellDoubles(new FixedKeyProvider(key));
        services.AddSingleton<IStartupStep>(steps);
        await using var provider = services.BuildServiceProvider();

        var started = System.Diagnostics.Stopwatch.StartNew();
        await provider.GetRequiredService<CoreInitializer>().InitializeAsync();
        output.WriteLine($"CoreInitializer su DB nuovo: {started.ElapsedMilliseconds} ms");

        // Il file esiste ed è CIFRATO: l'header in chiaro di SQLite non c'è. (Regressione SEC-1:
        // se il provider SQLite in chiaro vincesse, PRAGMA key sarebbe un no-op e qui leggeremmo
        // "SQLite format 3\0".)
        Assert.True(File.Exists(options.DatabasePath));
        var header = new byte[16];
        // FileShare.ReadWrite: SQLite tiene il file aperto in scrittura, e su Windows File.OpenRead (FileShare.Read)
        // fallisce con "used by another process" — su Linux la condivisione non è obbligatoria e passava.
        await using (var fs = new FileStream(options.DatabasePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            _ = await fs.ReadAsync(header);
        Assert.NotEqual("SQLite format 3\0", System.Text.Encoding.ASCII.GetString(header));

        await using var scope = provider.CreateAsyncScope();
        var settings = scope.ServiceProvider.GetRequiredService<IAppSettingService>();
        Assert.Equal("3.0", await settings.GetAsync("schema_version"));       // MigrateAsync ha girato
        Assert.Equal("true", await settings.GetAsync("maintenance.retro_noon_backfill_done")); // il backfill R9 ha girato
        Assert.Equal(1, steps.Calls);                                          // gli step opzionali, una volta

        // I trigger della sync ci sono (EnsureAsync dopo le migrazioni) e la factory della DI registra le loro
        // funzioni: senza SyncConnectionInterceptor questo DELETE morirebbe con "no such function".
        var factory = provider.GetRequiredService<IDbContextFactory<Recordum.Data.RecordumDbContext>>();
        await using (var db = await factory.CreateDbContextAsync())
        {
            await db.AppSettings.Where(s => s.Key == "daily_reset_time").ExecuteDeleteAsync();
            Assert.Equal(1, await db.SyncTombstones.CountAsync(t => t.Entity == "app_setting" && t.EntityId == "daily_reset_time"));
        }
    }

    /// <summary>Un database già usato ha i trigger di «Unisci», e una migrazione può riscrivere una riga che viaggia: l'aggiornamento deve
    /// partire lo stesso.</summary>
    [Fact]
    public async Task CoreInitializer_updates_a_database_of_the_previous_version_that_already_has_the_sync_triggers()
    {
        var options = Options();
        var key = new byte[KeyMaterial.LengthBytes];
        for (var i = 0; i < key.Length; i++) key[i] = (byte)(i + 1);
        ServiceProvider Provider(bool ahead)
        {
            var services = new ServiceCollection();
            services.AddRecordumCore(options);
            services.AddShellDoubles(new FixedKeyProvider((byte[])key.Clone()));
            if (ahead) services.ConfigureDbContext<Recordum.Data.RecordumDbContext>(b => b.UseMigrationsAhead());
            return services.BuildServiceProvider();
        }
        await using (var today = Provider(ahead: false))
        await using (var db = await today.GetRequiredService<IDbContextFactory<Recordum.Data.RecordumDbContext>>().CreateDbContextAsync())
        {
            await db.Database.MigrateAsync();
            await SyncTriggerInstaller.EnsureAsync(db, default);
            Assert.False(await db.HabitTemplates.AnyAsync(t => t.Name == MigrationAhead.RenamedTemplate));
        }

        await using var provider = Provider(ahead: true);
        await provider.GetRequiredService<CoreInitializer>().InitializeAsync();

        await using (var db = await provider.GetRequiredService<IDbContextFactory<Recordum.Data.RecordumDbContext>>().CreateDbContextAsync())
            Assert.True(await db.HabitTemplates.AnyAsync(t => t.Name == MigrationAhead.RenamedTemplate));
    }

    [Fact]
    public async Task CoreInitializer_fails_startup_when_the_key_is_wrong()
    {
        var options = Options();
        var services = new ServiceCollection();
        services.AddRecordumCore(options);
        services.AddShellDoubles(new FixedKeyProvider(new byte[KeyMaterial.LengthBytes]));
        await using (var provider = services.BuildServiceProvider())
            await provider.GetRequiredService<CoreInitializer>().InitializeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        var wrong = new byte[KeyMaterial.LengthBytes];
        wrong[0] = 0xFF;
        var services2 = new ServiceCollection();
        services2.AddRecordumCore(options);
        services2.AddShellDoubles(new FixedKeyProvider(wrong));
        await using var provider2 = services2.BuildServiceProvider();

        // Nessun try/catch nell'initializer: una chiave sbagliata deve far fallire l'avvio, non
        // produrre un'app che parte su un DB che non può leggere.
        await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(
            () => provider2.GetRequiredService<CoreInitializer>().InitializeAsync());
    }

    [Fact]
    public async Task The_demo_seeder_refuses_the_real_data_folder()
    {
        var o = Options();
        var real = new RecordumOptions
        {
            DataDirectory = o.DataDirectory, IsDefaultLocation = true, DatabasePath = o.DatabasePath,
            KeyFilePath = o.KeyFilePath, SaltFilePath = o.SaltFilePath, AttachmentsDirectory = o.AttachmentsDirectory,
            BackupsDirectory = o.BackupsDirectory, AutoBackupKeyPath = o.AutoBackupKeyPath, TempDirectory = o.TempDirectory,
        };
        var services = new ServiceCollection();
        services.AddRecordumCore(real);
        services.AddShellDoubles(new FixedKeyProvider(new byte[KeyMaterial.LengthBytes]));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var seeder = scope.ServiceProvider.GetRequiredService<DemoDataSeeder>();

        var seed = await Assert.ThrowsAsync<InvalidOperationException>(() => seeder.SeedAsync());
        var habit = await Assert.ThrowsAsync<InvalidOperationException>(() => seeder.SeedHabitAsync("Water"));

        Assert.Contains(RecordumOptions.DataDirectoryArgument, seed.Message, StringComparison.Ordinal);
        Assert.Contains(RecordumOptions.DataDirectoryArgument, habit.Message, StringComparison.Ordinal);
    }

    /// <summary>I dati finti raccontano una storia possibile: un'abitudine nasce prima delle sue registrazioni (sennò «record, 1
    /// giorno» sta accanto a una settimana piena), niente nel futuro, e quello di oggi è stato segnato oggi.</summary>
    [Fact]
    public async Task The_demo_data_tell_a_possible_story()
    {
        var now = new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero);
        var services = new ServiceCollection();
        services.AddRecordumCore(Options());
        services.AddShellDoubles(new FixedKeyProvider(new byte[KeyMaterial.LengthBytes]));
        services.AddSingleton<IClock>(new FakeClock(now));
        await using var provider = services.BuildServiceProvider();
        await provider.GetRequiredService<CoreInitializer>().InitializeAsync();
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync();

        await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<Data.RecordumDbContext>>().CreateDbContextAsync();
        var records = await db.Completions.AsNoTracking().ToListAsync();
        records.Should().HaveCountGreaterThan(300).And.OnlyContain(c => c.CompletedAtMs <= now.ToUnixTimeMilliseconds(), "niente è già successo domani");
        var midnight = new DateTimeOffset(2026, 3, 15, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        records.Where(c => c.CompletedAtMs >= midnight).Should().NotBeEmpty().And.OnlyContain(c => !c.IsRetroactive);
        records.Where(c => c.IsRetroactive).Should().NotBeEmpty().And.OnlyContain(c => DateTimeOffset.FromUnixTimeMilliseconds(c.CompletedAtMs).Hour == 12, "aggiunta un altro giorno non ha un'ora: l'app la mette a mezzogiorno");
        foreach (var node in await db.HabitNodes.AsNoTracking().ToListAsync())
        {
            var born = new DateTimeOffset(DateTime.SpecifyKind(node.CreatedAt, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
            records.Where(c => c.HabitNodeId == node.Id && c.CompletedAtMs < born).Should().BeEmpty(node.Name);
        }

        var walk = await db.HabitNodes.AsNoTracking().SingleAsync(n => n.Name == "Camminata");
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var runs = await scope.ServiceProvider.GetRequiredService<IStreakAggregator>().GetHistoryAsync(walk.Id, DateOnly.FromDateTime(walk.CreatedAt), today);
        runs.Max(r => r.Length).Should().BeGreaterThan(3, "quattro giorni su cinque per cento giorni");
    }

    private sealed class SpyStartupStep : IStartupStep
    {
        public int Calls { get; private set; }

        public Task RunAsync(CancellationToken ct = default)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    private sealed class CountingSyncService : ISyncService
    {
        private int _runCalls;
        public int RunCalls => Volatile.Read(ref _runCalls);

        public Task<SyncRunResult> RunAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref _runCalls);
            return Task.FromResult(new SyncRunResult(true, true, []));
        }

        public Task<SyncStatus> GetStatusAsync(CancellationToken ct) => Task.FromResult(new SyncStatus(null, [], 0, 0));
        public Task<IReadOnlyList<SyncItemToFix>> ListItemsToFixAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<SyncItemToFix>>([]);
        public Task AcceptRepairAsync(Guid periodId, CancellationToken ct) => Task.CompletedTask;
        public Task SetPassphraseAsync(string passphrase, CancellationToken ct) => Task.CompletedTask;
        public Task<SyncJoinState> GetJoinStateAsync(CancellationToken ct) => Task.FromResult(SyncJoinState.Joined);
        public Task JoinAsync(SyncJoinChoice choice, CancellationToken ct) => Task.CompletedTask;
        public Task DisconnectAsync(CancellationToken ct) => Task.CompletedTask;
        public Task ExportPlainAsync(Stream rcsync, Stream zipOut, string passphrase, CancellationToken ct) => Task.CompletedTask;
        public Task ReencryptAsync(Stream zipIn, Stream rcsyncOut, string passphrase, CancellationToken ct) => Task.CompletedTask;
    }
}

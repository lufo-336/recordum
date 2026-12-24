using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Backup;
using Recordum.Data;
using Recordum.Data.Backup;
using Recordum.Data.Sync;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Tests.Services;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>I backup automatici del telefono: due file, scelti una volta e riscritti a turno. Riscrivere un file di Drive prima
/// lo svuota, e Android può chiudere l'app a metà: qualunque cosa succeda, <b>l'ultimo file buono non si tocca</b>.</summary>
public sealed class PhoneBackupDocumentsTests : IDisposable
{
    private const string One = "Recordum telefono 1.recbak";
    private const string Two = "Recordum telefono 2.recbak";

    private readonly IDisposable _italian = TestCulture.Pin();
    private readonly string _temp = Path.Combine(Path.GetTempPath(), $"recordum-phone-auto-{Guid.NewGuid():N}");
    private readonly FakeDocumentStore _store = new();
    private readonly AutoBackupGate _gate = new();
    private readonly FakeAppSettingService _settings = new();
    private readonly ServiceProvider _services;
    private readonly PhoneBackupDocuments _documents;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public PhoneBackupDocumentsTests()
    {
        _services = new ServiceCollection().AddScoped<IAppSettingService>(_ => _settings).BuildServiceProvider();
        _documents = NewDocuments();
    }

    public void Dispose()
    {
        _services.Dispose();
        _italian.Dispose();
        if (Directory.Exists(_temp)) Directory.Delete(_temp, recursive: true);
    }

    /// <summary>Uno nuovo = l'app riavviata: quello che sa sta nelle impostazioni.</summary>
    private PhoneBackupDocuments NewDocuments() =>
        new(_store.PickSaveAsync, _store.ReopenAsync, _services.GetRequiredService<IServiceScopeFactory>(), _gate, _temp)
        {
            RereadAfter = [TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(1)],
        };

    private static byte[] Bytes(byte seed) => [.. Enumerable.Range(0, 200_000).Select(i => (byte)(i * 7 + seed))];

    /// <summary>Quello che fa <see cref="BackupService"/>: scrive la copia nel posto indicato, poi la consegna.</summary>
    private static async Task<string> BackupAsync(PhoneBackupDocuments documents, byte[] content)
    {
        var place = (await documents.NextAsync(Ct))!;
        await File.WriteAllBytesAsync(place.Path, content, Ct);
        await place.Options.DeliverAsync!(Ct);
        return place.Options.LoggedPath!;
    }

    private async Task<(FakeFile One, FakeFile Two)> ChosenAsync()
    {
        (await _documents.PickAsync(Ct)).Should().Be(AutoBackupFilesPick.Chosen);
        return (_store.Files[^2], _store.Files[^1]);
    }

    private IEnumerable<string> Copies() => Directory.Exists(_temp) ? Directory.EnumerateFileSystemEntries(_temp) : [];

    [Fact]
    public async Task Until_someone_chooses_there_is_no_place()
    {
        _documents.IsAvailable.Should().BeTrue();
        (await _documents.GetAsync(Ct)).Should().BeNull();
        (await _documents.NextAsync(Ct)).Should().BeNull();
        _store.Asked.Should().BeEmpty("il selettore si apre solo quando l'utente lo chiede");
    }

    [Fact]
    public async Task Choosing_asks_for_two_files_once_and_remembers_them_after_a_restart()
    {
        var (one, two) = await ChosenAsync();

        _store.Asked.Should().Equal(One, Two);
        (one.Kept, two.Kept).Should().Be((true, true), "domani si riscrivono senza chiedere");
        _store.StillOpen.Should().Be(0);
        (one.Writes, two.Writes).Should().Be((0, 0));
        var expected = new AutoBackupFiles(One, Two, AutoBackupFilesPlace.GoogleDrive);
        (await _documents.GetAsync(Ct)).Should().Be(expected);
        (await NewDocuments().GetAsync(Ct)).Should().Be(expected);
    }

    [Theory]
    [InlineData(FakeDocumentStore.Drive, FakeDocumentStore.Drive, AutoBackupFilesPlace.GoogleDrive)]
    [InlineData(FakeDocumentStore.Phone, FakeDocumentStore.Phone, AutoBackupFilesPlace.ThisPhone)]
    [InlineData("com.android.providers.downloads.documents", FakeDocumentStore.Phone, AutoBackupFilesPlace.ThisPhone)]
    [InlineData("com.android.providers.media.documents", "com.android.providers.media.documents", AutoBackupFilesPlace.ThisPhone)]
    [InlineData(FakeDocumentStore.Drive, FakeDocumentStore.Phone, AutoBackupFilesPlace.Elsewhere)]
    [InlineData("com.microsoft.skydrive.content.StorageAccessProvider", "com.microsoft.skydrive.content.StorageAccessProvider", AutoBackupFilesPlace.Elsewhere)]
    [InlineData("", "", AutoBackupFilesPlace.Elsewhere)]
    public async Task It_knows_where_the_two_files_are(string first, string second, AutoBackupFilesPlace place)
    {
        _store.Provider = first;
        _store.Answers.Enqueue(_store.Add(One));
        _store.Provider = second;
        _store.Answers.Enqueue(_store.Add(Two));

        await _documents.PickAsync(Ct);

        (await _documents.GetAsync(Ct))!.Place.Should().Be(place, "solo su Drive si puo' dire che li carica l'app Drive");
    }

    [Fact]
    public async Task Backups_take_turns_one_two_one()
    {
        var (one, two) = await ChosenAsync();

        (await BackupAsync(_documents, Bytes(1))).Should().Be(One);
        one.Content.Should().Equal(Bytes(1));
        two.Writes.Should().Be(0);

        (await BackupAsync(NewDocuments(), Bytes(2))).Should().Be(Two, "anche dopo un riavvio");
        (await BackupAsync(NewDocuments(), Bytes(3))).Should().Be(One);

        one.Content.Should().Equal(Bytes(3));
        two.Content.Should().Equal(Bytes(2));
        _store.Asked.Should().HaveCount(2, "il selettore si apre solo per scegliere");
        _store.StillOpen.Should().Be(0);
        Copies().Should().BeEmpty();
    }

    [Fact]
    public async Task The_copy_is_written_in_the_temp_folder_of_the_app_and_nothing_is_opened_before_the_delivery()
    {
        var (one, two) = await ChosenAsync();

        var place = (await _documents.NextAsync(Ct))!;

        Path.GetDirectoryName(place.Path).Should().Be(_temp, "mai la cartella temporanea di sistema");
        (await _documents.NextAsync(Ct))!.Path.Should().NotBe(place.Path);
        place.Options.Kind.Should().Be(BackupKind.Auto);
        (one.Writes, two.Writes).Should().Be((0, 0), "un backup che non riesce a nascere non deve aver svuotato niente");
    }

    [Fact]
    public async Task After_a_write_cut_short_the_good_file_is_intact_and_the_next_backup_tries_the_same_file_again()
    {
        var (one, two) = await ChosenAsync();
        await BackupAsync(_documents, Bytes(1));
        await BackupAsync(_documents, Bytes(2));
        one.BreaksAfter = 1000;

        for (var attempt = 0; attempt < 2; attempt++)
        {
            await FluentActions.Awaiting(() => BackupAsync(NewDocuments(), Bytes(3)))
                .Should().ThrowAsync<IOException>("un guasto di Android non e' una IOException, ma e' il file che va sistemato");
            one.Content.Should().HaveCount(1000);
            two.Content.Should().Equal(Bytes(2));
            two.Writes.Should().Be(1, "l'ultimo buono non si apre nemmeno");
            Copies().Should().BeEmpty();
        }

        one.BreaksAfter = null;
        (await BackupAsync(NewDocuments(), Bytes(4))).Should().Be(One);
        one.Content.Should().Equal(Bytes(4));
        (await BackupAsync(NewDocuments(), Bytes(5))).Should().Be(Two);
        _store.StillOpen.Should().Be(0);
    }

    [Fact]
    public async Task A_file_that_kept_less_than_it_was_given_is_not_a_backup()
    {
        // Il posto dice «fatto» ma ha tenuto meta' file: si rilegge apposta per questo.
        var (one, two) = await ChosenAsync();
        await BackupAsync(_documents, Bytes(1));
        two.KeepsOnly = 100_000;

        await FluentActions.Awaiting(() => BackupAsync(_documents, Bytes(2))).Should().ThrowAsync<IOException>();

        one.Content.Should().Equal(Bytes(1));
        (await _documents.NextAsync(Ct))!.Options.LoggedPath.Should().Be(Two);
        Copies().Should().BeEmpty();
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public async Task Right_after_the_write_the_place_may_still_show_the_old_content(int staleReads, bool delivered)
    {
        var (one, _) = await ChosenAsync();
        await BackupAsync(_documents, Bytes(1));
        await BackupAsync(_documents, Bytes(2));
        one.StaleReads = staleReads;

        var backup = () => BackupAsync(_documents, Bytes(3));

        if (delivered) await backup.Should().NotThrowAsync("si rilegge una volta subito e una dopo ogni attesa");
        else await backup.Should().ThrowAsync<IOException>();
        (await _documents.NextAsync(Ct))!.Options.LoggedPath.Should().Be(delivered ? Two : One);
    }

    [Fact]
    public async Task A_file_that_is_gone_or_no_longer_allowed_is_a_fault_and_never_falls_back_on_the_good_one()
    {
        var (one, two) = await ChosenAsync();
        await BackupAsync(_documents, Bytes(1));
        two.Deleted = true;

        await FluentActions.Awaiting(() => BackupAsync(_documents, Bytes(2))).Should().ThrowAsync<IOException>();
        _store.Files.Remove(two);   // e il segnalibro non si legge piu'
        await FluentActions.Awaiting(() => BackupAsync(_documents, Bytes(2))).Should().ThrowAsync<IOException>();

        one.Content.Should().Equal(Bytes(1));
        one.Writes.Should().Be(1);
        Copies().Should().BeEmpty();
    }

    [Fact]
    public async Task Closing_the_app_during_the_write_is_not_a_fault()
    {
        var (one, two) = await ChosenAsync();
        await BackupAsync(_documents, Bytes(1));
        two.BreaksAfter = 1000;
        two.BreaksWith = new OperationCanceledException();

        await FluentActions.Awaiting(() => BackupAsync(_documents, Bytes(2))).Should().ThrowAsync<OperationCanceledException>();

        one.Content.Should().Equal(Bytes(1));
        (await _documents.NextAsync(Ct))!.Options.LoggedPath.Should().Be(Two);
        Copies().Should().BeEmpty();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Closing_either_picker_changes_nothing_and_leaves_no_empty_file_behind(int closed)
    {
        var (one, two) = await ChosenAsync();
        await BackupAsync(_documents, Bytes(1));
        if (closed == 2) _store.Answers.Enqueue(_store.Add(One));   // un file nuovo, ancora vuoto
        _store.Answers.Enqueue(null);

        (await _documents.PickAsync(Ct)).Should().Be(AutoBackupFilesPick.Cancelled);

        _store.Asked.Should().HaveCount(2 + closed, "chiuso il primo, il secondo non si apre");
        _store.Files.Skip(2).Where(f => !f.Deleted || f.Kept).Should().BeEmpty();
        (one.Kept, two.Kept, one.Deleted, two.Deleted).Should().Be((true, true, false, false));
        _store.StillOpen.Should().Be(0);
        (await BackupAsync(_documents, Bytes(2))).Should().Be(Two, "vale ancora la scelta di prima");
    }

    [Fact]
    public async Task Closing_the_second_picker_never_deletes_a_file_that_has_something_inside()
    {
        // Il selettore lascia scegliere anche un file che c'e' gia'.
        var precious = _store.Add("tesi.recbak", [1, 2, 3]);
        _store.Answers.Enqueue(precious);
        _store.Answers.Enqueue(null);

        (await _documents.PickAsync(Ct)).Should().Be(AutoBackupFilesPick.Cancelled);

        precious.Deleted.Should().BeFalse();
        precious.Content.Should().Equal(1, 2, 3);
        precious.Kept.Should().BeFalse("il permesso non serve piu'");
        (await _documents.GetAsync(Ct)).Should().BeNull();
    }

    [Fact]
    public async Task Closing_the_second_picker_after_picking_a_file_already_in_use_leaves_it_in_use()
    {
        var (one, _) = await ChosenAsync();
        _store.Answers.Enqueue(one);   // ancora vuoto: nessun backup e' partito
        _store.Answers.Enqueue(null);

        (await _documents.PickAsync(Ct)).Should().Be(AutoBackupFilesPick.Cancelled);

        (one.Kept, one.Deleted).Should().Be((true, false));
        (await BackupAsync(_documents, Bytes(1))).Should().Be(One);
    }

    [Fact]
    public async Task An_empty_file_that_cannot_be_deleted_does_not_spoil_the_answer()
    {
        var leftover = _store.Add(One);
        leftover.CannotBeDeleted = true;
        _store.Answers.Enqueue(leftover);
        _store.Answers.Enqueue(null);

        (await _documents.PickAsync(Ct)).Should().Be(AutoBackupFilesPick.Cancelled);

        leftover.Kept.Should().BeFalse();
        _store.StillOpen.Should().Be(0);
    }

    [Fact]
    public async Task The_same_file_twice_is_refused()
    {
        var file = _store.Add(One);
        _store.Answers.Enqueue(file);
        _store.Answers.Enqueue(file);

        (await _documents.PickAsync(Ct)).Should().Be(AutoBackupFilesPick.SameFile);

        (await _documents.GetAsync(Ct)).Should().BeNull();
        (file.Kept, file.Deleted).Should().Be((false, true), "e' vuoto e non serve a nessuno");
        _store.StillOpen.Should().Be(0);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    public async Task A_place_that_does_not_let_the_file_be_kept_is_refused(int which, bool throws)
    {
        var refused = _store.Add(which == 1 ? One : Two);
        if (throws) refused.KeepFails = new InvalidOperationException("java.lang.SecurityException: No persistable permission grants found");
        else refused.CannotBeKept = true;
        if (which == 2) _store.Answers.Enqueue(_store.Add(One));
        _store.Answers.Enqueue(refused);

        (await _documents.PickAsync(Ct)).Should().Be(AutoBackupFilesPick.NotReusable);

        _store.Asked.Should().HaveCount(which, "se il primo non va, il secondo non si chiede");
        _store.Files.Should().OnlyContain(f => f.Deleted && !f.Kept);
        (await _documents.GetAsync(Ct)).Should().BeNull();
        _store.StillOpen.Should().Be(0);
    }

    [Fact]
    public async Task A_file_in_use_that_cannot_be_kept_again_stays_in_use()
    {
        var (one, two) = await ChosenAsync();
        await BackupAsync(_documents, Bytes(1));
        one.KeepFails = new InvalidOperationException("java.lang.SecurityException");
        _store.Answers.Enqueue(one);

        (await _documents.PickAsync(Ct)).Should().Be(AutoBackupFilesPick.NotReusable);

        (one.Kept, two.Kept).Should().Be((true, true), "vale ancora la scelta di prima");
        one.Content.Should().Equal(Bytes(1));
    }

    [Fact]
    public async Task A_new_choice_lets_the_old_files_go_without_touching_them()
    {
        var (one, two) = await ChosenAsync();
        await BackupAsync(_documents, Bytes(1));
        await BackupAsync(_documents, Bytes(2));

        var (three, four) = await ChosenAsync();

        (one.Kept, two.Kept, three.Kept, four.Kept).Should().Be((false, false, true, true));
        (one.Deleted, two.Deleted).Should().Be((false, false), "sono backup dell'utente");
        one.Content.Should().Equal(Bytes(1));
        two.Content.Should().Equal(Bytes(2));
        await BackupAsync(_documents, Bytes(3));
        three.Content.Should().Equal(Bytes(3));
        _store.StillOpen.Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_new_choice_that_keeps_the_good_file_still_does_not_touch_it(bool goodOneFirst)
    {
        var (one, two) = await ChosenAsync();
        await BackupAsync(_documents, Bytes(1));
        await BackupAsync(_documents, Bytes(2));
        var three = _store.Add("nuovo.recbak");
        _store.Answers.Enqueue(goodOneFirst ? two : three);
        _store.Answers.Enqueue(goodOneFirst ? three : two);

        (await _documents.PickAsync(Ct)).Should().Be(AutoBackupFilesPick.Chosen);

        (one.Kept, two.Kept, three.Kept).Should().Be((false, true, true));
        (await BackupAsync(_documents, Bytes(3))).Should().Be("nuovo.recbak");
        two.Content.Should().Equal(Bytes(2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Choosing_the_same_two_files_again_does_not_lose_track_of_the_good_one(bool swapped)
    {
        // Pieni tutti e due, in un posto che non dice la data: qual e' l'ultimo buono lo sa solo la scelta di prima.
        var (one, two) = await ChosenAsync();
        await BackupAsync(_documents, Bytes(1));
        await BackupAsync(_documents, Bytes(2));
        _store.Answers.Enqueue(swapped ? two : one);
        _store.Answers.Enqueue(swapped ? one : two);

        (await _documents.PickAsync(Ct)).Should().Be(AutoBackupFilesPick.Chosen);

        (one.Kept, two.Kept).Should().Be((true, true));
        (await BackupAsync(_documents, Bytes(3))).Should().Be(One);
        two.Content.Should().Equal(Bytes(2));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task With_two_files_that_already_have_a_backup_inside_the_older_one_goes_first(bool olderFirst)
    {
        // Dopo un ripristino su un telefono nuovo si riscelgono i due file di prima: quello piu' recente va difeso.
        var older = _store.Add("a.recbak", Bytes(1), new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero));
        var newer = _store.Add("b.recbak", Bytes(2), new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero));
        _store.Answers.Enqueue(olderFirst ? older : newer);
        _store.Answers.Enqueue(olderFirst ? newer : older);
        await _documents.PickAsync(Ct);

        (await BackupAsync(_documents, Bytes(3))).Should().Be("a.recbak");

        newer.Content.Should().Equal(Bytes(2));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task With_one_file_that_already_has_a_backup_inside_the_empty_one_goes_first(bool fullFirst)
    {
        var full = _store.Add("a.recbak", Bytes(1));   // un posto che non dice la data
        var empty = _store.Add("b.recbak", modified: new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero));
        _store.Answers.Enqueue(fullFirst ? full : empty);
        _store.Answers.Enqueue(fullFirst ? empty : full);
        await _documents.PickAsync(Ct);

        (await BackupAsync(_documents, Bytes(3))).Should().Be("b.recbak");

        full.Content.Should().Equal(Bytes(1));
    }

    [Fact]
    public async Task A_choice_made_while_a_backup_is_running_waits_for_it_and_is_not_overwritten()
    {
        var (one, _) = await ChosenAsync();
        Task<AutoBackupFilesPick> picking;
        using (await _gate.EnterAsync(Ct))   // il giro in corso, come lo scheduler
        {
            var place = (await _documents.NextAsync(Ct))!;
            picking = _documents.PickAsync(Ct);
            await Task.Delay(100, Ct);
            _store.Asked.Should().HaveCount(4, "i selettori si aprono subito, un backup in corso non li ferma");
            picking.IsCompleted.Should().BeFalse("la scelta nuova vale da quando il giro finisce");

            await File.WriteAllBytesAsync(place.Path, Bytes(1), Ct);
            await place.Options.DeliverAsync!(Ct);
            one.Content.Should().Equal(Bytes(1));
        }

        (await picking.WaitAsync(TimeSpan.FromSeconds(30), Ct)).Should().Be(AutoBackupFilesPick.Chosen);
        await BackupAsync(_documents, Bytes(2));
        _store.Files[2].Content.Should().Equal(Bytes(2));
        one.Content.Should().Equal(Bytes(1));
        one.Kept.Should().BeFalse();
    }

    [Fact]
    public async Task A_delivery_for_the_old_choice_does_not_vouch_for_the_files_of_the_new_one()
    {
        // Oltre al cancello: qui il file appena scritto era il primo e nella scelta nuova e' il secondo. Segnare buono il primo
        // manderebbe il backup dopo proprio sull'unico file buono.
        var (one, _) = await ChosenAsync();
        var place = (await _documents.NextAsync(Ct))!;
        var other = _store.Add(Two);
        _store.Answers.Enqueue(other);
        _store.Answers.Enqueue(one);
        (await _documents.PickAsync(Ct)).Should().Be(AutoBackupFilesPick.Chosen);

        await File.WriteAllBytesAsync(place.Path, Bytes(1), Ct);
        await place.Options.DeliverAsync!(Ct);
        await BackupAsync(_documents, Bytes(2));

        one.Content.Should().Equal(Bytes(1));
        other.Content.Should().Equal(Bytes(2));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("non e' json")]
    public async Task A_choice_that_cannot_be_read_counts_as_not_made(string saved)
    {
        await _settings.SetAsync(PhoneBackupDocuments.SettingKey, saved, Ct);

        (await _documents.GetAsync(Ct)).Should().BeNull("la pagina deve aprirsi e lasciar scegliere di nuovo");
        (await _documents.NextAsync(Ct)).Should().BeNull();
        await ChosenAsync();
        (await _documents.GetAsync(Ct)).Should().NotBeNull();
    }

    [Fact]
    public void The_two_files_belong_to_this_device()
    {
        // RestoreService tiene quelle del dispositivo che ripristina, l'unione non le porta.
        SyncCatalog.TravellingSettingKeys.Should().NotContain(PhoneBackupDocuments.SettingKey);
    }

    private sealed class Passphrase(string value) : IAutoBackupKeyStore
    {
        public bool HasKey() => true;
        public void WriteKey(string passphrase) { }
        public void DeleteKey() { }
        public string? ReadKey() => value;
    }

    [Fact]
    public async Task A_real_backup_written_to_the_two_files_restores_on_a_computer()
    {
        const string pass = "passphrase-1234567890";
        var phone = new PrivateDbHost("phone-auto-backup", s =>
        {
            s.AddRecordumPhoneShell();
            s.AddSingleton(sp => new PhoneBackupDocuments(_store.PickSaveAsync, _store.ReopenAsync,
                sp.GetRequiredService<IServiceScopeFactory>(), sp.GetRequiredService<AutoBackupGate>(), _temp));
            s.AddSingleton<IAutoBackupKeyStore>(new Passphrase(pass));
        });
        await using var onPhone = phone.Provider.CreateAsyncScope();
        await HabitCaseSeeds.SeedAsync(onPhone.ServiceProvider, HabitCase.Series);
        await HabitCaseSeeds.SeedAsync(onPhone.ServiceProvider, HabitCase.Journal);
        var scheduler = onPhone.ServiceProvider.GetRequiredService<IBackupScheduler>();
        (await scheduler.RunDueAsync(Ct)).Should().Be(BackupRunOutcome.NoPlace);

        await onPhone.ServiceProvider.GetRequiredService<IAutoBackupDocuments>().PickAsync(Ct);
        (await scheduler.RunDueAsync(Ct)).Should().Be(BackupRunOutcome.Created);
        (await scheduler.RunDueAsync(Ct)).Should().Be(BackupRunOutcome.NotDue);
        (await scheduler.RunNowAsync(Ct)).Should().Be(BackupRunOutcome.Created);

        var history = await onPhone.ServiceProvider.GetRequiredService<IBackupLogService>().ListAsync(10, Ct);
        history.Select(h => (h.Path, h.SizeBytes)).Should().BeEquivalentTo(
            _store.Files.Select(f => (f.Name, (long)f.Content.Length)));

        var computer = new PrivateDbHost("computer-restore");
        Directory.CreateDirectory(_temp);
        var file = Path.Combine(_temp, "da-drive.recbak");
        await File.WriteAllBytesAsync(file, _store.Files[1].Content, Ct);
        await using (var onComputer = computer.Provider.CreateAsyncScope())
            await onComputer.ServiceProvider.GetRequiredService<IRestoreService>()
                .RestoreAsync(file, pass, new RestoreOptions(SkipSafetySnapshot: true), Ct);

        // Dopo un ripristino il database resta chiuso finché l'app non si riavvia.
        var restarted = new PrivateDbHost("computer-restore", dataDirectory: computer.Provider.GetRequiredService<RecordumOptions>().DataDirectory);
        (await CountsAsync(restarted)).Should().Be(await CountsAsync(phone));
        (await CountsAsync(restarted)).Completions.Should().BePositive();
        await using var after = restarted.Provider.CreateAsyncScope();
        (await after.ServiceProvider.GetRequiredService<IAppSettingService>().GetAsync(PhoneBackupDocuments.SettingKey, Ct))
            .Should().BeNull("i file del telefono non sono quelli del computer");
    }

    private static async Task<(int Habits, int Completions, int Notes, string Names)> CountsAsync(PrivateDbHost host)
    {
        await using var db = await host.Provider.GetRequiredService<IDbContextFactory<RecordumDbContext>>().CreateDbContextAsync(Ct);
        return (await db.HabitNodes.CountAsync(Ct), await db.Completions.CountAsync(Ct), await db.Notes.CountAsync(Ct),
            string.Join(", ", await db.HabitNodes.Select(h => h.Name).OrderBy(n => n).ToListAsync(Ct)));
    }
}

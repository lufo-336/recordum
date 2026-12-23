using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Core.Text;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen.Journal;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen;

/// <summary>Onda 5, Task 6: "Scatta" nel composer del diario. Lo scatto passa dallo stesso import di "Dalla galleria"
/// (stessi errori) e il file temporaneo della fotocamera si cancella sempre, anche quando l'import fallisce.</summary>
public class JournalQuickEntryCameraTests
{
    private static HabitNode Journal() => new()
    {
        Id = Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = HabitType.Journal, Name = "Food diary",
    };

    private static (JournalQuickEntryViewModel Sut, FakePhotoImporter Importer, FakeOpenFileDialog Dialog) BuildWithDialog(ICameraCapture? camera)
    {
        var notes = new FakeNoteService();
        var importer = new FakePhotoImporter();
        var dialog = new FakeOpenFileDialog();
        var sut = new JournalQuickEntryViewModel(new FakeDiaryService(notes), notes, new FakeAttachmentService(), importer,
            new FakeTagService(), dialog, new FakeConfirmationDialog(), new FakeClock(),
            new FakeAppSettingService(), camera);
        return (sut, importer, dialog);
    }

    private static (JournalQuickEntryViewModel Sut, FakePhotoImporter Importer) Build(ICameraCapture? camera)
    {
        var (sut, importer, _) = BuildWithDialog(camera);
        return (sut, importer);
    }

    [Fact]
    public void Capture_is_offered_only_with_an_available_camera()
    {
        Build(new FakeCameraCapture(isAvailable: true)).Sut.CanCapturePhoto.Should().BeTrue();
        Build(new FakeCameraCapture(isAvailable: false)).Sut.CanCapturePhoto.Should().BeFalse("il computer non scatta");
        Build(null).Sut.CanCapturePhoto.Should().BeFalse("senza fotocamera il pulsante non c'è");
    }

    [Fact]
    public async Task A_shot_lands_in_the_pending_photos_and_its_temp_file_is_deleted()
    {
        var camera = new FakeCameraCapture();
        var (sut, importer) = Build(camera);
        await sut.LoadAsync(Journal(), DayBoundary.Utc, isDiaryMode: false);
        var temp = camera.CaptureToNewTempFile();

        await sut.TakePhotoCommand.ExecuteAsync(null);

        importer.ImportCalls.Should().Equal(temp);
        sut.PendingPhotos.Should().ContainSingle();
        sut.ErrorMessage.Should().BeNull();
        File.Exists(temp).Should().BeFalse("lo scatto in chiaro non resta in TempDirectory");
    }

    [Fact]
    public async Task A_rejected_shot_shows_the_import_error_and_its_temp_file_is_still_deleted()
    {
        var camera = new FakeCameraCapture();
        var (sut, importer) = Build(camera);
        await sut.LoadAsync(Journal(), DayBoundary.Utc, isDiaryMode: false);
        var temp = camera.CaptureToNewTempFile();
        var name = Path.GetFileName(temp);
        importer.ThrowOnImport[temp] = new PhotoImportException(name, PhotoImportFailure.TooManyPixels);

        await sut.TakePhotoCommand.ExecuteAsync(null);

        sut.PendingPhotos.Should().BeEmpty();
        sut.ErrorMessage.Should().Be(string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Diario_QuickEntry_Error_PhotoTooManyPixels, name),
            "stesso messaggio di \"Dalla galleria\"");
        File.Exists(temp).Should().BeFalse();
    }

    [Fact]
    public async Task A_cancelled_shot_changes_nothing()
    {
        var camera = new FakeCameraCapture { Next = new CameraCaptureResult(CameraCaptureStatus.Cancelled) };
        var (sut, importer) = Build(camera);
        await sut.LoadAsync(Journal(), DayBoundary.Utc, isDiaryMode: false);
        sut.ActiveText = "Pranzo";

        await sut.TakePhotoCommand.ExecuteAsync(null);

        camera.Calls.Should().Be(1);
        importer.ImportCalls.Should().BeEmpty();
        sut.PendingPhotos.Should().BeEmpty();
        sut.ActiveText.Should().Be("Pranzo");
        sut.ErrorMessage.Should().BeNull();
    }

    [Fact]
    public async Task A_failed_shot_says_so_without_touching_the_photos()
    {
        var camera = new FakeCameraCapture { Next = new CameraCaptureResult(CameraCaptureStatus.Failed, ErrorMessage: "boom") };
        var (sut, importer) = Build(camera);
        await sut.LoadAsync(Journal(), DayBoundary.Utc, isDiaryMode: false);

        await sut.TakePhotoCommand.ExecuteAsync(null);

        importer.ImportCalls.Should().BeEmpty();
        sut.PendingPhotos.Should().BeEmpty();
        sut.ErrorMessage.Should().Be(Strings.Diario_QuickEntry_Error_CameraFailed, "mai il messaggio grezzo");
    }

    [Fact]
    public async Task An_unavailable_shot_shows_the_camera_error_without_touching_the_photos()
    {
        var camera = new FakeCameraCapture { Next = new CameraCaptureResult(CameraCaptureStatus.Unavailable) };
        var (sut, importer) = Build(camera);
        await sut.LoadAsync(Journal(), DayBoundary.Utc, isDiaryMode: false);

        await sut.TakePhotoCommand.ExecuteAsync(null);

        importer.ImportCalls.Should().BeEmpty();
        sut.PendingPhotos.Should().BeEmpty();
        sut.ErrorMessage.Should().Be(Strings.Diario_QuickEntry_Error_CameraFailed);
    }

    [Fact]
    public async Task TrySaveAsync_returns_false_while_a_shot_is_in_flight_and_true_after_a_real_save()
    {
        var camera = new FakeCameraCapture { Gate = new TaskCompletionSource() };
        var (sut, _) = Build(camera);
        await sut.LoadAsync(Journal(), DayBoundary.Utc, isDiaryMode: false);
        (await sut.TrySaveAsync(CancellationToken.None)).Should().BeFalse("senza testo né foto non salva");

        sut.Draft = "Pranzo";
        var temp = camera.CaptureToNewTempFile();
        var shot = sut.TakePhotoCommand.ExecuteAsync(null);
        (await sut.TrySaveAsync(CancellationToken.None)).Should().BeFalse("durante lo scatto Salva non scrive");

        camera.Gate.SetResult();
        await shot;

        (await sut.TrySaveAsync(CancellationToken.None)).Should().BeTrue("dopo lo scatto salva la voce e la foto");
        sut.PendingPhotos.Should().BeEmpty();
        File.Exists(temp).Should().BeFalse();
    }

    [Fact]
    public async Task Cancelling_during_import_leaves_no_pending_photo_and_deletes_the_temp_file()
    {
        var camera = new FakeCameraCapture();
        var (sut, importer) = Build(camera);
        await sut.LoadAsync(Journal(), DayBoundary.Utc, isDiaryMode: false);
        var temp = camera.CaptureToNewTempFile();
        using var cts = new CancellationTokenSource();
        var importStarted = new TaskCompletionSource();
        var importGate = new TaskCompletionSource();
        importer.OnImport = async ct =>
        {
            importStarted.SetResult();
            await importGate.Task.WaitAsync(ct);
        };

        var shot = sut.TakePhotoAsync(cts.Token);
        await importStarted.Task;
        cts.Cancel();

        Func<Task> act = () => shot;
        await act.Should().ThrowAsync<OperationCanceledException>();
        sut.PendingPhotos.Should().BeEmpty();
        sut.IsInserting.Should().BeFalse();
        File.Exists(temp).Should().BeFalse("anche se annullato durante l'import il file temporaneo sparisce");
    }

    [Fact]
    public async Task While_a_shot_is_in_flight_AddPhoto_cannot_execute_and_vice_versa()
    {
        var camera = new FakeCameraCapture { Gate = new TaskCompletionSource() };
        var (sut, _, dialog) = BuildWithDialog(camera);
        await sut.LoadAsync(Journal(), DayBoundary.Utc, isDiaryMode: false);

        sut.AddPhotoCommand.CanExecute(null).Should().BeTrue();
        sut.TakePhotoCommand.CanExecute(null).Should().BeTrue();

        var shot = sut.TakePhotoCommand.ExecuteAsync(null);
        sut.AddPhotoCommand.CanExecute(null).Should().BeFalse("scatto e galleria non partono insieme");
        sut.TakePhotoCommand.CanExecute(null).Should().BeFalse();
        await sut.AddPhotoCommand.ExecuteAsync(null);
        camera.Gate.SetResult();
        await shot;

        sut.AddPhotoCommand.CanExecute(null).Should().BeTrue();
        sut.TakePhotoCommand.CanExecute(null).Should().BeTrue();

        var galleryGate = new TaskCompletionSource<string[]>();
        dialog.PendingMultiple = galleryGate.Task;
        var gallery = sut.AddPhotoCommand.ExecuteAsync(null);
        sut.TakePhotoCommand.CanExecute(null).Should().BeFalse("galleria e scatto non partono insieme");
        sut.AddPhotoCommand.CanExecute(null).Should().BeFalse();
        galleryGate.SetResult([]);
        await gallery;

        sut.TakePhotoCommand.CanExecute(null).Should().BeTrue();
        sut.AddPhotoCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task While_the_camera_is_open_the_composer_is_busy_like_an_insert()
    {
        var camera = new FakeCameraCapture { Gate = new TaskCompletionSource() };
        var (sut, _) = Build(camera);
        await sut.LoadAsync(Journal(), DayBoundary.Utc, isDiaryMode: false);
        camera.CaptureToNewTempFile();

        var shot = sut.TakePhotoCommand.ExecuteAsync(null);
        sut.IsInserting.Should().BeTrue("giorno, Modifica e Annulla aspettano la foto");
        camera.Gate.SetResult();
        await shot;

        sut.IsInserting.Should().BeFalse();
        sut.PendingPhotos.Should().ContainSingle();
    }

    [Fact]
    public async Task In_diary_mode_a_shot_is_referenced_in_the_text_like_a_gallery_photo()
    {
        var camera = new FakeCameraCapture();
        var (sut, _) = Build(camera);
        await sut.LoadAsync(Journal(), DayBoundary.Utc, isDiaryMode: true);
        sut.ActiveText = "Cena";
        camera.CaptureToNewTempFile();

        await sut.TakePhotoCommand.ExecuteAsync(null);

        var photo = sut.PendingPhotos.Should().ContainSingle().Subject;
        sut.ActiveText.Should().Be("Cena\n" + PhotoRefs.Format(photo.Id, photo.Filename) + "\n");
    }

    [Fact]
    public async Task CapturePhotoAsync_puts_the_reference_at_the_caret_and_returns_null_when_cancelled()
    {
        var camera = new FakeCameraCapture();
        var (sut, _) = Build(camera);
        await sut.LoadAsync(Journal(), DayBoundary.Utc, isDiaryMode: true);
        var temp = camera.CaptureToNewTempFile();

        var result = await sut.CapturePhotoAsync("ab\ncd", 3, CancellationToken.None);

        var photo = sut.PendingPhotos.Should().ContainSingle().Subject;
        var refLine = PhotoRefs.Format(photo.Id, photo.Filename) + "\n";
        result.Should().Be(("ab\n" + refLine + "cd", 3 + refLine.Length));
        File.Exists(temp).Should().BeFalse();

        camera.Next = new CameraCaptureResult(CameraCaptureStatus.Cancelled);
        (await sut.CapturePhotoAsync("x", 1, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task The_habit_screen_hands_its_camera_to_the_composer()
    {
        // Parametro muto (CLAUDE.md §7): con la fotocamera di default (nessuna) il composer non scatta, con una vera sì.
        foreach (var (camera, expected) in new (ICameraCapture?, bool)[] { (null, false), (new FakeCameraCapture(), true) })
        {
            var sut = HabitScreenViewModelTests.CreateSut(out var nodes, out _, out _, out _, out _, out _, out _, out _,
                out var uiPrefs, editorAvailable: false, camera: camera);
            var node = HabitScreenViewModelTests.AddJournal(nodes, "Food diary");
            await uiPrefs.SetAsync(node.Id, new HabitUiPrefs { JournalGesture = JournalPrimaryGesture.QuickNote });

            await sut.LoadAsync(node.Id);

            sut.JournalQuickEntry!.CanCapturePhoto.Should().Be(expected);
        }
    }
}

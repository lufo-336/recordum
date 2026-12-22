using FluentAssertions;
using Recordum.Plugins.Contracts.Export;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.Tests.Services;

/// <summary>Sul disco vero: ciò che conta è che cosa resta nella cartella dell'utente quando qualcosa va storto.</summary>
public sealed class ExportFileWriterTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("recordum-export-").FullName;

    public void Dispose()
    {
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(_dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Directory.Delete(_dir, recursive: true);
    }

    private string At(string name) => Path.Combine(_dir, name);
    private string[] Everything() => [.. Directory.GetFileSystemEntries(_dir, "*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(_dir, p)).Order(StringComparer.Ordinal)];
    private static ExportOutput Document(params byte[] bytes) => ExportOutput.Single(bytes);
    private static ExportOutput WithPhotos(string at = "images/a.jpg") => new([7], [new ExportFile(at, [1, 2])]);

    [Fact]
    public async Task The_document_ends_up_where_it_was_asked()
    {
        var saved = await ExportFileWriter.WriteAsync(At("Corsa.pdf"), Document(1, 2, 3));
        saved.Should().Be(new SavedExport(At("Corsa.pdf"), 3));
        (await File.ReadAllBytesAsync(At("Corsa.pdf"))).Should().Equal(1, 2, 3);
        Everything().Should().Equal("Corsa.pdf");
    }

    [Fact]
    public async Task A_file_the_user_agreed_to_replace_is_replaced()
    {
        await File.WriteAllBytesAsync(At("Corsa.pdf"), [9, 9, 9, 9, 9]);
        await ExportFileWriter.WriteAsync(At("Corsa.pdf"), Document(1));
        (await File.ReadAllBytesAsync(At("Corsa.pdf"))).Should().Equal(1);
        Everything().Should().Equal("Corsa.pdf");
    }

    [Fact]
    public async Task Stopped_half_way_the_file_of_before_is_still_there_whole()
    {
        await File.WriteAllBytesAsync(At("Corsa.pdf"), [9, 9]);
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();
        await FluentActions.Awaiting(() => ExportFileWriter.WriteAsync(At("Corsa.pdf"), Document(1), stop.Token)).Should().ThrowAsync<OperationCanceledException>();
        (await File.ReadAllBytesAsync(At("Corsa.pdf"))).Should().Equal(9, 9);
        Everything().Should().Equal("Corsa.pdf");
    }

    [Fact]
    public async Task What_cannot_be_replaced_says_so_and_leaves_nothing_behind()
    {
        // Una cartella con quel nome: su ogni sistema il file non può prenderne il posto (come con un foglio aperto in Excel).
        Directory.CreateDirectory(At("Corsa.csv"));
        (await FluentActions.Awaiting(() => ExportFileWriter.WriteAsync(At("Corsa.csv"), Document(1))).Should().ThrowAsync<ExportWriteException>())
            .Which.Problem.Should().Be(ExportWriteProblem.Taken);
        Everything().Should().Equal("Corsa.csv");
    }

    [Fact]
    public async Task A_folder_that_is_gone_is_told_apart()
        => (await FluentActions.Awaiting(() => ExportFileWriter.WriteAsync(Path.Combine(At("via"), "Corsa.csv"), Document(1))).Should().ThrowAsync<ExportWriteException>())
            .Which.Problem.Should().Be(ExportWriteProblem.Folder);

    [Fact]
    public async Task A_folder_without_permission_is_told_apart()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root") return;   // le ACL di Windows non si provano così
        File.SetUnixFileMode(_dir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        (await FluentActions.Awaiting(() => ExportFileWriter.WriteAsync(At("Corsa.csv"), Document(1))).Should().ThrowAsync<ExportWriteException>())
            .Which.Problem.Should().Be(ExportWriteProblem.Folder);
    }

    [Theory]
    [InlineData(28)]                        // ENOSPC
    [InlineData(unchecked((int)0x80070070))] // ERROR_DISK_FULL
    [InlineData(unchecked((int)0x80070027))] // ERROR_HANDLE_DISK_FULL
    public void A_full_disk_is_told_apart(int code)
        => ExportFileWriter.Explain(new IOException("disk", code)).Should().Be(ExportWriteProblem.Space);

    [Fact]
    public async Task With_photos_it_becomes_a_folder_with_the_document_in_it()
    {
        var saved = await ExportFileWriter.WriteAsync(At("Diario.md"), WithPhotos());
        saved.Should().Be(new SavedExport(Path.Combine(At("Diario"), "Diario.md"), 3), "il peso è quello di tutto");
        Everything().Should().Equal("Diario", Path.Combine("Diario", "Diario.md"), Path.Combine("Diario", "images"), Path.Combine("Diario", "images", "a.jpg"));
    }

    [Fact]
    public async Task A_folder_already_there_is_not_touched()
    {
        Directory.CreateDirectory(At("Diario"));
        (await ExportFileWriter.WriteAsync(At("Diario.md"), WithPhotos())).Path.Should().Be(Path.Combine(At("Diario (2)"), "Diario.md"));
        Directory.GetFileSystemEntries(At("Diario")).Should().BeEmpty();
    }

    [Theory]
    [InlineData("../fuori.jpg")]
    [InlineData("/etc/fuori.jpg")]
    [InlineData("images//a.jpg")]
    [InlineData("images/../../fuori.jpg")]
    [InlineData("images\\..\\fuori.jpg")]
    public async Task A_photo_that_points_outside_writes_nothing(string at)
    {
        await FluentActions.Awaiting(() => ExportFileWriter.WriteAsync(At("Diario.md"), WithPhotos(at))).Should().ThrowAsync<InvalidDataException>();
        Everything().Should().BeEmpty();
    }

    [Fact]
    public async Task A_folder_left_half_way_is_not_left_at_all()
    {
        // La seconda foto non si può scrivere: il suo posto è già di un file («images/a.jpg» usato come cartella).
        var output = new ExportOutput([7], [new ExportFile("images/a.jpg", [1]), new ExportFile("images/a.jpg/b.jpg", [2])]);
        await FluentActions.Awaiting(() => ExportFileWriter.WriteAsync(At("Diario.md"), output)).Should().ThrowAsync<ExportWriteException>();
        Everything().Should().BeEmpty();
    }
}

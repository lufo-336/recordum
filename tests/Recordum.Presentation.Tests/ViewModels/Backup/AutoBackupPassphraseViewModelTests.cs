using FluentAssertions;
using Recordum.Core.Abstractions.Security;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Backup;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Backup;

/// <summary>La finestrella che imposta la passphrase dei backup automatici.</summary>
public class AutoBackupPassphraseViewModelTests
{
    private const string Good = "passphrase-1234567890";

    [Theory]
    [InlineData("", "")]
    [InlineData("undici-cara", "undici-cara")]
    [InlineData(Good, "")]
    [InlineData(Good, "passphrase-OTHER-1234")]
    public async Task Too_short_or_different_it_does_not_save(string passphrase, string confirmation)
    {
        var keys = new FakeAutoBackupKeyStore();
        var vm = new AutoBackupPassphraseViewModel(keys) { Passphrase = passphrase, ConfirmPassphrase = confirmation };

        vm.SaveCommand.CanExecute(null).Should().BeFalse();
        await vm.SaveCommand.ExecuteAsync(null);   // ExecuteAsync non consulta CanExecute

        keys.Written.Should().BeNull();
        vm.IsSaved.Should().BeFalse();
    }

    [Fact]
    public void While_writing_it_says_what_is_missing()
    {
        var vm = new AutoBackupPassphraseViewModel(new FakeAutoBackupKeyStore());
        vm.Hint.Should().BeEmpty();
        vm.Passphrase = "undici-cara";
        vm.Hint.Should().Contain("11").And.Contain("12");
        vm.Passphrase = "dodici-carat";
        vm.Hint.Should().Be(Strings.Passphrase_Ok);
        vm.ConfirmPassphrase = "dodici";
        vm.Hint.Should().Be(Strings.Passphrase_Mismatch);
        vm.Passphrase = vm.ConfirmPassphrase = Good;
        vm.Hint.Should().Be(Strings.Passphrase_Strong);
    }

    [Fact]
    public async Task Saved_it_goes_to_the_keyring_off_the_calling_thread()
    {
        var keys = new RecordingKeyStore();
        var vm = new AutoBackupPassphraseViewModel(keys) { Passphrase = Good, ConfirmPassphrase = Good };

        await vm.SaveCommand.ExecuteAsync(null);

        keys.Written.Should().Be(Good);
        keys.Thread.Should().NotBe(0).And.NotBe(Environment.CurrentManagedThreadId);
        vm.IsSaved.Should().BeTrue();
        vm.ErrorMessage.Should().BeNull();
    }

    [Fact]
    public async Task A_keyring_that_refuses_leaves_the_window_open_with_a_readable_reason()
    {
        var vm = new AutoBackupPassphraseViewModel(new RecordingKeyStore { Refuses = true }) { Passphrase = Good, ConfirmPassphrase = Good };

        await vm.SaveCommand.ExecuteAsync(null);

        vm.IsSaved.Should().BeFalse();
        vm.ErrorMessage.Should().Be(Strings.Backup_Settings_KeyringUnavailable);
        vm.Passphrase.Should().Be(Good, "si può riprovare senza riscriverla");
    }

    private sealed class RecordingKeyStore : IAutoBackupKeyStore
    {
        public int Thread;
        public string? Written;
        public bool Refuses;
        public bool HasKey() => Written is not null;
        public void WriteKey(string passphrase)
        {
            if (Refuses) throw new SecretStoreUnavailableException("GLib: raw");
            Thread = Environment.CurrentManagedThreadId;
            Written = passphrase;
        }
        public void DeleteKey() { }
        public string? ReadKey() => Written;
    }
}

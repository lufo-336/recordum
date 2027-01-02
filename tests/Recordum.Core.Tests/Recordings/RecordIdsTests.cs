using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Recordum.Core.Recordings;
using Xunit;

namespace Recordum.Core.Tests.Recordings;

public sealed class RecordIdsTests
{
    private static readonly Guid Record = Guid.Parse("11111111-1111-1111-1111-11111111111a");
    private static readonly Guid Round = Guid.Parse("22222222-2222-2222-2222-22222222222b");
    private static readonly Guid Element = Guid.Parse("33333333-3333-3333-3333-33333333333c");

    /// <summary>La ricetta sta in un formato pubblico (<c>docs/formats/sync-file.md</c> §6): qui è riscritta a mano, così cambiarla per sbaglio si vede.</summary>
    [Fact]
    public void The_id_follows_the_public_recipe()
    {
        RecordIds.ForValue(Record, Round, Element).Should().Be(
            Hash("recordum-value\011111111-1111-1111-1111-11111111111A\022222222-2222-2222-2222-22222222222B\033333333-3333-3333-3333-33333333333C"));
        RecordIds.ForValue(Record, null, Element).Should().Be(
            Hash("recordum-value\011111111-1111-1111-1111-11111111111A\0\033333333-3333-3333-3333-33333333333C"));
        RecordIds.ForText(Record, null, Element).Should().Be(
            Hash("recordum-text\011111111-1111-1111-1111-11111111111A\0\033333333-3333-3333-3333-33333333333C"));
        RecordIds.ForNote(Record).Should().Be(Hash("recordum-note\011111111-1111-1111-1111-11111111111A\0\0"));
    }

    [Fact]
    public void The_same_box_has_the_same_id_on_every_device_and_another_box_another_one()
    {
        RecordIds.ForValue(Record, Round, Element).Should().Be(RecordIds.ForValue(Record, Round, Element));
        new[]
        {
            RecordIds.ForValue(Record, Round, Element), RecordIds.ForValue(Record, null, Element), RecordIds.ForValue(Record, Element, Round),
            RecordIds.ForValue(Round, Record, Element), RecordIds.ForText(Record, Round, Element), RecordIds.ForNote(Record),
        }.Should().OnlyHaveUniqueItems();
    }

    private static Guid Hash(string text) => new(SHA256.HashData(Encoding.UTF8.GetBytes(text)).AsSpan(0, 16));
}

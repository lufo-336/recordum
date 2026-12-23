using Recordum.Plugins.Contracts.Export;

namespace Recordum.Plugins.ExportEngine.Tests;

public sealed class EntryBodyTests
{
    private static string Read(string body, params ExportAttachmentRef[] photos)
        => string.Join(" | ", EntryBody.Read(new ExportEntry("", body) { Attachments = photos })
            .Select(b => b.Kind == BodyKind.Photo ? $"Photo({b.PhotoName}{(b.Photo is null ? ", missing" : "")})"
                : $"{b.Kind}{(b.Level > 0 ? b.Level : "")}[{string.Join("/", b.Lines.Select(l => string.Concat(l.Runs.Select(r => r.Text)).Trim()))}]"));

    [Fact]
    public void Lines_of_the_same_kind_stay_together_until_an_empty_one()
        => Assert.Equal("Paragraph[a/b] | Paragraph[c] | Bullets[d/e] | Quote[f/g] | Heading2[h] | Heading1[i]",
            Read("a\nb\n\nc\n- d\n- e\n> f\n> g\n## h\n# i"));

    [Fact]
    public void What_follows_a_photo_on_the_same_line_is_plain_text()
        => Assert.Equal("Bullets[uno] | Photo(lago.jpg) | Paragraph[due] | Bullets[tre]",
            Read($"- uno {SampleModel.PhotoRef()} due\n- tre", SampleModel.Photo([1])));

    [Fact]
    public void A_photo_nobody_has_keeps_the_name_it_had_in_the_text()
        => Assert.Equal("Photo(mare.jpg, missing)", Read(SampleModel.PhotoRef("mare.jpg")));

    [Fact]
    public void Blank_text_has_no_blocks() => Assert.Equal("", Read(" \n\t\n"));
}

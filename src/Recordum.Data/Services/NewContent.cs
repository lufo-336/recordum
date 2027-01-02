using Microsoft.EntityFrameworkCore;
using Recordum.Core.Content;
using Recordum.Core.Errors;
using Recordum.Core.Models;

namespace Recordum.Data.Services;

/// <summary>Il contenuto di un'abitudine che nasce, dal creatore o da un modello. Chi chiama salva.</summary>
internal static class NewContent
{
    /// <summary>Un blocco che c'è già si usa com'è adesso, e se era fuori dalla libreria ci torna: rimetterlo com'era nel modello lo cambierebbe in tutte le
    /// altre abitudini. Uno sconosciuto nasce col suo id.</summary>
    /// <returns>Quello che l'abitudine ha davvero.</returns>
    public static async Task<HabitContent> AddAsync(RecordumDbContext db, Guid habitNodeId, HabitContent wanted, CancellationToken ct)
    {
        var links = new List<HabitBlock>();
        foreach (var spec in wanted.Blocks)
        {
            var block = db.Blocks.Local.FirstOrDefault(b => b.Id == spec.Id) ?? await db.Blocks.Include(b => b.Elements).ThenInclude(e => e.UnitOfMeasure).FirstOrDefaultAsync(b => b.Id == spec.Id, ct);
            if (block is null)
            {
                block = new Block { Id = spec.Id, Name = spec.Name, RepeatKind = spec.Repeat, RepeatCount = spec.RepeatCount };
                foreach (var element in spec.Elements)
                {
                    var row = new Element { Id = element.Id, BlockId = spec.Id };
                    element.CopyTo(row);
                    block.Elements.Add(row);
                }
                db.Blocks.Add(block);
            }
            block.RemovedAt = null;
            links.Add(new HabitBlock { HabitNodeId = habitNodeId, BlockId = block.Id, Block = block, SortOrder = spec.SortOrder });
        }

        var content = new HabitContent(wanted.Loose, [.. links.Select(l => l.ToSpec())]);
        if (ContentRules.Problems(content) is { Count: > 0 } problems) throw new HabitContentException(habitNodeId, problems);
        db.Elements.AddRange(wanted.Loose.Select(e => e.ToRow(habitNodeId)));
        db.HabitBlocks.AddRange(links);
        return content;
    }
}

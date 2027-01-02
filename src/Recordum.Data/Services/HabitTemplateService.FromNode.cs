using Microsoft.EntityFrameworkCore;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Core.Templates;

namespace Recordum.Data.Services;

// La strada inversa di InstantiateAsync: da ciò che esiste al modello.
public sealed partial class HabitTemplateService
{
    public async ValueTask<Guid> CreateFromNodeAsync(Guid nodeId, CancellationToken ct = default)
    {
        HabitNode root;
        TemplatePayload payload;
        await using (var db = await dbFactory.CreateDbContextAsync(ct))
        {
            root = await db.HabitNodes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == nodeId, ct) ?? throw new HabitNodeNotFoundException(nodeId);
            payload = await (await Composition.LoadAsync(db, root, ct)).DescribeAsync(ct);
        }
        return await CreateAsync(new HabitTemplate { Name = root.Name, Description = root.Description, PayloadJson = TemplatePayloadJson.Write(payload) }, ct);
    }

    /// <summary>Un nodo con tutto quello che ha sotto, letto in poche domande al database.</summary>
    private sealed class Composition
    {
        private readonly RecordumDbContext _db;
        private readonly HabitNode _root;
        private readonly ILookup<Guid, HabitNode> _children;
        private readonly Dictionary<Guid, TemplateBlock> _blocks = [];
        private readonly HashSet<Guid> _usedUnits = [], _usedScales = [];
        private ContentRows _rows = null!;
        private Dictionary<Guid, HabitConfig> _configs = null!;
        private ILookup<Guid, Goal> _goals = null!;
        private Dictionary<Guid, UnitOfMeasure> _units = null!;
        private Dictionary<Guid, ScaleTemplate> _scales = null!;

        private Composition(RecordumDbContext db, HabitNode root, ILookup<Guid, HabitNode> children) => (_db, _root, _children) = (db, root, children);

        public static async Task<Composition> LoadAsync(RecordumDbContext db, HabitNode root, CancellationToken ct)
        {
            var children = (await db.HabitNodes.AsNoTracking().Where(n => n.ParentId != null && !n.IsArchived).OrderBy(n => n.SortOrder).ThenBy(n => n.Name).ToListAsync(ct)).ToLookup(n => n.ParentId!.Value);
            return new Composition(db, root, children);
        }

        public async Task<TemplatePayload> DescribeAsync(CancellationToken ct)
        {
            List<Guid> ids = [.. Tree(_root).Select(n => n.Id)];
            _rows = await ContentRows.LoadAsync(_db, ids, ct);
            _configs = await _db.HabitConfigs.AsNoTracking().Where(c => ids.Contains(c.HabitNodeId)).ToDictionaryAsync(c => c.HabitNodeId, ct);
            _goals = (await _db.Goals.AsNoTracking().Where(g => ids.Contains(g.HabitNodeId) && !g.IsClosed && g.PeriodType != GoalPeriodType.Fixed).OrderBy(g => g.CreatedAt).ToListAsync(ct)).ToLookup(g => g.HabitNodeId);
            _units = await _db.UnitsOfMeasure.AsNoTracking().ToDictionaryAsync(u => u.Id, ct);
            _scales = await _db.ScaleTemplates.AsNoTracking().Include(s => s.Anchors).ToDictionaryAsync(s => s.Id, ct);

            var node = Describe(_root);
            return new TemplatePayload
            {
                Node = node,
                Blocks = [.. _blocks.Values],
                Units = [.. _usedUnits.Select(id => _units[id]).Where(u => !u.IsOfficial).Select(u => new TemplateUnit(u.Code, u.Name, u.Symbol, u.Nature))],
                Scales = [.. _usedScales.Select(id => _scales[id]).Where(s => !s.IsOfficial).Select(s =>
                    new TemplateScale(s.Code, s.Name, s.MinValue, s.MaxValue, s.Precision, [.. s.Anchors.OrderBy(a => a.Value).Select(a => new TemplateAnchor(a.Value, a.Label))]))],
            };
        }

        private IEnumerable<HabitNode> Tree(HabitNode node) => _children[node.Id].SelectMany(Tree).Prepend(node);

        private TemplateNode Describe(HabitNode node)
        {
            var group = node.NodeType == NodeType.Group;
            var content = _rows.Now(node.Id);
            foreach (var block in content.Blocks) _blocks.TryAdd(block.Id, TemplateBlock.Of(block, UnitCode, ScaleCode));
            var prefs = HabitUiPrefsJson.Deserialize(node.UiPrefsJson) with { OpenColumns = null };
            return new TemplateNode
            {
                Name = node.Name,
                Description = node == _root ? null : node.Description,
                Color = node.Color,
                Icon = node.Icon,
                ResetTime = node.ResetTime,
                Elements = [.. content.Loose.Select(e => TemplateElement.Of(e, UnitCode, ScaleCode))],
                Blocks = [.. content.Blocks.Select(b => new TemplateBlockUse(b.Id, b.SortOrder))],
                Rules = !group && _configs.TryGetValue(node.Id, out var config) ? TemplateRules.Of(config) : null,
                Prefs = prefs == new HabitUiPrefs() ? null : prefs,
                Goal = _goals[node.Id].FirstOrDefault(g => content.Has(g.ElementId, g.BlockId)) is { } goal ? Describe(node, goal) : null,
                Children = group ? [.. _children[node.Id].Select(Describe)] : null,
            };
        }

        private TemplateGoal Describe(HabitNode node, Goal goal) => new()
        {
            Name = goal.Name == node.Name ? null : goal.Name,
            Target = goal.TargetValue,
            Period = goal.PeriodType,
            RollingDays = goal.RollingDays,
            ElementId = goal.ElementId,
            BlockId = goal.BlockId,
            Required = goal.RequiredCount,
            Habits = GroupGoalRule.ReadHabits(goal.CountedHabitsJson) is { } chosen
                ? [.. Tree(node).Where(n => n.NodeType == NodeType.Habit).Index().Where(x => chosen.Contains(x.Item.Id)).Select(x => x.Index)]
                : null,
        };

        private string UnitCode(Guid id)
        {
            _usedUnits.Add(id);
            return _units[id].Code;
        }

        private string ScaleCode(Guid id)
        {
            _usedScales.Add(id);
            return _scales[id].Code;
        }
    }
}

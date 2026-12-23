using Recordum.Core.Enums;
using Recordum.Plugins.Contracts.Export;

namespace Recordum.Data.Services.Queries;

/// <param name="HabitNodeId">The habit or the group; null for the whole library.</param>
/// <param name="From">Null = since the first thing recorded.</param>
public sealed record ExportRequest(
    ExportSubject Subject,
    Guid? HabitNodeId,
    DateOnly? From,
    DateOnly To,
    ExportLayout Layout);

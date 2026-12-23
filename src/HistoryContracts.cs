namespace OneZzz;

public sealed record HistoryEntry(long Id, DateTime OccurredAt, string Summary, string Details,
    DateTime? UndoneAt, bool CanUndo);

public interface IHistoryStore
{
    IReadOnlyList<HistoryEntry> GetHistory(int limit = 200);
    void Undo(long id);
}

namespace OneZzz;

public static class BranchTree
{
    public static HashSet<long> Ids(IReadOnlyList<Branch> branches, long root)
    {
        var ids = new HashSet<long> { root };
        var queue = new Queue<long>(); queue.Enqueue(root);
        while (queue.TryDequeue(out var parent))
            foreach (var child in branches.Where(b => b.ParentId == parent)) if (ids.Add(child.Id)) queue.Enqueue(child.Id);
        return ids;
    }
    public static List<Branch> Ancestors(IReadOnlyList<Branch> branches, long? id)
    {
        var result = new List<Branch>(); var seen = new HashSet<long>();
        while (id is long current && seen.Add(current) && branches.FirstOrDefault(b => b.Id == current) is Branch branch)
        { result.Insert(0, branch); id = branch.ParentId; }
        return result;
    }
    public static string Path(IReadOnlyList<Branch> branches, long? id) => string.Join(" › ", Ancestors(branches, id).Select(b => b.Name));
}

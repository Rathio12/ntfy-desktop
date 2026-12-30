namespace NtfyTray.Core;

/// <summary>Which popups are on screen, and which are waiting for room.</summary>
public sealed class PopupStack<T>
{
    readonly List<T> visible = [];
    readonly List<T> waiting = [];
    int capacity = 1;

    /// <summary>Higher ranks get on screen first and can displace lower ones.</summary>
    public Func<T, int> Rank { get; init; } = _ => 0;

    public int Capacity
    {
        get => capacity;
        set
        {
            capacity = Math.Max(1, value);
            while (visible.Count > capacity)
            {
                var rank = visible.Min(Rank);
                Displace(visible.FindLastIndex(x => Rank(x) == rank));
            }
            Fill();
        }
    }

    public IReadOnlyList<T> Visible => visible;
    public int Waiting => waiting.Count;
    /// <summary>Shown and waiting popups.</summary>
    public IEnumerable<T> All => visible.Concat(waiting);

    public void Push(T item)
    {
        waiting.Add(item);
        if (visible.Count >= capacity && visible.Min(Rank) is var lowest && lowest < Rank(item))
        {
            Displace(visible.FindIndex(x => Rank(x) == lowest)); // The oldest one steps aside.
        }
        Fill();
    }

    public void Remove(T item)
    {
        visible.Remove(item);
        Fill();
    }

    public void Clear()
    {
        visible.Clear();
        waiting.Clear();
    }

    /// <summary>Moves a visible popup back to the front of the queue.</summary>
    void Displace(int index)
    {
        waiting.Insert(0, visible[index]);
        visible.RemoveAt(index);
    }

    void Fill()
    {
        while (visible.Count < capacity && waiting.Count > 0)
        {
            var next = waiting.FindIndex(x => Rank(x) == waiting.Max(Rank));
            visible.Add(waiting[next]);
            waiting.RemoveAt(next);
        }
    }
}

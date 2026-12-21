using System.Collections.ObjectModel;

namespace DockTray.Presentation.Flyout;

/// <summary>
/// Doprowadza kolekcję do nowej kolejności, zostawiając istniejące wiersze w miejscu.
/// Bez Clear() lista nie mruga, a fokus i przewinięcie się nie gubią.
/// </summary>
internal static class RowListUpdater
{
    public static void Apply(ObservableCollection<RowViewModel> target, IReadOnlyList<RowViewModel> desired)
    {
        var keep = desired.ToHashSet();
        for (var i = target.Count - 1; i >= 0; i--)
        {
            if (!keep.Contains(target[i]))
            {
                target.RemoveAt(i);
            }
        }

        for (var i = 0; i < desired.Count; i++)
        {
            if (i < target.Count && ReferenceEquals(target[i], desired[i]))
            {
                continue;
            }

            var current = target.IndexOf(desired[i]);
            if (current >= 0)
            {
                target.Move(current, i);
            }
            else
            {
                target.Insert(i, desired[i]);
            }
        }
    }
}

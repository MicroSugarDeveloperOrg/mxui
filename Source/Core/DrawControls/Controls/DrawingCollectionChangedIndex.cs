using System.Collections.Specialized;

namespace MicroSugar.Mxui.DrawControls;

internal static class DrawingCollectionChangedIndex
{
    internal static int Map(NotifyCollectionChangedEventArgs change, int index)
    {
        if (index < 0) return -1;
        var oldCount = change.OldItems?.Count ?? 0;
        var newCount = change.NewItems?.Count ?? 0;
        var oldStart = change.OldStartingIndex;
        var newStart = change.NewStartingIndex;
        switch (change.Action)
        {
            case NotifyCollectionChangedAction.Add when newStart >= 0:
                return index >= newStart ? index + newCount : index;
            case NotifyCollectionChangedAction.Remove when oldStart >= 0:
                return index < oldStart ? index : index - oldStart < oldCount ? -1 : index - oldCount;
            case NotifyCollectionChangedAction.Replace when oldStart >= 0 && newStart == oldStart:
                return index < oldStart ? index : index - oldStart < oldCount ? -1 : index - oldCount + newCount;
            case NotifyCollectionChangedAction.Move when oldStart >= 0 && newStart >= 0 && oldCount == newCount:
                if (index >= oldStart && index - oldStart < oldCount) return newStart + (index - oldStart);
                if (newStart < oldStart && index >= newStart && index < oldStart) return index + oldCount;
                if (newStart > oldStart && index - oldStart >= oldCount && index - newStart < oldCount)
                    return index - oldCount;
                return index;
            default:
                return -1;
        }
    }
}

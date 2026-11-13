using System.Collections.Generic;

namespace Game.HotUpdate.TowerDefense.Domain
{
    internal sealed class GridSearchQueue
    {
        private readonly List<Entry> entries = new List<Entry>();
        private readonly bool fifoTies;
        private long insertion;

        internal GridSearchQueue(bool fifoTies = false)
        {
            this.fifoTies = fifoTies;
        }

        internal int Count => entries.Count;

        internal void Clear()
        {
            entries.Clear();
            insertion = 0;
        }

        internal void Push(int cell, long cost, int estimate = 0)
        {
            var entry = new Entry(cell, cost, estimate, fifoTies ? insertion++ : 0);
            int index = entries.Count;
            entries.Add(entry);
            while (index > 0)
            {
                int parentIndex = (index - 1) / 2;
                var parent = entries[parentIndex];
                if (!entry.Precedes(parent))
                {
                    break;
                }

                entries[index] = parent;
                index = parentIndex;
            }

            entries[index] = entry;
        }

        internal Entry Pop()
        {
            var first = entries[0];
            int count = entries.Count - 1;
            var last = entries[count];
            entries.RemoveAt(count);
            if (count == 0)
            {
                return first;
            }

            int index = 0;
            while (index < count / 2)
            {
                int child = 2 * index + 1;
                if (child + 1 < count && entries[child + 1].Precedes(entries[child]))
                {
                    child++;
                }

                if (!entries[child].Precedes(last))
                {
                    break;
                }

                entries[index] = entries[child];
                index = child;
            }

            entries[index] = last;
            return first;
        }

        internal readonly struct Entry
        {
            internal readonly int Index;
            internal readonly long Cost;
            private readonly int estimate;
            private readonly long priority;
            private readonly long order;

            internal Entry(int index, long cost, int estimate, long order)
            {
                Index = index;
                Cost = cost;
                this.estimate = estimate;
                priority = cost + estimate;
                this.order = order;
            }

            internal bool Precedes(Entry other)
            {
                return priority < other.priority ||
                    (priority == other.priority && (estimate < other.estimate || (estimate == other.estimate && order < other.order)));
            }
        }
    }
}

# Pattern 8: Merge Intervals — Full Deep Dive

> **Sorting + greedy at its finest.** Merge Intervals teaches you how to handle overlapping ranges — a concept used everywhere from scheduling to database range queries.

---

## 1. Problem Intuition

### What is an Interval?

An interval is a pair `[start, end]` representing a range. Intervals can:
- **Overlap:** `[1,5]` and `[3,7]` → merged into `[1,7]`
- **Be adjacent:** `[1,3]` and `[3,5]` → merged into `[1,5]`
- **Be disjoint:** `[1,3]` and `[5,7]` → no merge

### The Core Idea

> *"Sort intervals by start time. Then scan left to right, merging overlapping ones."*

### Why Sort First?

Without sorting, you'd need to compare every interval with every other → O(n²).

After sorting by start time, overlapping intervals are **adjacent** in the sorted order. You only need one linear scan → O(n log n) total.

---

## 2. When to Use Merge Intervals

| Signal | Example |
|--------|---------|
| **"Merge overlapping intervals"** | Merge Intervals |
| **"Insert interval"** | Insert Interval |
| **"Meeting rooms"** | Can attend all meetings? / Min rooms needed |
| **"Non-overlapping intervals"** | Remove minimum to make non-overlapping |
| **"Time range operations"** | Employee free time |
| **"Schedule conflicts"** | Interval scheduling |

### Decision Tree

```
Problem involves ranges/intervals?
├── YES → Need to merge overlapping? → Sort + Linear Merge
├── YES → Need to find conflicts? → Sort + Compare adjacent
├── YES → Need min rooms/resources? → Sort + Min Heap (greedy)
└── NO → Not an interval problem
```

---

## 3. Brute Force Approach

```csharp
// Compare every pair of intervals → O(n²)
// Keep merging until no more merges possible
public int[][] MergeBruteForce(int[][] intervals)
{
    var list = intervals.ToList();
    bool merged = true;

    while (merged)
    {
        merged = false;
        for (int i = 0; i < list.Count; i++)
        {
            for (int j = i + 1; j < list.Count; j++)
            {
                if (Overlaps(list[i], list[j]))
                {
                    list[i] = new[] {
                        Math.Min(list[i][0], list[j][0]),
                        Math.Max(list[i][1], list[j][1])
                    };
                    list.RemoveAt(j);
                    merged = true;
                    break;
                }
            }
            if (merged) break;
        }
    }

    return list.ToArray();
}

private bool Overlaps(int[] a, int[] b)
{
    return a[0] <= b[1] && b[0] <= a[1];
}
```

---

## 4. Optimal Approach

```
1. Sort intervals by start time
2. Initialize result with first interval
3. For each subsequent interval:
   - If it overlaps with the last result interval → merge (extend end)
   - If it doesn't overlap → add as new interval

Overlap check: current.start <= lastMerged.end
```

---

## 5. C# Implementation

### Merge Intervals

```csharp
public class Solution
{
    /// <summary>
    /// Merge all overlapping intervals.
    /// Time: O(n log n) for sorting, Space: O(n) for result
    /// </summary>
    public int[][] Merge(int[][] intervals)
    {
        if (intervals.Length <= 1) return intervals;

        // Sort by start time
        Array.Sort(intervals, (a, b) => a[0].CompareTo(b[0]));

        var merged = new List<int[]> { intervals[0] };

        for (int i = 1; i < intervals.Length; i++)
        {
            var last = merged[^1]; // Last merged interval

            if (intervals[i][0] <= last[1])
            {
                // Overlap → extend end
                last[1] = Math.Max(last[1], intervals[i][1]);
            }
            else
            {
                // No overlap → add new interval
                merged.Add(intervals[i]);
            }
        }

        return merged.ToArray();
    }
}
```

### Insert Interval

```csharp
public class Solution
{
    /// <summary>
    /// Insert a new interval into a sorted, non-overlapping list and merge if needed.
    /// Time: O(n), Space: O(n)
    /// </summary>
    public int[][] Insert(int[][] intervals, int[] newInterval)
    {
        var result = new List<int[]>();
        int i = 0;

        // Add all intervals that come BEFORE newInterval
        while (i < intervals.Length && intervals[i][1] < newInterval[0])
        {
            result.Add(intervals[i]);
            i++;
        }

        // Merge all overlapping intervals with newInterval
        while (i < intervals.Length && intervals[i][0] <= newInterval[1])
        {
            newInterval[0] = Math.Min(newInterval[0], intervals[i][0]);
            newInterval[1] = Math.Max(newInterval[1], intervals[i][1]);
            i++;
        }
        result.Add(newInterval);

        // Add all intervals that come AFTER
        while (i < intervals.Length)
        {
            result.Add(intervals[i]);
            i++;
        }

        return result.ToArray();
    }
}
```

### Meeting Rooms (Can Attend All?)

```csharp
public class Solution
{
    /// <summary>
    /// Can a person attend all meetings (no overlaps)?
    /// Time: O(n log n), Space: O(1)
    /// </summary>
    public bool CanAttendMeetings(int[][] intervals)
    {
        Array.Sort(intervals, (a, b) => a[0].CompareTo(b[0]));

        for (int i = 1; i < intervals.Length; i++)
        {
            if (intervals[i][0] < intervals[i - 1][1])
            {
                return false; // Overlap found
            }
        }

        return true;
    }
}
```

### Meeting Rooms II (Minimum Rooms Needed)

```csharp
public class Solution
{
    /// <summary>
    /// Find minimum number of conference rooms needed.
    /// Use min-heap: track earliest ending meeting.
    /// Time: O(n log n), Space: O(n)
    /// </summary>
    public int MinMeetingRooms(int[][] intervals)
    {
        if (intervals.Length == 0) return 0;

        Array.Sort(intervals, (a, b) => a[0].CompareTo(b[0]));

        // Min-heap of end times
        var pq = new PriorityQueue<int, int>();
        pq.Enqueue(intervals[0][1], intervals[0][1]);

        for (int i = 1; i < intervals.Length; i++)
        {
            // If current meeting starts after earliest ending meeting
            if (intervals[i][0] >= pq.Peek())
            {
                pq.Dequeue(); // Reuse that room
            }

            pq.Enqueue(intervals[i][1], intervals[i][1]);
        }

        return pq.Count; // Number of rooms in use
    }

    /// <summary>
    /// Alternative: Sweep line / chronological ordering.
    /// Simpler approach using sorted events.
    /// </summary>
    public int MinMeetingRoomsSweep(int[][] intervals)
    {
        var events = new List<(int time, int type)>();

        foreach (var interval in intervals)
        {
            events.Add((interval[0], 1));   // Meeting starts (+1)
            events.Add((interval[1], -1));  // Meeting ends (-1)
        }

        // Sort by time; if same time, ends before starts
        events.Sort((a, b) => a.time == b.time ? a.type.CompareTo(b.type) : a.time.CompareTo(b.time));

        int maxRooms = 0, currentRooms = 0;

        foreach (var (time, type) in events)
        {
            currentRooms += type;
            maxRooms = Math.Max(maxRooms, currentRooms);
        }

        return maxRooms;
    }
}
```

### Non-Overlapping Intervals (Remove Minimum)

```csharp
public class Solution
{
    /// <summary>
    /// Remove minimum intervals to make rest non-overlapping.
    /// Greedy: sort by END time, keep the one that ends earliest.
    /// Time: O(n log n), Space: O(1)
    /// </summary>
    public int EraseOverlapIntervals(int[][] intervals)
    {
        Array.Sort(intervals, (a, b) => a[1].CompareTo(b[1])); // Sort by END

        int removals = 0;
        int lastEnd = intervals[0][1];

        for (int i = 1; i < intervals.Length; i++)
        {
            if (intervals[i][0] < lastEnd)
            {
                removals++; // Overlap → remove current (it ends later)
            }
            else
            {
                lastEnd = intervals[i][1]; // No overlap → update end
            }
        }

        return removals;
    }
}
```

---

## 6. Step-by-Step Dry Run

### Merge Intervals
**Input:** [[1,3], [2,6], [8,10], [15,18]]

```
After sorting: [[1,3], [2,6], [8,10], [15,18]] (already sorted)

Step 1: merged = [[1,3]]

Step 2: [2,6] — 2 <= 3? YES → merge → [1, max(3,6)] = [1,6]
  merged = [[1,6]]

Step 3: [8,10] — 8 <= 6? NO → add
  merged = [[1,6], [8,10]]

Step 4: [15,18] — 15 <= 10? NO → add
  merged = [[1,6], [8,10], [15,18]]

Output: [[1,6], [8,10], [15,18]] ✅
```

### Meeting Rooms II
**Input:** [[0,30], [5,10], [15,20]]

```
Sorted: [[0,30], [5,10], [15,20]]

Step 1: heap = [30] (end time of first meeting), rooms = 1

Step 2: [5,10] — 5 >= 30? NO → need new room
  heap = [10, 30], rooms = 2

Step 3: [15,20] — 15 >= 10? YES → reuse room → dequeue 10
  heap = [20, 30], rooms = 2

Output: 2 rooms needed ✅
```

---

## 7. Variations Asked in Interviews

### Variation 1: Interval List Intersections

```csharp
public class Solution
{
    /// <summary>
    /// Find intersection of two lists of intervals.
    /// Both lists are sorted and non-overlapping within themselves.
    /// Time: O(m + n), Space: O(m + n)
    /// </summary>
    public int[][] IntervalIntersection(int[][] firstList, int[][] secondList)
    {
        var result = new List<int[]>();
        int i = 0, j = 0;

        while (i < firstList.Length && j < secondList.Length)
        {
            int start = Math.Max(firstList[i][0], secondList[j][0]);
            int end = Math.Min(firstList[i][1], secondList[j][1]);

            if (start <= end)
            {
                result.Add(new int[] { start, end });
            }

            // Advance the interval that ends first
            if (firstList[i][1] < secondList[j][1])
                i++;
            else
                j++;
        }

        return result.ToArray();
    }
}
```

### Variation 2: Employee Free Time

```csharp
/// <summary>
/// Given schedules of multiple employees, find common free time.
/// Merge all schedules, then find gaps.
/// </summary>
public IList<int[]> EmployeeFreeTime(IList<IList<int[]>> schedules)
{
    var allIntervals = new List<int[]>();
    foreach (var schedule in schedules)
        allIntervals.AddRange(schedule);

    allIntervals.Sort((a, b) => a[0].CompareTo(b[0]));

    var result = new List<int[]>();
    int prevEnd = allIntervals[0][1];

    for (int i = 1; i < allIntervals.Count; i++)
    {
        if (allIntervals[i][0] > prevEnd)
        {
            result.Add(new int[] { prevEnd, allIntervals[i][0] }); // Gap = free time
        }
        prevEnd = Math.Max(prevEnd, allIntervals[i][1]);
    }

    return result;
}
```

---

## 8. Real Backend Analogy (.NET / DB / API)

### Analogy 1: Database Range Queries / Index Merging

```sql
-- Merging overlapping date ranges in a booking system
-- "Find all unique booked time periods"

SELECT MIN(start_time) as merged_start, MAX(end_time) as merged_end
FROM (
    SELECT *, SUM(is_new_group) OVER (ORDER BY start_time) as group_id
    FROM (
        SELECT *,
            CASE WHEN start_time > LAG(end_time) OVER (ORDER BY start_time)
                 THEN 1 ELSE 0 END as is_new_group
        FROM bookings
    ) t
) t
GROUP BY group_id;

-- This is the SQL equivalent of the merge intervals algorithm!
```

### Analogy 2: API Rate Limit Windows

```csharp
// Merging overlapping rate limit windows
// If a user hits multiple endpoints with overlapping rate limit periods,
// merge them to calculate actual throttled time

public TimeSpan CalculateTotalThrottledTime(List<(DateTime Start, DateTime End)> throttlePeriods)
{
    var sorted = throttlePeriods.OrderBy(t => t.Start).ToList();
    var merged = new List<(DateTime Start, DateTime End)> { sorted[0] };

    for (int i = 1; i < sorted.Count; i++)
    {
        var last = merged[^1];
        if (sorted[i].Start <= last.End)
        {
            merged[^1] = (last.Start, sorted[i].End > last.End ? sorted[i].End : last.End);
        }
        else
        {
            merged.Add(sorted[i]);
        }
    }

    return TimeSpan.FromTicks(merged.Sum(m => (m.End - m.Start).Ticks));
}
```

### Analogy 3: Deployment Window Scheduling

```csharp
// Check if a deployment window conflicts with existing maintenance windows
// This is Meeting Rooms I — can the deployment happen without conflicts?
```

---

## 9. Common Mistakes

### Mistake 1: Forgetting to sort

```csharp
// ❌ Without sorting: [[1,4], [0,2]] won't merge correctly
// ✅ ALWAYS sort by start time first
Array.Sort(intervals, (a, b) => a[0].CompareTo(b[0]));
```

### Mistake 2: Wrong overlap condition

```csharp
// Two intervals [a, b] and [c, d] overlap if: a <= d AND c <= b
// But after sorting (c >= a), simplified: c <= b
// i.e., next start <= current end

// ❌ Off-by-one: using < instead of <=
if (intervals[i][0] < last[1]) // Misses adjacent intervals [1,3],[3,5]

// ✅ Correct: use <=
if (intervals[i][0] <= last[1]) // Handles adjacent intervals
```

### Mistake 3: Sorting by wrong field for different problems

```csharp
// Merge Intervals → sort by START time
// Non-Overlapping Intervals → sort by END time (greedy)
// Meeting Rooms II → sort by START time + min-heap of end times
```

---

## 10. Advanced Version

### Sweep Line Algorithm

```csharp
/// <summary>
/// Generic sweep line for interval problems.
/// Convert intervals to events, sort, sweep to find max overlap etc.
/// </summary>
public int MaxOverlap(int[][] intervals)
{
    var events = new SortedDictionary<int, int>();

    foreach (var interval in intervals)
    {
        events.TryGetValue(interval[0], out int startCount);
        events[interval[0]] = startCount + 1;

        events.TryGetValue(interval[1], out int endCount);
        events[interval[1]] = endCount - 1;
    }

    int maxOverlap = 0, current = 0;
    foreach (var count in events.Values)
    {
        current += count;
        maxOverlap = Math.Max(maxOverlap, current);
    }

    return maxOverlap;
}
```

---

## 📋 Summary Cheat Sheet

```
Merge Intervals Pattern:
├── When to use → overlapping ranges, scheduling, time ranges
├── Core steps: Sort by start → Linear merge scan
├── Time → O(n log n) dominated by sort
├── Space → O(n) for result
├── Variations:
│   ├── Sort by START → merge intervals
│   ├── Sort by END → non-overlapping (greedy)
│   ├── Min-heap → minimum rooms/resources
│   └── Sweep line → max overlap, event counting
├── Interview signal → "intervals", "merge", "overlap", "schedule", "rooms"
└── Production use → booking systems, rate limits, deployment windows
```

---

**← [Pattern 7: Tree Traversal](./Part-07_Tree-Traversal.md) | [Pattern 9: Top K Frequent →](./Part-09_Top-K-Frequent.md)**

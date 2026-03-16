# Pattern 9: Top K Frequent — Full Deep Dive

> **Heap + Dictionary combo.** When the interview says "top K" or "most frequent," this is your go-to pattern.

---

## 1. Problem Intuition

### What is the Top K Problem?

Given a collection, find the **K most frequent / largest / smallest** elements.

### The Core Idea

> *"Count frequencies (HashMap), then extract the top K (Heap or Bucket Sort)."*

### Three Approaches

```
Approach 1: Sort by frequency → O(n log n) → simple but slow
Approach 2: Min-Heap of size K → O(n log k) → optimal for streaming
Approach 3: Bucket Sort → O(n) → fastest when values are bounded
```

### Why Min-Heap of Size K?

Counter-intuitive: to find top K **largest**, we use a **min-heap** of size K.

```
Why? The min-heap holds the K largest elements seen so far.
- If new element > heap minimum → remove minimum, add new element
- If new element <= heap minimum → ignore it

The heap minimum is always the Kth largest.
After processing all elements, the heap contains exactly the top K elements.
```

---

## 2. When to Use Top K Pattern

| Signal | Example |
|--------|---------|
| **"Top K frequent"** | Top K Frequent Elements |
| **"Kth largest/smallest"** | Kth Largest Element |
| **"K closest"** | K Closest Points |
| **"Most common"** | Most Common Word |
| **"Sort by frequency"** | Sort Characters By Frequency |
| **"K most..."** | K most frequent words |

### Data Structure Choice

```
Need top K → Min-Heap of size K → O(n log k)
Need bottom K → Max-Heap of size K → O(n log k)
Need exact Kth element → Quickselect → O(n) average
Bounded values → Bucket Sort → O(n)
```

---

## 3. Brute Force Approach

```csharp
// Count frequencies, sort by frequency, take top K
// Time: O(n log n)
public int[] TopKFrequentBruteForce(int[] nums, int k)
{
    var freq = new Dictionary<int, int>();
    foreach (int num in nums)
    {
        freq.TryGetValue(num, out int count);
        freq[num] = count + 1;
    }

    return freq.OrderByDescending(x => x.Value)
               .Take(k)
               .Select(x => x.Key)
               .ToArray();
}
```

---

## 4. Optimal Approach

### Min-Heap Approach

```
1. Count frequencies → O(n)
2. Maintain min-heap of size K → O(n log k)
   - If heap size < K → add
   - If current freq > heap min → remove min, add current
3. Heap contains the top K frequent elements
```

### Bucket Sort Approach

```
1. Count frequencies → O(n)
2. Create buckets where index = frequency
   - bucket[5] = [elements that appear 5 times]
3. Iterate from highest bucket → collect K elements
```

---

## 5. C# Implementation

### Top K Frequent Elements (Min-Heap)

```csharp
public class Solution
{
    /// <summary>
    /// Find the k most frequent elements using min-heap.
    /// Time: O(n log k), Space: O(n)
    /// </summary>
    public int[] TopKFrequent(int[] nums, int k)
    {
        // Step 1: Count frequencies
        var freq = new Dictionary<int, int>();
        foreach (int num in nums)
        {
            freq.TryGetValue(num, out int count);
            freq[num] = count + 1;
        }

        // Step 2: Min-heap of size K (by frequency)
        var minHeap = new PriorityQueue<int, int>(); // (element, frequency)

        foreach (var kvp in freq)
        {
            minHeap.Enqueue(kvp.Key, kvp.Value);

            if (minHeap.Count > k)
            {
                minHeap.Dequeue(); // Remove least frequent
            }
        }

        // Step 3: Extract results
        var result = new int[k];
        for (int i = 0; i < k; i++)
        {
            result[i] = minHeap.Dequeue();
        }

        return result;
    }
}
```

### Top K Frequent Elements (Bucket Sort — O(n))

```csharp
public class Solution
{
    /// <summary>
    /// Find the k most frequent elements using bucket sort.
    /// Time: O(n), Space: O(n) — fastest approach
    /// </summary>
    public int[] TopKFrequentBucket(int[] nums, int k)
    {
        // Step 1: Count frequencies
        var freq = new Dictionary<int, int>();
        foreach (int num in nums)
        {
            freq.TryGetValue(num, out int count);
            freq[num] = count + 1;
        }

        // Step 2: Create frequency buckets
        // bucket[i] = list of elements with frequency i
        var buckets = new List<int>[nums.Length + 1];
        for (int i = 0; i < buckets.Length; i++)
        {
            buckets[i] = new List<int>();
        }

        foreach (var kvp in freq)
        {
            buckets[kvp.Value].Add(kvp.Key);
        }

        // Step 3: Collect top K from highest frequency buckets
        var result = new List<int>();
        for (int i = buckets.Length - 1; i >= 0 && result.Count < k; i--)
        {
            result.AddRange(buckets[i]);
        }

        return result.Take(k).ToArray();
    }
}
```

### Kth Largest Element in Array

```csharp
public class Solution
{
    /// <summary>
    /// Find the kth largest element (not kth distinct).
    /// 
    /// Approach 1: Min-heap of size K.
    /// Time: O(n log k), Space: O(k)
    /// </summary>
    public int FindKthLargest(int[] nums, int k)
    {
        var minHeap = new PriorityQueue<int, int>();

        foreach (int num in nums)
        {
            minHeap.Enqueue(num, num);

            if (minHeap.Count > k)
            {
                minHeap.Dequeue(); // Remove smallest
            }
        }

        return minHeap.Peek(); // Kth largest is the minimum of the heap
    }

    /// <summary>
    /// Approach 2: Quickselect (Hoare's partition).
    /// Average: O(n), Worst: O(n²)
    /// </summary>
    public int FindKthLargestQuickSelect(int[] nums, int k)
    {
        int targetIndex = nums.Length - k; // Convert to kth smallest
        return QuickSelect(nums, 0, nums.Length - 1, targetIndex);
    }

    private int QuickSelect(int[] nums, int left, int right, int target)
    {
        int pivot = Partition(nums, left, right);

        if (pivot == target) return nums[pivot];
        if (pivot < target) return QuickSelect(nums, pivot + 1, right, target);
        return QuickSelect(nums, left, pivot - 1, target);
    }

    private int Partition(int[] nums, int left, int right)
    {
        // Randomize pivot to avoid worst case
        int randomIndex = new Random().Next(left, right + 1);
        (nums[randomIndex], nums[right]) = (nums[right], nums[randomIndex]);

        int pivot = nums[right];
        int storeIndex = left;

        for (int i = left; i < right; i++)
        {
            if (nums[i] < pivot)
            {
                (nums[i], nums[storeIndex]) = (nums[storeIndex], nums[i]);
                storeIndex++;
            }
        }

        (nums[storeIndex], nums[right]) = (nums[right], nums[storeIndex]);
        return storeIndex;
    }
}
```

### K Closest Points to Origin

```csharp
public class Solution
{
    /// <summary>
    /// Find k closest points to origin using max-heap of size K.
    /// We use max-heap so we can evict the FARTHEST point.
    /// Time: O(n log k), Space: O(k)
    /// </summary>
    public int[][] KClosest(int[][] points, int k)
    {
        // Max-heap: negate distance for max behavior
        var maxHeap = new PriorityQueue<int[], int>();

        foreach (var point in points)
        {
            int dist = point[0] * point[0] + point[1] * point[1];
            maxHeap.Enqueue(point, -dist); // Negate for max-heap

            if (maxHeap.Count > k)
            {
                maxHeap.Dequeue(); // Remove farthest
            }
        }

        var result = new int[k][];
        for (int i = 0; i < k; i++)
        {
            result[i] = maxHeap.Dequeue();
        }

        return result;
    }
}
```

### Sort Characters By Frequency

```csharp
public class Solution
{
    /// <summary>
    /// Sort characters by frequency (descending).
    /// "tree" → "eert" or "eetr"
    /// Time: O(n log n), Space: O(n)
    /// </summary>
    public string FrequencySort(string s)
    {
        var freq = new Dictionary<char, int>();
        foreach (char c in s)
        {
            freq.TryGetValue(c, out int count);
            freq[c] = count + 1;
        }

        // Max-heap by frequency
        var maxHeap = new PriorityQueue<char, int>();
        foreach (var kvp in freq)
        {
            maxHeap.Enqueue(kvp.Key, -kvp.Value); // Negate for max
        }

        var sb = new System.Text.StringBuilder();
        while (maxHeap.Count > 0)
        {
            char c = maxHeap.Dequeue();
            sb.Append(c, freq[c]);
        }

        return sb.ToString();
    }
}
```

---

## 6. Step-by-Step Dry Run

### Top K Frequent Elements
**Input:** nums = [1,1,1,2,2,3], k = 2

```
Step 1: Count frequencies
  freq = { 1:3, 2:2, 3:1 }

Step 2: Process with min-heap (size k=2)
  Add (1, freq=3): heap = [(1,3)]           → size 1 < k
  Add (2, freq=2): heap = [(2,2), (1,3)]    → size 2 == k
  Add (3, freq=1): heap = [(3,1), ...] size > k → dequeue min
    Remove (3, freq=1): heap = [(2,2), (1,3)] → size 2 == k

Step 3: Extract
  result = [2, 1]

Output: [1, 2] ✅ (order doesn't matter)
```

### Kth Largest Element
**Input:** nums = [3,2,1,5,6,4], k = 2

```
Min-heap of size 2:

Process 3: heap = [3]
Process 2: heap = [2, 3]           → size == k
Process 1: 1 < peek(2) → skip    → heap = [2, 3]
Process 5: 5 > peek(2) → dequeue 2, add 5 → heap = [3, 5]
Process 6: 6 > peek(3) → dequeue 3, add 6 → heap = [5, 6]
Process 4: 4 < peek(5) → skip    → heap = [5, 6]

Peek = 5 → 2nd largest = 5 ✅
```

---

## 7. Variations Asked in Interviews

### Variation 1: Top K Frequent Words (With Tie-breaking)

```csharp
public class Solution
{
    /// <summary>
    /// Return top k frequent words. Ties broken by alphabetical order.
    /// </summary>
    public IList<string> TopKFrequentWords(string[] words, int k)
    {
        var freq = new Dictionary<string, int>();
        foreach (string word in words)
        {
            freq.TryGetValue(word, out int count);
            freq[word] = count + 1;
        }

        // Custom sort: by frequency desc, then alphabetical asc
        return freq.OrderByDescending(x => x.Value)
                   .ThenBy(x => x.Key)
                   .Take(k)
                   .Select(x => x.Key)
                   .ToList();
    }
}
```

### Variation 2: Find Median from Data Stream

```csharp
/// <summary>
/// Maintain median of a stream using two heaps.
/// Max-heap for lower half, min-heap for upper half.
/// </summary>
public class MedianFinder
{
    private readonly PriorityQueue<int, int> _maxHeap = new(); // Lower half (negate)
    private readonly PriorityQueue<int, int> _minHeap = new(); // Upper half

    public void AddNum(int num)
    {
        _maxHeap.Enqueue(num, -num); // Add to max-heap (lower half)

        // Balance: max-heap top should <= min-heap top
        _minHeap.Enqueue(_maxHeap.Peek(), _maxHeap.Peek());
        _maxHeap.Dequeue();

        // Size balance: max-heap can have at most 1 more element
        if (_maxHeap.Count < _minHeap.Count)
        {
            _maxHeap.Enqueue(_minHeap.Peek(), -_minHeap.Peek());
            _minHeap.Dequeue();
        }
    }

    public double FindMedian()
    {
        if (_maxHeap.Count > _minHeap.Count)
        {
            return _maxHeap.Peek();
        }
        return (_maxHeap.Peek() + _minHeap.Peek()) / 2.0;
    }
}
```

### Variation 3: Reorganize String (No Adjacent Same Chars)

```csharp
public class Solution
{
    /// <summary>
    /// Rearrange string so no two adjacent characters are same.
    /// Greedy: always place the most frequent character next.
    /// </summary>
    public string ReorganizeString(string s)
    {
        var freq = new Dictionary<char, int>();
        foreach (char c in s)
        {
            freq.TryGetValue(c, out int count);
            freq[c] = count + 1;
        }

        var maxHeap = new PriorityQueue<char, int>();
        foreach (var kvp in freq)
        {
            maxHeap.Enqueue(kvp.Key, -kvp.Value);
        }

        var sb = new System.Text.StringBuilder();
        char? prev = null;
        int prevCount = 0;

        while (maxHeap.Count > 0 || prevCount > 0)
        {
            if (maxHeap.Count == 0 && prevCount > 0) return ""; // Impossible

            maxHeap.TryDequeue(out char curr, out int negCount);
            sb.Append(curr);
            int count = -negCount - 1;

            if (prev.HasValue && prevCount > 0)
            {
                maxHeap.Enqueue(prev.Value, -prevCount);
            }

            prev = curr;
            prevCount = count;
        }

        return sb.ToString();
    }
}
```

---

## 8. Real Backend Analogy (.NET / DB / API)

### Analogy 1: Most Active API Endpoints

```csharp
// Find the top K most called API endpoints from access logs
// This is EXACTLY top K frequent elements

public class ApiAnalytics
{
    public IList<string> GetTopEndpoints(IEnumerable<string> accessLogs, int k)
    {
        var freq = new Dictionary<string, int>();
        foreach (string endpoint in accessLogs)
        {
            freq.TryGetValue(endpoint, out int count);
            freq[endpoint] = count + 1;
        }

        return freq.OrderByDescending(x => x.Value)
                   .Take(k)
                   .Select(x => x.Key)
                   .ToList();
    }
}
```

### Analogy 2: Database — TOP N with GROUP BY

```sql
-- Top K frequent in SQL
SELECT ProductId, COUNT(*) as OrderCount
FROM Orders
GROUP BY ProductId
ORDER BY OrderCount DESC
LIMIT 10;    -- Top 10 most ordered products

-- Database internally may use a heap for this!
```

### Analogy 3: Priority Queue in Task Scheduling

```csharp
// Hangfire / background jobs with priority
// Higher priority jobs processed first → max-heap behavior

var pq = new PriorityQueue<BackgroundJob, int>();
pq.Enqueue(new BackgroundJob("Send email"), 3);     // Low priority
pq.Enqueue(new BackgroundJob("Process payment"), 1); // High priority
pq.Enqueue(new BackgroundJob("Generate report"), 2); // Medium

// Dequeue processes highest priority first
```

---

## 9. Common Mistakes

### Mistake 1: Confusing min-heap vs max-heap usage

```csharp
// Top K LARGEST → use MIN-heap of size K (evict smallest)
// Top K SMALLEST → use MAX-heap of size K (evict largest)

// ❌ Using max-heap for top K largest → stores ALL elements → O(n log n)
// ✅ Using min-heap of size K → O(n log k)
```

### Mistake 2: Not negating priority for max-heap in C#

```csharp
// C# PriorityQueue is a MIN-heap
// For MAX-heap behavior, negate the priority

var maxHeap = new PriorityQueue<int, int>();
maxHeap.Enqueue(5, -5);  // ✅ Negate for max-heap
maxHeap.Enqueue(3, -3);
maxHeap.Peek(); // Returns 5 (highest priority due to negation)
```

### Mistake 3: Forgetting frequency count step

```csharp
// Top K FREQUENT requires TWO steps:
// 1. Count frequencies → Dictionary
// 2. Find top K by frequency → Heap

// ❌ Putting raw elements in heap without counting first
// ✅ Count first, then heap by frequency
```

---

## 10. Advanced Version

### Online Top K (Streaming)

```csharp
/// <summary>
/// Maintain top K frequent elements in a stream.
/// Supports Add() and GetTopK() operations.
/// </summary>
public class StreamingTopK
{
    private readonly Dictionary<int, int> _freq = new();
    private readonly int _k;

    public StreamingTopK(int k) => _k = k;

    public void Add(int num)
    {
        _freq.TryGetValue(num, out int count);
        _freq[num] = count + 1;
    }

    public IList<int> GetTopK()
    {
        var minHeap = new PriorityQueue<int, int>();

        foreach (var kvp in _freq)
        {
            minHeap.Enqueue(kvp.Key, kvp.Value);
            if (minHeap.Count > _k) minHeap.Dequeue();
        }

        var result = new List<int>();
        while (minHeap.Count > 0) result.Add(minHeap.Dequeue());
        result.Reverse();
        return result;
    }
}
```

---

## 📋 Summary Cheat Sheet

```
Top K Frequent Pattern:
├── Steps: Count (HashMap) → Extract Top K (Heap or Bucket Sort)
├── Approaches:
│   ├── Sort → O(n log n) → simple
│   ├── Min-Heap K → O(n log k) → optimal for general case
│   ├── Bucket Sort → O(n) → when frequencies bounded
│   └── Quickselect → O(n) average → for Kth element only
├── C# → PriorityQueue<T, P> (min-heap, negate for max)
├── Interview signal → "top K", "most frequent", "Kth largest"
└── Production use → analytics, leaderboards, priority scheduling
```

---

**← [Pattern 8: Merge Intervals](./Part-08_Merge-Intervals.md) | [Pattern 10: LRU Cache →](./Part-10_LRU-Cache.md)**

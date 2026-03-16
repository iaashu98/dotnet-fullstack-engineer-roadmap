# Pattern 2: Two Sum — Full Deep Dive

> **The #1 most asked interview question of all time.**
> Two Sum is not just a problem — it's a **thinking pattern** that unlocks dozens of other problems.

---

## 1. Problem Intuition

### The Problem Statement

Given an array of integers `nums` and an integer `target`, return **indices of the two numbers** such that they add up to `target`.

You may assume that each input would have **exactly one solution**, and you may not use the same element twice.

### Why This Problem is So Important

Two Sum teaches you the most fundamental optimization in DSA:

> **Convert a search problem into a lookup problem using HashMap.**

Without this insight, you're stuck at O(n²). With it, you drop to O(n).

Every time an interviewer asks "can you do better than O(n²)?", they're usually expecting the HashMap lookup trick that Two Sum teaches.

### The Core Insight

When you're at element `nums[i]`, you're asking:

> *"Does `target - nums[i]` exist somewhere else in this array?"*

That's a **search** question. And search can be:
- **O(n)** with linear scan (brute force inner loop)
- **O(log n)** with binary search (if sorted)
- **O(1)** with HashMap lookup ← **this is the key**

---

## 2. When to Use This Pattern

Two Sum is a **specific application** of the HashMap pattern. Use it when:

| Signal | Example |
|--------|---------|
| "Find two numbers that..." | Two Sum, Two Sum II |
| "Find a pair with property X" | Pair with given difference |
| "Complement lookup" | Target minus current |
| "Match making between elements" | Number complement problems |
| Array + target + pair → HashMap | Almost always |

### The Two Sum Family

```
Two Sum (unsorted array) → HashMap
Two Sum II (sorted array) → Two Pointers
Two Sum III (design) → HashMap + class design
3Sum → Sort + Two Pointers
4Sum → Sort + Two Pointers + recursion
Two Sum — BST → Inorder + Two Pointers
```

---

## 3. Brute Force Approach

```csharp
public class Solution
{
    /// <summary>
    /// Try every pair of numbers.
    /// Time: O(n²), Space: O(1)
    /// </summary>
    public int[] TwoSumBruteForce(int[] nums, int target)
    {
        for (int i = 0; i < nums.Length; i++)
        {
            for (int j = i + 1; j < nums.Length; j++)
            {
                if (nums[i] + nums[j] == target)
                {
                    return new int[] { i, j };
                }
            }
        }

        throw new ArgumentException("No two sum solution.");
    }
}
```

### Why Brute Force is Bad

```
Array size    | Pair checks       | Time
-------------|-------------------|----------
10           | 45                | Instant
1,000        | 499,500           | ~0.5ms
10,000       | 49,995,000        | ~50ms
100,000      | 4,999,950,000     | ~5 seconds
1,000,000    | 499,999,500,000   | TIMEOUT ❌
```

The interviewer wants O(n). You need to eliminate that inner loop.

---

## 4. Optimal Approach

### Single-Pass HashMap

```
For each element:
  1. Calculate what you NEED: complement = target - nums[i]
  2. CHECK if complement exists in map → O(1)
  3. If YES → return both indices
  4. If NO → STORE current element for future lookups

This works because by the time you reach the second number of the pair,
the first number is already in the map.
```

### Visual Walkthrough

```
nums = [2, 7, 11, 15], target = 9

i=0: need 7, map={} → NOT found → store 2
     map = {2→0}

i=1: need 2, map={2→0} → FOUND! ✅
     return [0, 1]
```

### Why Single Pass Works

You might wonder: *"What if the complement comes AFTER the current element?"*

It doesn't matter! When you reach the second element of the pair, the first element is already stored. You'll always find the match from the perspective of whichever element comes second.

---

## 5. C# Implementation

### Classic Two Sum

```csharp
public class Solution
{
    /// <summary>
    /// Single-pass HashMap approach.
    /// Time: O(n), Space: O(n)
    /// </summary>
    public int[] TwoSum(int[] nums, int target)
    {
        var map = new Dictionary<int, int>(nums.Length); // Pre-allocate

        for (int i = 0; i < nums.Length; i++)
        {
            int complement = target - nums[i];

            if (map.TryGetValue(complement, out int index))
            {
                return new int[] { index, i };
            }

            map.TryAdd(nums[i], i); // TryAdd: skip if duplicate value
        }

        throw new ArgumentException("No solution exists.");
    }
}
```

### Two Sum II — Sorted Array (Two Pointers)

```csharp
public class Solution
{
    /// <summary>
    /// When array is SORTED, use Two Pointers instead of HashMap.
    /// Time: O(n), Space: O(1) — no extra space needed!
    /// </summary>
    public int[] TwoSumSorted(int[] numbers, int target)
    {
        int left = 0, right = numbers.Length - 1;

        while (left < right)
        {
            int sum = numbers[left] + numbers[right];

            if (sum == target)
            {
                return new int[] { left + 1, right + 1 }; // 1-indexed
            }
            else if (sum < target)
            {
                left++;   // Need larger sum → move left pointer right
            }
            else
            {
                right--;  // Need smaller sum → move right pointer left
            }
        }

        throw new ArgumentException("No solution exists.");
    }
}
```

### Two Sum III — Data Structure Design

```csharp
/// <summary>
/// Design a class that supports add and find operations.
/// add(number) — Add the number to the data structure.
/// find(value) — Find if there exists any pair that sums to value.
/// </summary>
public class TwoSumDesign
{
    // Key = number, Value = count of occurrences
    private readonly Dictionary<int, int> _numCount = new();

    /// <summary>
    /// Add a number. Time: O(1)
    /// </summary>
    public void Add(int number)
    {
        _numCount.TryGetValue(number, out int count);
        _numCount[number] = count + 1;
    }

    /// <summary>
    /// Find if any pair sums to value. Time: O(n)
    /// </summary>
    public bool Find(int value)
    {
        foreach (var kvp in _numCount)
        {
            int complement = value - kvp.Key;

            if (complement == kvp.Key)
            {
                // Need at least 2 of the same number
                if (kvp.Value >= 2) return true;
            }
            else
            {
                if (_numCount.ContainsKey(complement)) return true;
            }
        }

        return false;
    }
}
```

### 3Sum (Extension of Two Sum)

```csharp
public class Solution
{
    /// <summary>
    /// Find all unique triplets [a, b, c] such that a + b + c = 0.
    /// 
    /// Strategy: Fix one number, then do Two Sum on the rest.
    /// Sort first to handle duplicates with two pointers.
    /// 
    /// Time: O(n²), Space: O(1) excluding output
    /// </summary>
    public IList<IList<int>> ThreeSum(int[] nums)
    {
        var result = new List<IList<int>>();
        Array.Sort(nums); // Sort to use two pointers and skip duplicates

        for (int i = 0; i < nums.Length - 2; i++)
        {
            // Skip duplicate values for first element
            if (i > 0 && nums[i] == nums[i - 1]) continue;

            // Early termination: if smallest number > 0, no solution possible
            if (nums[i] > 0) break;

            int left = i + 1, right = nums.Length - 1;
            int target = -nums[i]; // We need two numbers that sum to -nums[i]

            while (left < right)
            {
                int sum = nums[left] + nums[right];

                if (sum == target)
                {
                    result.Add(new List<int> { nums[i], nums[left], nums[right] });

                    // Skip duplicates for second element
                    while (left < right && nums[left] == nums[left + 1]) left++;
                    // Skip duplicates for third element
                    while (left < right && nums[right] == nums[right - 1]) right--;

                    left++;
                    right--;
                }
                else if (sum < target)
                {
                    left++;
                }
                else
                {
                    right--;
                }
            }
        }

        return result;
    }
}
```

### 4Sum (Generalized Two Sum)

```csharp
public class Solution
{
    /// <summary>
    /// Find all unique quadruplets [a, b, c, d] that sum to target.
    /// Uses the same pattern: fix elements, reduce to Two Sum.
    /// Time: O(n³), Space: O(1) excluding output
    /// </summary>
    public IList<IList<int>> FourSum(int[] nums, int target)
    {
        var result = new List<IList<int>>();
        Array.Sort(nums);

        for (int i = 0; i < nums.Length - 3; i++)
        {
            if (i > 0 && nums[i] == nums[i - 1]) continue;

            for (int j = i + 1; j < nums.Length - 2; j++)
            {
                if (j > i + 1 && nums[j] == nums[j - 1]) continue;

                int left = j + 1, right = nums.Length - 1;

                while (left < right)
                {
                    // Use long to avoid integer overflow
                    long sum = (long)nums[i] + nums[j] + nums[left] + nums[right];

                    if (sum == target)
                    {
                        result.Add(new List<int> 
                        { 
                            nums[i], nums[j], nums[left], nums[right] 
                        });

                        while (left < right && nums[left] == nums[left + 1]) left++;
                        while (left < right && nums[right] == nums[right - 1]) right--;

                        left++;
                        right--;
                    }
                    else if (sum < target)
                    {
                        left++;
                    }
                    else
                    {
                        right--;
                    }
                }
            }
        }

        return result;
    }
}
```

---

## 6. Step-by-Step Dry Run

### Two Sum — Classic

**Input:** nums = [3, 2, 4], target = 6

```
Step 1: i = 0, nums[0] = 3
  complement = 6 - 3 = 3
  map = {} → TryGetValue(3) = false
  map.TryAdd(3, 0)
  map = { 3→0 }

Step 2: i = 1, nums[1] = 2
  complement = 6 - 2 = 4
  map = { 3→0 } → TryGetValue(4) = false
  map.TryAdd(2, 1)
  map = { 3→0, 2→1 }

Step 3: i = 2, nums[2] = 4
  complement = 6 - 4 = 2
  map = { 3→0, 2→1 } → TryGetValue(2) = true, index = 1 ✅
  return [1, 2]

Output: [1, 2] ✅  (nums[1] + nums[2] = 2 + 4 = 6)
```

### Two Sum II — Sorted

**Input:** numbers = [2, 7, 11, 15], target = 9

```
Step 1: left = 0, right = 3
  sum = numbers[0] + numbers[3] = 2 + 15 = 17
  17 > 9 → right-- → right = 2

Step 2: left = 0, right = 2
  sum = numbers[0] + numbers[2] = 2 + 11 = 13
  13 > 9 → right-- → right = 1

Step 3: left = 0, right = 1
  sum = numbers[0] + numbers[1] = 2 + 7 = 9
  9 == 9 → return [1, 2] ✅

Output: [1, 2] ✅
```

### 3Sum

**Input:** nums = [-1, 0, 1, 2, -1, -4]

```
After sorting: [-4, -1, -1, 0, 1, 2]

Iteration 1: i = 0, nums[0] = -4, target = 4
  left = 1, right = 5: -1 + 2 = 1 < 4 → left++
  left = 2, right = 5: -1 + 2 = 1 < 4 → left++
  left = 3, right = 5: 0 + 2 = 2 < 4 → left++
  left = 4, right = 5: 1 + 2 = 3 < 4 → left++
  left = 5, right = 5: left >= right → stop

Iteration 2: i = 1, nums[1] = -1, target = 1
  left = 2, right = 5: -1 + 2 = 1 == 1 ✅ → result: [-1, -1, 2]
    Skip duplicates → left = 3, right = 4
  left = 3, right = 4: 0 + 1 = 1 == 1 ✅ → result: [-1, 0, 1]
    left = 4, right = 3 → stop

Iteration 3: i = 2, nums[2] = -1 → duplicate of nums[1], skip

Iteration 4: i = 3, nums[3] = 0 > 0 → break (early termination)

Output: [[-1, -1, 2], [-1, 0, 1]] ✅
```

---

## 7. Variations Asked in Interviews

### Variation 1: Two Sum — Return boolean (not indices)

```csharp
public bool HasTwoSum(int[] nums, int target)
{
    var seen = new HashSet<int>(); // Only need existence, not index

    foreach (int num in nums)
    {
        if (seen.Contains(target - num))
        {
            return true;
        }
        seen.Add(num);
    }

    return false;
}
```

### Variation 2: Pair with Given Difference

```csharp
/// <summary>
/// Find if there exists a pair with difference equal to k.
/// nums[i] - nums[j] = k → nums[i] = nums[j] + k
/// </summary>
public bool FindPairWithDifference(int[] nums, int k)
{
    var set = new HashSet<int>(nums);

    foreach (int num in nums)
    {
        // num - x = k → x = num - k
        // x - num = k → x = num + k
        if (set.Contains(num + k) || (k != 0 && set.Contains(num - k)))
        {
            return true;
        }
    }

    return false;
}
```

### Variation 3: Count Pairs with Sum

```csharp
/// <summary>
/// Count the number of pairs that sum to target (elements can be reused from different indices).
/// </summary>
public int CountPairsWithSum(int[] nums, int target)
{
    var freq = new Dictionary<int, int>();
    int count = 0;

    foreach (int num in nums)
    {
        int complement = target - num;

        if (freq.TryGetValue(complement, out int complementCount))
        {
            count += complementCount;
        }

        freq.TryGetValue(num, out int numCount);
        freq[num] = numCount + 1;
    }

    return count;
}
```

### Variation 4: Two Sum with Multiple Valid Answers

```csharp
/// <summary>
/// Return ALL pairs of indices where nums[i] + nums[j] = target.
/// </summary>
public IList<int[]> TwoSumAll(int[] nums, int target)
{
    var result = new List<int[]>();
    // Map value → list of indices (handles duplicate values)
    var map = new Dictionary<int, List<int>>();

    for (int i = 0; i < nums.Length; i++)
    {
        int complement = target - nums[i];

        if (map.TryGetValue(complement, out var indices))
        {
            foreach (int j in indices)
            {
                result.Add(new int[] { j, i });
            }
        }

        if (!map.ContainsKey(nums[i]))
        {
            map[nums[i]] = new List<int>();
        }
        map[nums[i]].Add(i);
    }

    return result;
}
```

### Variation 5: Two Sum in BST

```csharp
public class TreeNode
{
    public int val;
    public TreeNode left, right;
    public TreeNode(int val) { this.val = val; }
}

/// <summary>
/// Find if there exist two elements in the BST such that their sum equals target.
/// Use HashSet + any traversal.
/// </summary>
public bool FindTarget(TreeNode root, int k)
{
    var set = new HashSet<int>();
    return Dfs(root, k, set);
}

private bool Dfs(TreeNode node, int k, HashSet<int> set)
{
    if (node == null) return false;

    if (set.Contains(k - node.val)) return true;

    set.Add(node.val);

    return Dfs(node.left, k, set) || Dfs(node.right, k, set);
}
```

---

## 8. Real Backend Analogy (.NET / DB / API)

### Analogy 1: API Request Matching

```csharp
// In a payment system, you need to match a payment with an invoice.
// Payment amount + refund amount = original invoice amount

public class PaymentReconciliation
{
    public (Payment, Payment)? FindMatchingPayments(
        List<Payment> payments, decimal targetAmount)
    {
        // Two Sum pattern: find two payments that sum to target
        var map = new Dictionary<decimal, Payment>();

        foreach (var payment in payments)
        {
            decimal complement = targetAmount - payment.Amount;

            if (map.TryGetValue(complement, out var match))
            {
                return (match, payment);
            }

            map.TryAdd(payment.Amount, payment);
        }

        return null; // No matching pair
    }
}
```

### Analogy 2: Load Balancer — Two Server Capacity Matching

```csharp
// Find two servers whose combined capacity meets a threshold
public class LoadBalancer
{
    public (Server, Server)? FindServerPair(
        List<Server> servers, int requiredCapacity)
    {
        var capacityMap = new Dictionary<int, Server>();

        foreach (var server in servers)
        {
            int needed = requiredCapacity - server.AvailableCapacity;

            if (capacityMap.TryGetValue(needed, out var partner))
            {
                return (partner, server);
            }

            capacityMap.TryAdd(server.AvailableCapacity, server);
        }

        return null;
    }
}
```

### Analogy 3: Database JOIN — Two Sum is Essentially a Hash Join

```sql
-- Two Sum is conceptually similar to a Hash Join in databases
-- Instead of nested loop join (O(n²)), databases use hash join (O(n)):

-- Hash Join steps:
-- 1. Build phase: Build hash table from smaller table
-- 2. Probe phase: Probe hash table for each row in larger table

-- This is EXACTLY what Two Sum does:
-- 1. Store elements in HashMap (build phase)
-- 2. For each new element, check if complement exists (probe phase)

SELECT o.OrderId, p.PaymentId
FROM Orders o
INNER JOIN Payments p ON o.Amount = p.Amount;
-- Database internally builds a hash table of one table, probes with the other
```

### Analogy 4: Feature Flag Resolution

```csharp
// Match feature flags with user eligibility
// Two Sum thinking: for each user trait, find the complementary flag rule

public class FeatureFlagService
{
    private readonly Dictionary<string, FeatureFlag> _flagsByCondition;

    public FeatureFlagService(IEnumerable<FeatureFlag> flags)
    {
        // Build lookup: condition → flag (HashMap pattern)
        _flagsByCondition = flags.ToDictionary(f => f.Condition, f => f);
    }

    public List<FeatureFlag> GetActiveFlags(UserProfile user)
    {
        var activeFlags = new List<FeatureFlag>();

        foreach (string trait in user.Traits)
        {
            // O(1) lookup instead of scanning all flags
            if (_flagsByCondition.TryGetValue(trait, out var flag))
            {
                activeFlags.Add(flag);
            }
        }

        return activeFlags;
    }
}
```

---

## 9. Common Mistakes

### Mistake 1: Storing element BEFORE checking complement

```csharp
// ❌ BAD: Element pairs with itself
for (int i = 0; i < nums.Length; i++)
{
    map[nums[i]] = i;  // Store first
    int complement = target - nums[i];
    if (map.ContainsKey(complement))  // Now finds itself!
    {
        // BUG: if target = 6, nums[i] = 3, it finds 3 in map (itself)
    }
}

// ✅ GOOD: Check BEFORE storing
for (int i = 0; i < nums.Length; i++)
{
    int complement = target - nums[i];
    if (map.TryGetValue(complement, out int index))
    {
        return new int[] { index, i };
    }
    map.TryAdd(nums[i], i);  // Store after checking
}
```

### Mistake 2: Not handling duplicate values

```csharp
// Input: nums = [3, 3], target = 6
// If you use map[nums[i]] = i, second 3 overwrites first 3

// ❌ BAD: Overwrites index of first 3
map[3] = 0;  // First 3
map[3] = 1;  // Overwrites! Lost index 0

// ✅ GOOD: Use TryAdd (keeps first occurrence)
map.TryAdd(nums[i], i);

// Or even better: check complement BEFORE storing
// At i=1, complement = 3, map already has {3→0}, so we find the match
```

### Mistake 3: Confusing Two Sum vs Two Sum II (sorted)

```csharp
// Unsorted → HashMap → O(n) time, O(n) space
// Sorted   → Two Pointers → O(n) time, O(1) space

// If the array is sorted, don't use HashMap — use two pointers.
// If unsorted, don't sort first (O(n log n)) — use HashMap (O(n)).
```

### Mistake 4: Using wrong return type

```csharp
// Some variations ask for VALUES, some ask for INDICES
// Two Sum          → return INDICES    → need Dictionary<value, index>
// 3Sum             → return VALUES     → need HashSet for dedup
// Two Sum (boolean) → return true/false → use HashSet<value> (simpler)
```

### Mistake 5: Integer overflow in 4Sum

```csharp
// ❌ BAD: Integer overflow when summing 4 numbers
int sum = nums[i] + nums[j] + nums[left] + nums[right]; // Can overflow!

// ✅ GOOD: Cast to long
long sum = (long)nums[i] + nums[j] + nums[left] + nums[right];
```

---

## 10. Advanced Version

### K-Sum (Generalized)

```csharp
public class Solution
{
    /// <summary>
    /// Generalized K-Sum: Find all unique k-tuples that sum to target.
    /// Recursively reduces to Two Sum.
    /// Time: O(n^(k-1))
    /// </summary>
    public IList<IList<int>> KSum(int[] nums, long target, int k)
    {
        Array.Sort(nums);
        return KSumHelper(nums, target, k, 0);
    }

    private IList<IList<int>> KSumHelper(
        int[] nums, long target, int k, int start)
    {
        var result = new List<IList<int>>();

        if (start >= nums.Length) return result;

        // Base case: Two Sum with two pointers
        if (k == 2)
        {
            int left = start, right = nums.Length - 1;

            while (left < right)
            {
                long sum = (long)nums[left] + nums[right];

                if (sum == target)
                {
                    result.Add(new List<int> { nums[left], nums[right] });
                    while (left < right && nums[left] == nums[left + 1]) left++;
                    while (left < right && nums[right] == nums[right - 1]) right--;
                    left++;
                    right--;
                }
                else if (sum < target)
                {
                    left++;
                }
                else
                {
                    right--;
                }
            }

            return result;
        }

        // Recursive case: fix one element, reduce to (k-1)-Sum
        for (int i = start; i < nums.Length - k + 1; i++)
        {
            if (i > start && nums[i] == nums[i - 1]) continue;

            var subResults = KSumHelper(nums, target - nums[i], k - 1, i + 1);

            foreach (var sub in subResults)
            {
                var combined = new List<int> { nums[i] };
                combined.AddRange(sub);
                result.Add(combined);
            }
        }

        return result;
    }
}
```

### Two Sum with Closest Value

```csharp
/// <summary>
/// Find the pair whose sum is closest to the target.
/// Requires sorting + two pointers.
/// Time: O(n log n), Space: O(1)
/// </summary>
public int[] TwoSumClosest(int[] nums, int target)
{
    Array.Sort(nums);
    int left = 0, right = nums.Length - 1;
    int closestSum = int.MaxValue;
    int[] result = new int[2];

    while (left < right)
    {
        int sum = nums[left] + nums[right];

        if (Math.Abs(sum - target) < Math.Abs(closestSum - target))
        {
            closestSum = sum;
            result = new int[] { nums[left], nums[right] };
        }

        if (sum < target)
        {
            left++;
        }
        else if (sum > target)
        {
            right--;
        }
        else
        {
            return result; // Exact match
        }
    }

    return result;
}
```

---

## 📋 Two Sum Pattern Decision Matrix

```
Is the array sorted?
├── YES → Two Pointers (O(n) time, O(1) space)
└── NO → HashMap (O(n) time, O(n) space)

How many elements to find?
├── 2 → Two Sum (HashMap or Two Pointers)
├── 3 → Sort + fix one + Two Pointers
├── 4 → Sort + fix two + Two Pointers
└── K → Recursive reduction to Two Sum

What to return?
├── Indices → Dictionary<value, index>
├── Values → HashSet for dedup
├── Boolean → HashSet<value>
└── Count → Dictionary<value, frequency>
```

---

**← [Pattern 1: HashMap](./Part-01_HashMap.md) | [Pattern 3: Binary Search →](./Part-03_Binary-Search.md)**

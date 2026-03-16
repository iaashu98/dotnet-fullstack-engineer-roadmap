# Pattern 3: Binary Search — Full Deep Dive

> **The most elegant O(log n) pattern.** Binary Search isn't just "find element in sorted array" — it's a **decision-making framework** for cutting search space in half.

---

## 1. Problem Intuition

### What is Binary Search?

Binary Search is a **divide and conquer** technique that eliminates half the search space in every step.

### The Core Idea

> *"If I can answer YES/NO at a midpoint, and the answer tells me which half to search, then I can use Binary Search."*

### Mental Model: Dictionary Lookup

When you look up a word in a physical dictionary:
1. You open to the **middle**
2. Is "python" before or after this page? → **After**
3. Go to the middle of the remaining right half
4. Repeat until found

You **never** scan page by page. That's Binary Search.

### Why O(log n)?

```
Array size: 1,000,000 elements
Linear Search: up to 1,000,000 checks
Binary Search: log₂(1,000,000) = ~20 checks

That's 50,000x fewer operations!
```

| Array Size | Linear Search (worst) | Binary Search (worst) |
|-----------|----------------------|----------------------|
| 100 | 100 | 7 |
| 10,000 | 10,000 | 14 |
| 1,000,000 | 1,000,000 | 20 |
| 1,000,000,000 | 1,000,000,000 | 30 |

---

## 2. When to Use Binary Search

| Signal | Example |
|--------|---------|
| **Sorted array** | Find element in sorted array |
| **"Find minimum/maximum that satisfies condition"** | First bad version, koko eating bananas |
| **Monotonic function** | If f(x) is true for x >= k, find k |
| **Search space can be halved** | Search in rotated sorted array |
| **"Find position" in sorted data** | Insert position, search range |
| **Minimize/maximize with constraint** | Capacity to ship packages |
| **Answer has a range [lo, hi]** | Square root, nth digit |

### Decision Tree

```
Is the search space sortable/monotonic?
├── YES → Can you eliminate half at each step?
│   ├── YES → Binary Search
│   └── NO → Consider divide & conquer
└── NO → Linear scan or HashMap
```

### Three Templates of Binary Search

```
Template 1: Exact match     → find target in sorted array
Template 2: Left boundary   → find first position where condition is true
Template 3: Right boundary  → find last position where condition is true
```

---

## 3. Brute Force Approach

### Problem: Find target in sorted array

```csharp
public class Solution
{
    /// <summary>
    /// Linear scan. Time: O(n), Space: O(1)
    /// </summary>
    public int LinearSearch(int[] nums, int target)
    {
        for (int i = 0; i < nums.Length; i++)
        {
            if (nums[i] == target)
            {
                return i;
            }
        }
        return -1;
    }
}
```

### Problem: Find square root of x

```csharp
/// <summary>
/// Try every number from 1 to x. Time: O(√x)
/// </summary>
public int SqrtBruteForce(int x)
{
    if (x < 2) return x;

    long i = 1;
    while (i * i <= x)
    {
        i++;
    }
    return (int)(i - 1);
}
```

**Why brute force is bad:** For problems where the answer lies in a range [0, 10^9], linear scan = 10^9 operations. Binary Search = 30 operations.

---

## 4. Optimal Approach

### Template 1: Classic Binary Search (Exact Match)

```
Initialize left = 0, right = length - 1

While left <= right:
    mid = left + (right - left) / 2    // Avoid overflow!
    If nums[mid] == target → return mid
    If nums[mid] < target → left = mid + 1
    If nums[mid] > target → right = mid - 1

Return -1 (not found)
```

### Template 2: Left Boundary (Find First True)

```
Initialize left = 0, right = length

While left < right:               // Note: strict <
    mid = left + (right - left) / 2
    If condition(mid) is true → right = mid      // mid could be answer
    Else → left = mid + 1

Return left    // First position where condition is true
```

### Template 3: Right Boundary (Find Last True)

```
Initialize left = 0, right = length - 1

While left < right:
    mid = left + (right - left + 1) / 2   // Ceiling division!
    If condition(mid) is true → left = mid       // mid could be answer
    Else → right = mid - 1

Return left    // Last position where condition is true
```

### Why `left + (right - left) / 2` instead of `(left + right) / 2`?

```csharp
// ❌ BAD: Integer overflow when left + right > int.MaxValue
int mid = (left + right) / 2; // If left = 2B, right = 2B → overflow!

// ✅ GOOD: Mathematically equivalent, no overflow
int mid = left + (right - left) / 2;
```

---

## 5. C# Implementation

### Template 1: Classic Binary Search

```csharp
public class Solution
{
    /// <summary>
    /// Find target in sorted array. Return index or -1.
    /// Time: O(log n), Space: O(1)
    /// </summary>
    public int Search(int[] nums, int target)
    {
        int left = 0, right = nums.Length - 1;

        while (left <= right) // ← includes equality
        {
            int mid = left + (right - left) / 2;

            if (nums[mid] == target)
            {
                return mid;
            }
            else if (nums[mid] < target)
            {
                left = mid + 1; // Target is in right half
            }
            else
            {
                right = mid - 1; // Target is in left half
            }
        }

        return -1; // Not found
    }
}
```

### Template 2: Find Insert Position (Left Boundary)

```csharp
public class Solution
{
    /// <summary>
    /// Find the index where target should be inserted to keep array sorted.
    /// If target exists, return its index.
    /// This finds the LEFTMOST position.
    /// Time: O(log n), Space: O(1)
    /// </summary>
    public int SearchInsert(int[] nums, int target)
    {
        int left = 0, right = nums.Length;

        while (left < right) // ← strict less than
        {
            int mid = left + (right - left) / 2;

            if (nums[mid] >= target) // Condition: first >= target
            {
                right = mid;     // mid could be the answer
            }
            else
            {
                left = mid + 1;  // mid is too small
            }
        }

        return left;
    }
}
```

### First and Last Position of Element

```csharp
public class Solution
{
    /// <summary>
    /// Find the starting and ending position of a target value.
    /// If target not found, return [-1, -1].
    /// Time: O(log n), Space: O(1)
    /// </summary>
    public int[] SearchRange(int[] nums, int target)
    {
        int first = FindFirst(nums, target);
        int last = FindLast(nums, target);
        return new int[] { first, last };
    }

    private int FindFirst(int[] nums, int target)
    {
        int left = 0, right = nums.Length - 1;
        int result = -1;

        while (left <= right)
        {
            int mid = left + (right - left) / 2;

            if (nums[mid] == target)
            {
                result = mid;
                right = mid - 1; // Keep searching left for earlier occurrence
            }
            else if (nums[mid] < target)
            {
                left = mid + 1;
            }
            else
            {
                right = mid - 1;
            }
        }

        return result;
    }

    private int FindLast(int[] nums, int target)
    {
        int left = 0, right = nums.Length - 1;
        int result = -1;

        while (left <= right)
        {
            int mid = left + (right - left) / 2;

            if (nums[mid] == target)
            {
                result = mid;
                left = mid + 1; // Keep searching right for later occurrence
            }
            else if (nums[mid] < target)
            {
                left = mid + 1;
            }
            else
            {
                right = mid - 1;
            }
        }

        return result;
    }
}
```

### Search in Rotated Sorted Array

```csharp
public class Solution
{
    /// <summary>
    /// Array was sorted, then rotated at some pivot.
    /// Find target in O(log n) time.
    /// Example: [4,5,6,7,0,1,2], target = 0 → return 4
    /// 
    /// Key insight: At least ONE half is always sorted.
    /// Determine which half is sorted, then check if target is in that half.
    /// </summary>
    public int SearchRotated(int[] nums, int target)
    {
        int left = 0, right = nums.Length - 1;

        while (left <= right)
        {
            int mid = left + (right - left) / 2;

            if (nums[mid] == target) return mid;

            // Left half is sorted
            if (nums[left] <= nums[mid])
            {
                // Target is in sorted left half
                if (target >= nums[left] && target < nums[mid])
                {
                    right = mid - 1;
                }
                else
                {
                    left = mid + 1;
                }
            }
            // Right half is sorted
            else
            {
                // Target is in sorted right half
                if (target > nums[mid] && target <= nums[right])
                {
                    left = mid + 1;
                }
                else
                {
                    right = mid - 1;
                }
            }
        }

        return -1;
    }
}
```

### Find Minimum in Rotated Sorted Array

```csharp
public class Solution
{
    /// <summary>
    /// Find the minimum element in a rotated sorted array.
    /// Time: O(log n), Space: O(1)
    /// 
    /// Key insight: Compare mid with right.
    /// If nums[mid] > nums[right] → minimum is in right half.
    /// If nums[mid] <= nums[right] → minimum is in left half (including mid).
    /// </summary>
    public int FindMin(int[] nums)
    {
        int left = 0, right = nums.Length - 1;

        while (left < right)
        {
            int mid = left + (right - left) / 2;

            if (nums[mid] > nums[right])
            {
                left = mid + 1; // Min is in right half
            }
            else
            {
                right = mid; // Mid could be the min
            }
        }

        return nums[left];
    }
}
```

### Binary Search on Answer (Koko Eating Bananas)

```csharp
public class Solution
{
    /// <summary>
    /// Koko has piles of bananas. She can eat at most k bananas per hour.
    /// Find the minimum eating speed k such that she can eat all bananas within h hours.
    /// 
    /// This is NOT binary search on array — it's binary search on the ANSWER.
    /// The answer (speed k) is in range [1, max(piles)].
    /// 
    /// Time: O(n * log(max)), Space: O(1)
    /// </summary>
    public int MinEatingSpeed(int[] piles, int h)
    {
        int left = 1;                    // Minimum possible speed
        int right = piles.Max();         // Maximum possible speed

        while (left < right)
        {
            int mid = left + (right - left) / 2;

            if (CanFinish(piles, mid, h))
            {
                right = mid;     // Try slower speed
            }
            else
            {
                left = mid + 1;  // Need faster speed
            }
        }

        return left;
    }

    private bool CanFinish(int[] piles, int speed, int hours)
    {
        long totalHours = 0;

        foreach (int pile in piles)
        {
            // Ceiling division: (pile + speed - 1) / speed
            totalHours += (pile + speed - 1) / speed;
        }

        return totalHours <= hours;
    }
}
```

### Sqrt(x) using Binary Search

```csharp
public class Solution
{
    /// <summary>
    /// Find floor(sqrt(x)) without using built-in sqrt.
    /// Binary search on the answer: find largest n where n*n <= x.
    /// Time: O(log x), Space: O(1)
    /// </summary>
    public int MySqrt(int x)
    {
        if (x < 2) return x;

        int left = 1, right = x / 2; // sqrt(x) <= x/2 for x >= 4

        while (left <= right)
        {
            int mid = left + (right - left) / 2;
            long square = (long)mid * mid; // Avoid overflow

            if (square == x)
            {
                return mid;
            }
            else if (square < x)
            {
                left = mid + 1;
            }
            else
            {
                right = mid - 1;
            }
        }

        return right; // Floor of sqrt
    }
}
```

---

## 6. Step-by-Step Dry Run

### Classic Binary Search
**Input:** nums = [1, 3, 5, 7, 9, 11, 13], target = 9

```
Step 1: left = 0, right = 6
  mid = 0 + (6-0)/2 = 3
  nums[3] = 7
  7 < 9 → left = 4

Step 2: left = 4, right = 6
  mid = 4 + (6-4)/2 = 5
  nums[5] = 11
  11 > 9 → right = 4

Step 3: left = 4, right = 4
  mid = 4 + (4-4)/2 = 4
  nums[4] = 9
  9 == 9 → return 4 ✅

Output: 4 (found at index 4 in 3 steps instead of 5 linear steps)
```

### Search in Rotated Sorted Array
**Input:** nums = [4, 5, 6, 7, 0, 1, 2], target = 0

```
Step 1: left = 0, right = 6
  mid = 3, nums[3] = 7
  nums[0]=4 <= nums[3]=7 → left half [4,5,6,7] is sorted
  Is target 0 in [4, 7)? NO → left = 4

Step 2: left = 4, right = 6
  mid = 5, nums[5] = 1
  nums[4]=0 <= nums[5]=1 → left half [0,1] is sorted
  Is target 0 in [0, 1)? YES → right = 4

Step 3: left = 4, right = 4
  mid = 4, nums[4] = 0
  0 == 0 → return 4 ✅

Output: 4 ✅
```

### Binary Search on Answer (Koko Eating Bananas)
**Input:** piles = [3, 6, 7, 11], h = 8

```
Speed range: [1, 11]

Step 1: left=1, right=11, mid=6
  Hours needed at speed 6: ceil(3/6)+ceil(6/6)+ceil(7/6)+ceil(11/6) = 1+1+2+2 = 6
  6 <= 8 → can finish → right = 6

Step 2: left=1, right=6, mid=3
  Hours needed at speed 3: ceil(3/3)+ceil(6/3)+ceil(7/3)+ceil(11/3) = 1+2+3+4 = 10
  10 > 8 → can't finish → left = 4

Step 3: left=4, right=6, mid=5
  Hours needed at speed 5: ceil(3/5)+ceil(6/5)+ceil(7/5)+ceil(11/5) = 1+2+2+3 = 8
  8 <= 8 → can finish → right = 5

Step 4: left=4, right=5, mid=4
  Hours needed at speed 4: ceil(3/4)+ceil(6/4)+ceil(7/4)+ceil(11/4) = 1+2+2+3 = 8
  8 <= 8 → can finish → right = 4

Step 5: left=4, right=4 → left == right → return 4

Output: 4 ✅ (minimum speed = 4 bananas/hour)
```

---

## 7. Variations Asked in Interviews

### Variation 1: First Bad Version

```csharp
public class Solution
{
    /// <summary>
    /// Versions [1, 2, ..., n]. After a version is bad, all subsequent are bad.
    /// Find the first bad version.
    /// Time: O(log n), Space: O(1)
    /// </summary>
    public int FirstBadVersion(int n)
    {
        int left = 1, right = n;

        while (left < right)
        {
            int mid = left + (right - left) / 2;

            if (IsBadVersion(mid))
            {
                right = mid; // This could be the first bad version
            }
            else
            {
                left = mid + 1; // Bad version is after mid
            }
        }

        return left;
    }

    // API provided by the platform
    private bool IsBadVersion(int version) => true; // Placeholder
}
```

### Variation 2: Peak Element

```csharp
public class Solution
{
    /// <summary>
    /// Find a peak element (strictly greater than its neighbors).
    /// Array may have multiple peaks — find any one.
    /// nums[-1] = nums[n] = -∞
    /// Time: O(log n)
    /// </summary>
    public int FindPeakElement(int[] nums)
    {
        int left = 0, right = nums.Length - 1;

        while (left < right)
        {
            int mid = left + (right - left) / 2;

            if (nums[mid] > nums[mid + 1])
            {
                right = mid; // Peak is at mid or to the left
            }
            else
            {
                left = mid + 1; // Peak is to the right
            }
        }

        return left;
    }
}
```

### Variation 3: Search a 2D Matrix

```csharp
public class Solution
{
    /// <summary>
    /// Matrix where each row is sorted and first element of each row 
    /// is greater than last element of previous row.
    /// Treat as a flattened sorted array.
    /// Time: O(log(m*n)), Space: O(1)
    /// </summary>
    public bool SearchMatrix(int[][] matrix, int target)
    {
        int m = matrix.Length, n = matrix[0].Length;
        int left = 0, right = m * n - 1;

        while (left <= right)
        {
            int mid = left + (right - left) / 2;

            // Convert 1D index to 2D coordinates
            int row = mid / n;
            int col = mid % n;
            int value = matrix[row][col];

            if (value == target)
            {
                return true;
            }
            else if (value < target)
            {
                left = mid + 1;
            }
            else
            {
                right = mid - 1;
            }
        }

        return false;
    }
}
```

### Variation 4: Capacity To Ship Packages (Binary Search on Answer)

```csharp
public class Solution
{
    /// <summary>
    /// Ship packages within D days. Find minimum ship capacity.
    /// Binary search on the answer (capacity).
    /// Range: [max(weights), sum(weights)]
    /// Time: O(n * log(sum)), Space: O(1)
    /// </summary>
    public int ShipWithinDays(int[] weights, int days)
    {
        int left = weights.Max();   // Must carry at least the heaviest package
        int right = weights.Sum();  // Worst case: all in one day

        while (left < right)
        {
            int mid = left + (right - left) / 2;

            if (CanShip(weights, mid, days))
            {
                right = mid;     // Try smaller capacity
            }
            else
            {
                left = mid + 1;  // Need more capacity
            }
        }

        return left;
    }

    private bool CanShip(int[] weights, int capacity, int days)
    {
        int daysNeeded = 1;
        int currentLoad = 0;

        foreach (int weight in weights)
        {
            if (currentLoad + weight > capacity)
            {
                daysNeeded++;
                currentLoad = 0;
            }
            currentLoad += weight;
        }

        return daysNeeded <= days;
    }
}
```

### Variation 5: Median of Two Sorted Arrays

```csharp
public class Solution
{
    /// <summary>
    /// Find median of two sorted arrays in O(log(min(m,n))) time.
    /// This is the HARDEST binary search problem.
    /// 
    /// Key insight: Binary search on the partition of the smaller array.
    /// </summary>
    public double FindMedianSortedArrays(int[] nums1, int[] nums2)
    {
        // Ensure nums1 is the smaller array
        if (nums1.Length > nums2.Length)
        {
            return FindMedianSortedArrays(nums2, nums1);
        }

        int m = nums1.Length, n = nums2.Length;
        int left = 0, right = m;

        while (left <= right)
        {
            int partitionX = left + (right - left) / 2;
            int partitionY = (m + n + 1) / 2 - partitionX;

            int maxLeftX = partitionX == 0 ? int.MinValue : nums1[partitionX - 1];
            int minRightX = partitionX == m ? int.MaxValue : nums1[partitionX];

            int maxLeftY = partitionY == 0 ? int.MinValue : nums2[partitionY - 1];
            int minRightY = partitionY == n ? int.MaxValue : nums2[partitionY];

            if (maxLeftX <= minRightY && maxLeftY <= minRightX)
            {
                // Found correct partition
                if ((m + n) % 2 == 0)
                {
                    return (Math.Max(maxLeftX, maxLeftY) + 
                            Math.Min(minRightX, minRightY)) / 2.0;
                }
                else
                {
                    return Math.Max(maxLeftX, maxLeftY);
                }
            }
            else if (maxLeftX > minRightY)
            {
                right = partitionX - 1;
            }
            else
            {
                left = partitionX + 1;
            }
        }

        throw new ArgumentException("Input arrays are not sorted.");
    }
}
```

---

## 8. Real Backend Analogy (.NET / DB / API)

### Analogy 1: Database Index Lookup (B-Tree)

```
A B-Tree index IS binary search:
- Each node has sorted keys
- At each node, you decide: go left or go right
- You cut the search space in half at each level

CREATE INDEX IX_Users_Email ON Users(Email);

-- Without index: Full table scan → O(n)
-- With B-Tree index: Tree traversal → O(log n)

-- B-Tree with branching factor b and n records:
-- Height = log_b(n)
-- For b=100, n=1,000,000: height = 3 levels!
-- 3 disk reads to find any record among 1 million
```

### Analogy 2: API Rate Limiting with Token Bucket

```csharp
// Binary search to find optimal rate limit threshold
public class RateLimitOptimizer
{
    /// <summary>
    /// Find the maximum requests/second that keeps error rate below threshold.
    /// Binary search on the rate limit value.
    /// </summary>
    public int FindOptimalRateLimit(int minRate, int maxRate, double errorThreshold)
    {
        int left = minRate, right = maxRate;

        while (left < right)
        {
            int mid = left + (right - left + 1) / 2;

            double errorRate = SimulateLoad(mid);

            if (errorRate <= errorThreshold)
            {
                left = mid;      // This rate works, try higher
            }
            else
            {
                right = mid - 1; // Too many errors, reduce rate
            }
        }

        return left;
    }

    private double SimulateLoad(int requestsPerSecond) => 0.0; // Placeholder
}
```

### Analogy 3: Log File Timestamp Search

```csharp
// Finding first log entry after a specific timestamp
// Logs are ordered by time → binary search!

public class LogAnalyzer
{
    /// <summary>
    /// Find the first log entry at or after the given timestamp.
    /// Log entries are sorted by timestamp.
    /// </summary>
    public LogEntry FindFirstAfter(LogEntry[] logs, DateTime timestamp)
    {
        int left = 0, right = logs.Length;

        while (left < right)
        {
            int mid = left + (right - left) / 2;

            if (logs[mid].Timestamp >= timestamp)
            {
                right = mid;
            }
            else
            {
                left = mid + 1;
            }
        }

        return left < logs.Length ? logs[left] : null;
    }
}
```

### Analogy 4: Deployment Bisect (Git Bisect)

```bash
# git bisect IS binary search on commits!
# Finding which commit introduced a bug

git bisect start
git bisect bad          # Current commit is broken
git bisect good v1.0    # v1.0 was working

# Git picks the MIDDLE commit
# You test it: good or bad?
# Git cuts the search space in half
# Repeat until the buggy commit is found

# 1000 commits → at most 10 tests (log₂ 1000 ≈ 10)
```

### Analogy 5: Auto-Scaling — Finding Right Instance Count

```csharp
// Binary search to find minimum EC2 instances for target latency
public class AutoScaler
{
    public int FindMinInstances(int minInstances, int maxInstances, int targetLatencyMs)
    {
        int left = minInstances, right = maxInstances;

        while (left < right)
        {
            int mid = left + (right - left) / 2;

            int measuredLatency = MeasureLatency(mid);

            if (measuredLatency <= targetLatencyMs)
            {
                right = mid;     // Fewer instances might work
            }
            else
            {
                left = mid + 1;  // Need more instances
            }
        }

        return left;
    }

    private int MeasureLatency(int instanceCount) => 0; // Placeholder
}
```

---

## 9. Common Mistakes

### Mistake 1: Off-by-one errors in loop condition

```csharp
// Template 1 (exact match):   while (left <= right)    ← includes equality
// Template 2 (left boundary):  while (left < right)     ← strict less than
// Template 3 (right boundary): while (left < right)     ← strict less than

// ❌ WRONG: Using < for exact match → misses single element
while (left < right) { ... } // If target is the only element, left == right, loop skips!

// ✅ CORRECT: Use <= for exact match
while (left <= right) { ... }
```

### Mistake 2: Integer overflow in mid calculation

```csharp
// ❌ OVERFLOW: When left + right > int.MaxValue
int mid = (left + right) / 2;

// ✅ SAFE: No overflow possible
int mid = left + (right - left) / 2;
```

### Mistake 3: Infinite loop in left/right boundary

```csharp
// ❌ INFINITE LOOP: When left + 1 == right and nums[mid] satisfies condition
while (left < right)
{
    int mid = left + (right - left) / 2; // mid = left
    if (condition(mid))
        left = mid; // left stays the same! → infinite loop
    else
        right = mid - 1;
}

// ✅ FIX: Use ceiling division for left = mid
int mid = left + (right - left + 1) / 2; // Ceiling → mid = right when left+1 == right
```

### Mistake 4: Not handling empty array

```csharp
// ❌ CRASH: Accessing nums[0] on empty array
public int Search(int[] nums, int target)
{
    int left = 0, right = nums.Length - 1; // right = -1 for empty array
    // Loop won't execute, but other code might assume non-empty
}

// ✅ SAFE: Guard clause
if (nums == null || nums.Length == 0) return -1;
```

### Mistake 5: Wrong template for the problem

```
Problem: "Find the first position where..."
❌ Using exact match template → finds AN occurrence, not necessarily first
✅ Using left boundary template → finds first occurrence

Problem: "Find the minimum value such that..."
❌ Using exact match template → no single target to match
✅ Using binary search on answer → search for minimum satisfying condition
```

### Mistake 6: Applying Binary Search to unsorted data

```csharp
// ❌ WRONG: Array must be sorted (or have monotonic property)
int[] unsorted = { 5, 2, 8, 1, 9 };
BinarySearch(unsorted, 8); // Result is UNDEFINED

// ✅ CORRECT: Sort first or verify sorted property
Array.Sort(unsorted);
BinarySearch(unsorted, 8); // Now works correctly
```

---

## 10. Advanced Version

### Advanced 1: Binary Search on Answer Pattern (Template)

```csharp
/// <summary>
/// Generic binary search on answer template.
/// Use when the answer is a NUMBER in a range, and you can CHECK 
/// if a given number is feasible.
/// </summary>
public int BinarySearchOnAnswer(int lo, int hi)
{
    // Find MINIMUM value that satisfies the condition
    while (lo < hi)
    {
        int mid = lo + (hi - lo) / 2;

        if (IsFeasible(mid))
        {
            hi = mid;      // mid works, try smaller
        }
        else
        {
            lo = mid + 1;  // mid doesn't work, try larger
        }
    }
    return lo;
}

// For MAXIMUM value that satisfies condition:
public int BinarySearchOnAnswerMax(int lo, int hi)
{
    while (lo < hi)
    {
        int mid = lo + (hi - lo + 1) / 2; // Ceiling!

        if (IsFeasible(mid))
        {
            lo = mid;       // mid works, try larger
        }
        else
        {
            hi = mid - 1;   // mid doesn't work, try smaller
        }
    }
    return lo;
}

private bool IsFeasible(int value) => true; // Problem-specific
```

### Advanced 2: Exponential Search (Unbounded Binary Search)

```csharp
/// <summary>
/// When the array size is unknown or infinite.
/// First find the range, then binary search within it.
/// Time: O(log k) where k is the position of target
/// </summary>
public int ExponentialSearch(int[] nums, int target)
{
    if (nums[0] == target) return 0;

    // Find range: double the bound until it exceeds target
    int bound = 1;
    while (bound < nums.Length && nums[bound] <= target)
    {
        bound *= 2;
    }

    // Binary search within [bound/2, min(bound, length-1)]
    int left = bound / 2;
    int right = Math.Min(bound, nums.Length - 1);

    while (left <= right)
    {
        int mid = left + (right - left) / 2;

        if (nums[mid] == target) return mid;
        else if (nums[mid] < target) left = mid + 1;
        else right = mid - 1;
    }

    return -1;
}
```

### Advanced 3: Ternary Search (for unimodal functions)

```csharp
/// <summary>
/// Find maximum of a unimodal function (first increases, then decreases).
/// Divides search space into thirds.
/// Time: O(log n)
/// </summary>
public double TernarySearchMax(double left, double right, Func<double, double> f)
{
    double eps = 1e-9;

    while (right - left > eps)
    {
        double mid1 = left + (right - left) / 3;
        double mid2 = right - (right - left) / 3;

        if (f(mid1) < f(mid2))
        {
            left = mid1; // Maximum is in right 2/3
        }
        else
        {
            right = mid2; // Maximum is in left 2/3
        }
    }

    return (left + right) / 2;
}
```

---

## 📋 Summary Cheat Sheet

```
Binary Search Pattern:
├── When to use → sorted data, monotonic condition, search space halving
├── Time → O(log n) for search, O(n log x) for binary search on answer
├── Space → O(1) iterative, O(log n) recursive
├── Three templates:
│   ├── Exact match:     while (left <= right), mid = left + (right-left)/2
│   ├── Left boundary:   while (left < right),  right = mid
│   └── Right boundary:  while (left < right),  left = mid, mid uses ceiling
├── Key insight → If you can answer YES/NO at midpoint → Binary Search
├── Interview signal → "sorted", "minimum/maximum", "first/last", "rotated"
└── Production use → DB indexes, log search, git bisect, auto-scaling
```

---

**← [Pattern 2: Two Sum](./Part-02_Two-Sum.md) | [Pattern 4: Sliding Window →](./Part-04_Sliding-Window.md)**

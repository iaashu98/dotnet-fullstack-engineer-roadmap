# Pattern 4: Sliding Window — Full Deep Dive

> **The go-to pattern for subarray/substring problems.** If a brute force solution checks all subarrays in O(n²), Sliding Window does it in O(n).

---

## 1. Problem Intuition

### What is Sliding Window?

Imagine you have a **window frame** that you slide across an array from left to right. The window captures a contiguous portion of the array, and as it slides, you efficiently compute something about the current window.

### The Core Idea

> *"I need to find a contiguous subarray/substring that satisfies some condition. Instead of recomputing from scratch for every position, I'll REMEMBER the previous computation and just adjust for what's entering/leaving the window."*

### Mental Model: Train Window

You're on a train looking out the window:
- The window has a **fixed width** (fixed-size window) or **flexible width** (variable-size window)
- As the train moves, new scenery **enters** from the right
- Old scenery **leaves** from the left
- You don't re-examine everything — just note what changed

### Two Types of Sliding Window

```
Type 1: FIXED SIZE WINDOW
- Window size k is given
- Slide one position at a time
- Classic: "Maximum sum subarray of size k"

Type 2: VARIABLE SIZE WINDOW
- Window size adjusts based on a condition
- Expand right to include more elements
- Shrink left when condition is violated
- Classic: "Smallest subarray with sum ≥ target"
```

---

## 2. When to Use Sliding Window

| Signal | Example Problem |
|--------|----------------|
| **"Contiguous subarray/substring"** | Maximum sum subarray |
| **"Window of size k"** | Max average subarray |
| **"Longest/shortest substring with..."** | Longest substring without repeating |
| **"Minimum window containing..."** | Minimum window substring |
| **"At most k distinct..."** | Longest with at most k distinct chars |
| **"Consecutive elements"** | Maximum consecutive ones |
| **"Subarray with sum..."** (positive numbers) | Minimum size subarray sum |

### When NOT to Use

- Array has **negative numbers** and you need subarray sum → use **prefix sum + HashMap**
- Problem asks for **non-contiguous** elements → use **DP or greedy**
- No concept of "window" or "contiguous" → wrong pattern

### Decision Tree

```
Problem involves contiguous subarray/substring?
├── YES → Is window size fixed?
│   ├── YES → Fixed Sliding Window
│   └── NO → Variable Sliding Window
│       ├── Find minimum window → Expand right, shrink left when valid
│       └── Find maximum window → Expand right, shrink left when invalid
└── NO → Not a Sliding Window problem
```

---

## 3. Brute Force Approach

### Problem: Maximum sum of any subarray of size k

```csharp
public class Solution
{
    /// <summary>
    /// Check every subarray of size k. 
    /// Time: O(n * k), Space: O(1)
    /// </summary>
    public int MaxSumBruteForce(int[] nums, int k)
    {
        int maxSum = int.MinValue;

        for (int i = 0; i <= nums.Length - k; i++)
        {
            int windowSum = 0;
            for (int j = i; j < i + k; j++)
            {
                windowSum += nums[j]; // Recalculating entire sum each time!
            }
            maxSum = Math.Max(maxSum, windowSum);
        }

        return maxSum;
    }
}
```

**Why it's bad:**
- For each starting position, you sum k elements again
- That's n × k operations = O(n * k)
- The key insight: when window slides by 1, only 1 element enters and 1 leaves. Why recompute the entire sum?

---

## 4. Optimal Approach

### Fixed Window: Slide and Adjust

```
Window: [sum of first k elements]

Slide by 1:
  ADD new element (entering from right)
  REMOVE old element (leaving from left)
  Sum changes by: +new - old
  
Each slide is O(1), not O(k)!
```

### Variable Window: Expand → Check → Shrink

```
1. Use two pointers: left and right (both start at 0)
2. EXPAND: Move right pointer → include new element
3. CHECK: Does current window satisfy condition?
4. SHRINK: If condition met/violated → move left pointer

For "LONGEST" → expand always, shrink when invalid
For "SHORTEST" → expand until valid, shrink while still valid
```

---

## 5. C# Implementation

### Fixed Window: Maximum Sum Subarray of Size K

```csharp
public class Solution
{
    /// <summary>
    /// Find maximum sum of any contiguous subarray of size k.
    /// Time: O(n), Space: O(1)
    /// </summary>
    public int MaxSumSubarray(int[] nums, int k)
    {
        if (nums.Length < k) throw new ArgumentException("Array too small");

        // Calculate sum of first window
        int windowSum = 0;
        for (int i = 0; i < k; i++)
        {
            windowSum += nums[i];
        }

        int maxSum = windowSum;

        // Slide the window: add right element, remove left element
        for (int i = k; i < nums.Length; i++)
        {
            windowSum += nums[i];       // Add new element (right)
            windowSum -= nums[i - k];   // Remove old element (left)
            maxSum = Math.Max(maxSum, windowSum);
        }

        return maxSum;
    }
}
```

### Fixed Window: Maximum Average Subarray

```csharp
public class Solution
{
    /// <summary>
    /// Find contiguous subarray of size k with maximum average.
    /// Time: O(n), Space: O(1)
    /// </summary>
    public double FindMaxAverage(int[] nums, int k)
    {
        double windowSum = 0;
        for (int i = 0; i < k; i++)
        {
            windowSum += nums[i];
        }

        double maxSum = windowSum;

        for (int i = k; i < nums.Length; i++)
        {
            windowSum += nums[i] - nums[i - k];
            maxSum = Math.Max(maxSum, windowSum);
        }

        return maxSum / k;
    }
}
```

### Variable Window: Longest Substring Without Repeating Characters

```csharp
public class Solution
{
    /// <summary>
    /// Find the length of the longest substring without repeating characters.
    /// 
    /// Strategy: Expand right. When duplicate found, shrink left until no duplicate.
    /// Use HashMap to track last seen position of each character.
    /// 
    /// Time: O(n), Space: O(min(n, alphabet_size))
    /// </summary>
    public int LengthOfLongestSubstring(string s)
    {
        // Key = character, Value = last seen index + 1
        var charIndex = new Dictionary<char, int>();
        int maxLength = 0;
        int left = 0;

        for (int right = 0; right < s.Length; right++)
        {
            char c = s[right];

            // If character was seen and is within current window
            if (charIndex.TryGetValue(c, out int lastPos) && lastPos > left)
            {
                left = lastPos; // Jump left pointer past the duplicate
            }

            charIndex[c] = right + 1; // Store position + 1
            maxLength = Math.Max(maxLength, right - left + 1);
        }

        return maxLength;
    }

    /// <summary>
    /// Alternative using HashSet (more intuitive, same complexity).
    /// </summary>
    public int LengthOfLongestSubstringV2(string s)
    {
        var windowChars = new HashSet<char>();
        int maxLength = 0;
        int left = 0;

        for (int right = 0; right < s.Length; right++)
        {
            // Shrink window until no duplicate
            while (windowChars.Contains(s[right]))
            {
                windowChars.Remove(s[left]);
                left++;
            }

            windowChars.Add(s[right]);
            maxLength = Math.Max(maxLength, right - left + 1);
        }

        return maxLength;
    }
}
```

### Variable Window: Minimum Size Subarray Sum

```csharp
public class Solution
{
    /// <summary>
    /// Find the minimum length subarray with sum >= target.
    /// All elements are positive.
    /// 
    /// Strategy: Expand right until sum >= target, then shrink left to minimize.
    /// 
    /// Time: O(n), Space: O(1)
    /// </summary>
    public int MinSubArrayLen(int target, int[] nums)
    {
        int minLength = int.MaxValue;
        int windowSum = 0;
        int left = 0;

        for (int right = 0; right < nums.Length; right++)
        {
            windowSum += nums[right]; // Expand

            // Shrink while condition is met (finding minimum)
            while (windowSum >= target)
            {
                minLength = Math.Min(minLength, right - left + 1);
                windowSum -= nums[left];
                left++; // Shrink
            }
        }

        return minLength == int.MaxValue ? 0 : minLength;
    }
}
```

### Variable Window: Minimum Window Substring

```csharp
public class Solution
{
    /// <summary>
    /// Find the minimum window in s that contains all characters of t.
    /// This is the HARDEST sliding window problem.
    /// 
    /// Time: O(|s| + |t|), Space: O(|s| + |t|)
    /// </summary>
    public string MinWindow(string s, string t)
    {
        if (string.IsNullOrEmpty(s) || string.IsNullOrEmpty(t)) return "";

        // Count characters needed from t
        var need = new Dictionary<char, int>();
        foreach (char c in t)
        {
            need.TryGetValue(c, out int count);
            need[c] = count + 1;
        }

        // Window character counts
        var window = new Dictionary<char, int>();

        int have = 0;           // Chars fully satisfied
        int required = need.Count; // Unique chars to satisfy

        int left = 0;
        int minLen = int.MaxValue;
        int minStart = 0;

        for (int right = 0; right < s.Length; right++)
        {
            // Expand: add right character
            char c = s[right];
            window.TryGetValue(c, out int winCount);
            window[c] = winCount + 1;

            // Check if this character is now fully satisfied
            if (need.ContainsKey(c) && window[c] == need[c])
            {
                have++;
            }

            // Shrink: while all characters are satisfied
            while (have == required)
            {
                // Update minimum
                if (right - left + 1 < minLen)
                {
                    minLen = right - left + 1;
                    minStart = left;
                }

                // Remove left character
                char leftChar = s[left];
                window[leftChar]--;

                if (need.ContainsKey(leftChar) && window[leftChar] < need[leftChar])
                {
                    have--;
                }

                left++;
            }
        }

        return minLen == int.MaxValue ? "" : s.Substring(minStart, minLen);
    }
}
```

### Variable Window: Longest Substring with At Most K Distinct Characters

```csharp
public class Solution
{
    /// <summary>
    /// Find the length of the longest substring with at most k distinct characters.
    /// Time: O(n), Space: O(k)
    /// </summary>
    public int LengthOfLongestSubstringKDistinct(string s, int k)
    {
        if (k == 0) return 0;

        var charCount = new Dictionary<char, int>();
        int maxLength = 0;
        int left = 0;

        for (int right = 0; right < s.Length; right++)
        {
            // Expand: add right character
            char c = s[right];
            charCount.TryGetValue(c, out int count);
            charCount[c] = count + 1;

            // Shrink: when too many distinct characters
            while (charCount.Count > k)
            {
                char leftChar = s[left];
                charCount[leftChar]--;
                if (charCount[leftChar] == 0)
                {
                    charCount.Remove(leftChar);
                }
                left++;
            }

            maxLength = Math.Max(maxLength, right - left + 1);
        }

        return maxLength;
    }
}
```

---

## 6. Step-by-Step Dry Run

### Fixed Window: Max Sum Subarray (k=3)
**Input:** nums = [2, 1, 5, 1, 3, 2], k = 3

```
Initial window [2, 1, 5]: sum = 8, maxSum = 8

Slide 1: Remove 2, Add 1 → [1, 5, 1]: sum = 8 - 2 + 1 = 7, maxSum = 8
Slide 2: Remove 1, Add 3 → [5, 1, 3]: sum = 7 - 1 + 3 = 9, maxSum = 9 ✅
Slide 3: Remove 5, Add 2 → [1, 3, 2]: sum = 9 - 5 + 2 = 6, maxSum = 9

Output: 9 ✅
```

### Variable Window: Longest Substring Without Repeating
**Input:** s = "abcabcbb"

```
Step 1: right=0, c='a', window={a}, left=0, len=1, max=1
Step 2: right=1, c='b', window={a,b}, left=0, len=2, max=2
Step 3: right=2, c='c', window={a,b,c}, left=0, len=3, max=3
Step 4: right=3, c='a', 'a' seen at pos 0!
  left jumps to 1, window={b,c,a}, len=3, max=3
Step 5: right=4, c='b', 'b' seen at pos 1!
  left jumps to 2, window={c,a,b}, len=3, max=3
Step 6: right=5, c='c', 'c' seen at pos 2!
  left jumps to 3, window={a,b,c}, len=3, max=3
Step 7: right=6, c='b', 'b' seen at pos 4!
  left jumps to 5, window={c,b}, len=2, max=3
Step 8: right=7, c='b', 'b' seen at pos 6!
  left jumps to 7, window={b}, len=1, max=3

Output: 3 ✅ (substring "abc")
```

### Variable Window: Minimum Size Subarray Sum
**Input:** nums = [2, 3, 1, 2, 4, 3], target = 7

```
right=0: sum=2, not ≥ 7
right=1: sum=5, not ≥ 7
right=2: sum=6, not ≥ 7
right=3: sum=8 ≥ 7 ✅ → min=4, shrink: sum=8-2=6, left=1
right=4: sum=6+4=10 ≥ 7 ✅ → min=4
  shrink: sum=10-3=7 ≥ 7 ✅ → min=3 ✅
  shrink: sum=7-1=6, left=3
right=5: sum=6+3=9 ≥ 7 ✅ → min=3
  shrink: sum=9-2=7 ≥ 7 ✅ → min=min(3,2)=2 ✅
  shrink: sum=7-4=3, left=5

Output: 2 ✅ (subarray [4, 3])
```

---

## 7. Variations Asked in Interviews

### Variation 1: Maximum Consecutive Ones III

```csharp
public class Solution
{
    /// <summary>
    /// Given binary array and k, find maximum consecutive 1's if you can flip at most k 0's.
    /// Sliding window: track number of 0's in window.
    /// Time: O(n), Space: O(1)
    /// </summary>
    public int LongestOnes(int[] nums, int k)
    {
        int left = 0, maxLength = 0, zeroCount = 0;

        for (int right = 0; right < nums.Length; right++)
        {
            if (nums[right] == 0) zeroCount++;

            while (zeroCount > k)
            {
                if (nums[left] == 0) zeroCount--;
                left++;
            }

            maxLength = Math.Max(maxLength, right - left + 1);
        }

        return maxLength;
    }
}
```

### Variation 2: Permutation in String

```csharp
public class Solution
{
    /// <summary>
    /// Check if s2 contains a permutation of s1.
    /// Fixed window of size s1.Length, sliding across s2.
    /// Time: O(n), Space: O(1)
    /// </summary>
    public bool CheckInclusion(string s1, string s2)
    {
        if (s1.Length > s2.Length) return false;

        int[] s1Count = new int[26];
        int[] windowCount = new int[26];

        // Count s1 characters
        foreach (char c in s1)
        {
            s1Count[c - 'a']++;
        }

        // Initialize first window
        for (int i = 0; i < s1.Length; i++)
        {
            windowCount[s2[i] - 'a']++;
        }

        if (Matches(s1Count, windowCount)) return true;

        // Slide the window
        for (int i = s1.Length; i < s2.Length; i++)
        {
            windowCount[s2[i] - 'a']++;           // Add right
            windowCount[s2[i - s1.Length] - 'a']--; // Remove left

            if (Matches(s1Count, windowCount)) return true;
        }

        return false;
    }

    private bool Matches(int[] a, int[] b)
    {
        for (int i = 0; i < 26; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }
}
```

### Variation 3: Fruit Into Baskets (At Most 2 Types)

```csharp
public class Solution
{
    /// <summary>
    /// Find longest subarray with at most 2 distinct values.
    /// This is "Longest Substring with At Most K Distinct" where k=2.
    /// Time: O(n), Space: O(1)
    /// </summary>
    public int TotalFruit(int[] fruits)
    {
        var basket = new Dictionary<int, int>(); // fruit type → count
        int maxFruits = 0, left = 0;

        for (int right = 0; right < fruits.Length; right++)
        {
            basket.TryGetValue(fruits[right], out int count);
            basket[fruits[right]] = count + 1;

            while (basket.Count > 2)
            {
                int leftFruit = fruits[left];
                basket[leftFruit]--;
                if (basket[leftFruit] == 0) basket.Remove(leftFruit);
                left++;
            }

            maxFruits = Math.Max(maxFruits, right - left + 1);
        }

        return maxFruits;
    }
}
```

### Variation 4: Substring with Concatenation of All Words

```csharp
public class Solution
{
    /// <summary>
    /// Find all starting indices of substrings that are a concatenation 
    /// of all words (each word same length).
    /// Time: O(n * wordLen * numWords), Space: O(numWords)
    /// </summary>
    public IList<int> FindSubstring(string s, string[] words)
    {
        var result = new List<int>();
        if (words.Length == 0 || s.Length == 0) return result;

        int wordLen = words[0].Length;
        int totalLen = wordLen * words.Length;

        var wordCount = new Dictionary<string, int>();
        foreach (string word in words)
        {
            wordCount.TryGetValue(word, out int count);
            wordCount[word] = count + 1;
        }

        for (int i = 0; i <= s.Length - totalLen; i++)
        {
            var seen = new Dictionary<string, int>();
            int j;

            for (j = 0; j < words.Length; j++)
            {
                string word = s.Substring(i + j * wordLen, wordLen);

                if (!wordCount.ContainsKey(word)) break;

                seen.TryGetValue(word, out int count);
                seen[word] = count + 1;

                if (seen[word] > wordCount[word]) break;
            }

            if (j == words.Length) result.Add(i);
        }

        return result;
    }
}
```

---

## 8. Real Backend Analogy (.NET / DB / API)

### Analogy 1: Rate Limiting (Sliding Window Counter)

```csharp
/// <summary>
/// Production rate limiter using sliding window.
/// Limits requests per time window.
/// </summary>
public class SlidingWindowRateLimiter
{
    private readonly Queue<DateTime> _requestTimestamps = new();
    private readonly int _maxRequests;
    private readonly TimeSpan _window;

    public SlidingWindowRateLimiter(int maxRequests, TimeSpan window)
    {
        _maxRequests = maxRequests;
        _window = window;
    }

    public bool AllowRequest()
    {
        var now = DateTime.UtcNow;

        // Remove expired timestamps (shrink left side of window)
        while (_requestTimestamps.Count > 0 && 
               now - _requestTimestamps.Peek() > _window)
        {
            _requestTimestamps.Dequeue();
        }

        // Check if within limit
        if (_requestTimestamps.Count < _maxRequests)
        {
            _requestTimestamps.Enqueue(now); // Expand right
            return true;
        }

        return false; // Rate limited
    }
}
```

### Analogy 2: Rolling Metrics (Fixed Window)

```csharp
/// <summary>
/// Calculate rolling average response time over last N requests.
/// This is a fixed-size sliding window.
/// </summary>
public class RollingMetrics
{
    private readonly Queue<double> _window = new();
    private readonly int _windowSize;
    private double _windowSum = 0;

    public RollingMetrics(int windowSize) => _windowSize = windowSize;

    public double AddAndGetAverage(double responseTime)
    {
        _window.Enqueue(responseTime);   // Add right
        _windowSum += responseTime;

        if (_window.Count > _windowSize)
        {
            _windowSum -= _window.Dequeue(); // Remove left
        }

        return _windowSum / _window.Count;
    }
}
```

### Analogy 3: Database Pagination with Cursor

```csharp
// Cursor-based pagination IS a sliding window
// The "window" slides across the dataset

var results = await _dbContext.Products
    .Where(p => p.Id > lastSeenId)    // Left boundary (cursor)
    .OrderBy(p => p.Id)
    .Take(pageSize)                    // Window size
    .ToListAsync();

// Each "page" is a fixed-size window sliding through the data
```

### Analogy 4: Log Aggregation (Time-based Window)

```csharp
/// <summary>
/// Count errors in the last 5 minutes.
/// Variable window based on time.
/// </summary>
public class ErrorCounter
{
    private readonly SortedList<DateTime, int> _errors = new();

    public int GetRecentErrorCount(TimeSpan window)
    {
        var cutoff = DateTime.UtcNow - window;
        
        // Remove entries outside the window (shrink left)
        while (_errors.Count > 0 && _errors.Keys[0] < cutoff)
        {
            _errors.RemoveAt(0);
        }

        return _errors.Values.Sum();
    }
}
```

---

## 9. Common Mistakes

### Mistake 1: Using sliding window with negative numbers for sum problems

```csharp
// ❌ WRONG: Can't use sliding window for subarray sum with negatives
// Because adding more elements might DECREASE the sum
int[] nums = { 2, -1, 3, -2, 4 };
// Sliding window won't work here — use prefix sum + HashMap instead
```

### Mistake 2: Wrong shrink condition

```csharp
// For MINIMUM window: shrink while condition IS met
while (windowSum >= target)  // ✅ Correct for minimum
{
    minLength = Math.Min(minLength, right - left + 1);
    windowSum -= nums[left++];
}

// For MAXIMUM window: shrink while condition IS NOT met
while (distinctCount > k)    // ✅ Correct for maximum
{
    // Remove left element
    left++;
}
maxLength = Math.Max(maxLength, right - left + 1); // Update after shrinking
```

### Mistake 3: Forgetting to update the window state when shrinking

```csharp
// ❌ BAD: Moving left pointer without updating window state
while (condition)
{
    left++; // Moved pointer but didn't remove element from hashmap/count!
}

// ✅ GOOD: Update state then move
while (condition)
{
    charCount[s[left]]--;
    if (charCount[s[left]] == 0) charCount.Remove(s[left]);
    left++;
}
```

### Mistake 4: Off-by-one in window size

```csharp
// Window from index left to right has size:
int windowSize = right - left + 1;  // ✅ Inclusive on both ends

// ❌ WRONG
int windowSize = right - left;  // Off by one!
```

---

## 10. Advanced Version

### Sliding Window Maximum (Monotonic Deque)

```csharp
public class Solution
{
    /// <summary>
    /// Find maximum in every window of size k.
    /// Use Monotonic Deque (stores indices in decreasing order of values).
    /// Time: O(n), Space: O(k)
    /// </summary>
    public int[] MaxSlidingWindow(int[] nums, int k)
    {
        var result = new int[nums.Length - k + 1];
        var deque = new LinkedList<int>(); // Stores indices

        for (int i = 0; i < nums.Length; i++)
        {
            // Remove elements outside window from front
            while (deque.Count > 0 && deque.First.Value <= i - k)
            {
                deque.RemoveFirst();
            }

            // Remove elements smaller than current from back
            // (they'll never be the maximum)
            while (deque.Count > 0 && nums[deque.Last.Value] <= nums[i])
            {
                deque.RemoveLast();
            }

            deque.AddLast(i);

            // Window is complete (i >= k - 1)
            if (i >= k - 1)
            {
                result[i - k + 1] = nums[deque.First.Value];
            }
        }

        return result;
    }
}
```

### Sliding Window with Multiple Conditions

```csharp
/// <summary>
/// Find longest substring that contains:
/// - At most k distinct characters
/// - At least one uppercase letter
/// - Length divisible by 3
/// 
/// Real interview scenario: multiple constraints in one window.
/// </summary>
public int ComplexWindow(string s, int k)
{
    var charCount = new Dictionary<char, int>();
    int left = 0, maxLength = 0;
    int upperCount = 0;

    for (int right = 0; right < s.Length; right++)
    {
        char c = s[right];
        charCount.TryGetValue(c, out int count);
        charCount[c] = count + 1;
        if (char.IsUpper(c)) upperCount++;

        // Shrink when constraint violated
        while (charCount.Count > k)
        {
            char leftChar = s[left];
            charCount[leftChar]--;
            if (charCount[leftChar] == 0) charCount.Remove(leftChar);
            if (char.IsUpper(leftChar)) upperCount--;
            left++;
        }

        int windowLen = right - left + 1;
        if (upperCount >= 1 && windowLen % 3 == 0)
        {
            maxLength = Math.Max(maxLength, windowLen);
        }
    }

    return maxLength;
}
```

---

## 📋 Summary Cheat Sheet

```
Sliding Window Pattern:
├── When to use → contiguous subarray/substring, window problems
├── Two types:
│   ├── Fixed size: slide one at a time, add right, remove left
│   └── Variable size: expand right, shrink left based on condition
├── Time → O(n) — each element enters and leaves window at most once
├── Space → O(1) to O(k) depending on what you track
├── Key insight → Don't recompute, adjust incrementally
├── Interview signal → "contiguous", "substring", "window", "consecutive"
└── Production use → rate limiting, rolling metrics, log aggregation
```

---

**← [Pattern 3: Binary Search](./Part-03_Binary-Search.md) | [Pattern 5: Stack / Queue →](./Part-05_Stack-Queue.md)**

# Pattern 1: HashMap — Full Deep Dive

> **The most fundamental pattern in all of DSA.**
> If you master HashMap, you unlock shortcuts for 40%+ of interview problems.

---

## 1. Problem Intuition

### What is a HashMap?

A HashMap (called `Dictionary<TKey, TValue>` in C#) is a data structure that stores **key-value pairs** and provides **O(1) average-time** lookup, insertion, and deletion.

### The Core Idea

Think of it this way:

> **"I need to quickly check if I've seen something before, or quickly find something by its identifier."**

That's the HashMap pattern.

#### Mental Model

Imagine a **post office** with numbered PO boxes:
- Each PO box has a **unique number** (the key)
- Inside each box is a **letter** (the value)
- You don't search through all boxes — you go **directly** to the right box number

This "go directly to the right box" capability is what makes HashMap O(1).

### How It Works Internally

```
Input Key: "ashutosh"
    ↓
Hash Function: GetHashCode() → 738291
    ↓
Bucket Index: 738291 % bucketCount → 5
    ↓
Bucket 5: [ ("ashutosh", value) ]
```

1. **Hash Function** converts the key to an integer (hash code)
2. **Modulo Operation** converts the hash code to a bucket index
3. **Bucket** stores the key-value pair
4. **Collision Handling** — when two keys map to the same bucket, C# uses **chaining** (linked list in the bucket)

### C# Internal: `Dictionary<TKey, TValue>`

```csharp
// Internally, Dictionary uses:
// - int[] _buckets       → maps hash to entry index
// - Entry[] _entries     → stores the actual key-value pairs
// - Each Entry has:      → hashCode, next (for chaining), key, value

struct Entry
{
    public int hashCode;    // Lower 31 bits of hash code, -1 if unused
    public int next;        // Index of next entry in chain, -1 if last
    public TKey key;        // Key of entry
    public TValue value;    // Value of entry
}
```

### Time Complexity

| Operation | Average | Worst Case |
|-----------|---------|------------|
| Add | O(1) | O(n) — rehashing |
| Lookup | O(1) | O(n) — all keys collide |
| Remove | O(1) | O(n) — all keys collide |
| ContainsKey | O(1) | O(n) |
| ContainsValue | O(n) | O(n) — always linear scan |

### Space Complexity

- **O(n)** where n = number of key-value pairs stored

---

## 2. When to Use HashMap Pattern

Use HashMap when the problem says (or implies):

| Keyword / Signal | What It Means | Example Problem |
|-----------------|---------------|-----------------|
| **find pair** | Need to match two things | Two Sum |
| **find duplicate** | Need to check "have I seen this before?" | Contains Duplicate |
| **count frequency** | Need to count occurrences | Top K Frequent Elements |
| **check if exists** | Need O(1) existence check | Valid Anagram |
| **lookup fast** | Need to avoid nested loops | Group Anagrams |
| **store visited** | Need to track seen states | Graph traversal |
| **cache** | Need to remember computed results | Memoization |
| **prefix sum** | Need running totals mapped to indices | Subarray Sum Equals K |
| **mapping** | Need a relationship between two things | Isomorphic Strings |
| **group by** | Need to categorize items | Group Anagrams |

### Decision Tree

```
Problem requires fast lookup?
├── YES → Is it key-value relationship?
│   ├── YES → Dictionary<TKey, TValue>
│   └── NO → Just existence check?
│       ├── YES → HashSet<T>
│       └── NO → Consider other patterns
└── NO → Array, List, or sorting approach
```

---

## 3. Brute Force Approach

### Problem: Find if any two numbers in an array sum to a target

**Brute Force: Check every pair**

```csharp
public class Solution
{
    // Brute Force: O(n²) time, O(1) space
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
        return new int[] { }; // No solution found
    }
}
```

**Why this is bad:**
- Two nested loops → O(n²)
- For n = 10,000 → 100,000,000 operations
- For n = 1,000,000 → will timeout in interview

**The insight:** In the inner loop, you're asking: *"Does the complement (target - nums[i]) exist in the array?"*

That's a **lookup** question. And HashMap answers lookups in O(1).

---

## 4. Optimal Approach

### Core Technique: Store as you go

Instead of checking every pair, **store each number's value and index** in a HashMap as you iterate.

For each number:
1. Calculate complement = target - current number
2. Check if complement exists in HashMap → O(1)
3. If yes → found the pair
4. If no → store current number in HashMap for future lookups

```
Key insight: You're trading SPACE for TIME.
- Brute Force: O(n²) time, O(1) space
- HashMap:     O(n)  time, O(n) space
```

### Why This Works

You're converting a **search problem** (inner loop scanning all elements) into a **lookup problem** (HashMap check in O(1)).

---

## 5. C# Implementation

### Problem: Two Sum (HashMap Pattern Demo)

```csharp
public class Solution
{
    /// <summary>
    /// Given an array of integers and a target, return indices of two numbers 
    /// that add up to the target.
    /// Time: O(n), Space: O(n)
    /// </summary>
    public int[] TwoSum(int[] nums, int target)
    {
        // Key = number value, Value = index in array
        var map = new Dictionary<int, int>();

        for (int i = 0; i < nums.Length; i++)
        {
            int complement = target - nums[i];

            // Check if complement was already seen
            if (map.ContainsKey(complement))
            {
                return new int[] { map[complement], i };
            }

            // Store current number with its index
            // TryAdd handles duplicate values gracefully
            map.TryAdd(nums[i], i);
        }

        throw new ArgumentException("No two sum solution exists.");
    }
}
```

### Problem: Contains Duplicate

```csharp
public class Solution
{
    /// <summary>
    /// Return true if any value appears at least twice in the array.
    /// Time: O(n), Space: O(n)
    /// </summary>
    public bool ContainsDuplicate(int[] nums)
    {
        // HashSet is a HashMap without values — only keys
        var seen = new HashSet<int>();

        foreach (int num in nums)
        {
            // HashSet.Add returns false if element already exists
            if (!seen.Add(num))
            {
                return true; // Duplicate found!
            }
        }

        return false;
    }
}
```

### Problem: Frequency Count

```csharp
public class Solution
{
    /// <summary>
    /// Count frequency of each character in a string.
    /// Time: O(n), Space: O(k) where k = unique characters
    /// </summary>
    public Dictionary<char, int> CharacterFrequency(string s)
    {
        var freq = new Dictionary<char, int>();

        foreach (char c in s)
        {
            // Pattern 1: Traditional check-and-update
            if (freq.ContainsKey(c))
            {
                freq[c]++;
            }
            else
            {
                freq[c] = 1;
            }
        }

        return freq;
    }

    /// <summary>
    /// Same thing, but using modern C# patterns.
    /// </summary>
    public Dictionary<char, int> CharacterFrequencyModern(string s)
    {
        var freq = new Dictionary<char, int>();

        foreach (char c in s)
        {
            // Pattern 2: TryGetValue (avoids double lookup)
            freq.TryGetValue(c, out int count);
            freq[c] = count + 1;
        }

        return freq;
    }

    /// <summary>
    /// Using CollectionsMarshal for maximum performance (C# 10+/.NET 6+)
    /// </summary>
    public Dictionary<char, int> CharacterFrequencyHighPerf(string s)
    {
        var freq = new Dictionary<char, int>();

        foreach (char c in s)
        {
            // Pattern 3: GetValueRefOrAddDefault — zero-copy update
            ref int count = ref System.Runtime.InteropServices
                .CollectionsMarshal.GetValueRefOrAddDefault(freq, c, out _);
            count++;
        }

        return freq;
    }
}
```

### Problem: Valid Anagram

```csharp
public class Solution
{
    /// <summary>
    /// Given two strings s and t, return true if t is an anagram of s.
    /// Time: O(n), Space: O(k) where k = unique characters
    /// </summary>
    public bool IsAnagram(string s, string t)
    {
        if (s.Length != t.Length) return false;

        var charCount = new Dictionary<char, int>();

        // Count characters in s (increment)
        foreach (char c in s)
        {
            charCount.TryGetValue(c, out int count);
            charCount[c] = count + 1;
        }

        // Subtract characters in t (decrement)
        foreach (char c in t)
        {
            if (!charCount.ContainsKey(c) || charCount[c] == 0)
            {
                return false;
            }
            charCount[c]--;
        }

        return true;
    }

    /// <summary>
    /// Optimized version using fixed-size array when input is lowercase English letters.
    /// Time: O(n), Space: O(1) — because array size is fixed at 26
    /// </summary>
    public bool IsAnagramOptimized(string s, string t)
    {
        if (s.Length != t.Length) return false;

        int[] count = new int[26];

        for (int i = 0; i < s.Length; i++)
        {
            count[s[i] - 'a']++;
            count[t[i] - 'a']--;
        }

        foreach (int c in count)
        {
            if (c != 0) return false;
        }

        return true;
    }
}
```

### Problem: Group Anagrams

```csharp
public class Solution
{
    /// <summary>
    /// Given an array of strings, group anagrams together.
    /// Time: O(n * k log k) where k = max string length
    /// Space: O(n * k)
    /// </summary>
    public IList<IList<string>> GroupAnagrams(string[] strs)
    {
        // Key = sorted string (canonical form), Value = list of anagrams
        var map = new Dictionary<string, IList<string>>();

        foreach (string s in strs)
        {
            // Sort characters to create canonical key
            char[] chars = s.ToCharArray();
            Array.Sort(chars);
            string key = new string(chars);

            if (!map.ContainsKey(key))
            {
                map[key] = new List<string>();
            }

            map[key].Add(s);
        }

        return map.Values.ToList();
    }

    /// <summary>
    /// Optimized: Use character count as key instead of sorting.
    /// Time: O(n * k) — no sorting needed
    /// Space: O(n * k)
    /// </summary>
    public IList<IList<string>> GroupAnagramsOptimized(string[] strs)
    {
        var map = new Dictionary<string, IList<string>>();

        foreach (string s in strs)
        {
            // Build frequency key: "1#0#0#...#0" for 26 chars
            int[] count = new int[26];
            foreach (char c in s)
            {
                count[c - 'a']++;
            }

            // Create unique key from frequency array
            string key = string.Join("#", count);

            if (!map.ContainsKey(key))
            {
                map[key] = new List<string>();
            }

            map[key].Add(s);
        }

        return map.Values.ToList();
    }
}
```

---

## 6. Step-by-Step Dry Run

### Problem: Two Sum
**Input:** nums = [2, 7, 11, 15], target = 9

```
Step 1: i = 0, nums[0] = 2
  complement = 9 - 2 = 7
  map = {} → 7 NOT in map
  Add to map: { 2: 0 }
  map = { 2: 0 }

Step 2: i = 1, nums[1] = 7
  complement = 9 - 7 = 2
  map = { 2: 0 } → 2 IS in map! ✅
  Return [map[2], 1] = [0, 1]

Output: [0, 1] ✅
```

### Problem: Contains Duplicate
**Input:** nums = [1, 2, 3, 1]

```
Step 1: num = 1
  seen = {} → Add(1) returns true (added successfully)
  seen = { 1 }

Step 2: num = 2
  seen = { 1 } → Add(2) returns true
  seen = { 1, 2 }

Step 3: num = 3
  seen = { 1, 2 } → Add(3) returns true
  seen = { 1, 2, 3 }

Step 4: num = 1
  seen = { 1, 2, 3 } → Add(1) returns false ❌ (already exists!)
  Return true → Duplicate found!

Output: true ✅
```

### Problem: Valid Anagram
**Input:** s = "anagram", t = "nagaram"

```
Phase 1: Count characters in s = "anagram"
  a:3, n:1, g:1, r:1, m:1

Phase 2: Subtract characters in t = "nagaram"
  n → count[n] = 1 → 0 ✓
  a → count[a] = 3 → 2 ✓
  g → count[g] = 1 → 0 ✓
  a → count[a] = 2 → 1 ✓
  r → count[r] = 1 → 0 ✓
  a → count[a] = 1 → 0 ✓
  m → count[m] = 1 → 0 ✓

All counts are 0 → Return true ✅
```

### Problem: Group Anagrams
**Input:** strs = ["eat", "tea", "tan", "ate", "nat", "bat"]

```
Step 1: "eat" → sorted = "aet" → map = { "aet": ["eat"] }
Step 2: "tea" → sorted = "aet" → map = { "aet": ["eat", "tea"] }
Step 3: "tan" → sorted = "ant" → map = { "aet": ["eat", "tea"], "ant": ["tan"] }
Step 4: "ate" → sorted = "aet" → map = { "aet": ["eat", "tea", "ate"], "ant": ["tan"] }
Step 5: "nat" → sorted = "ant" → map = { "aet": ["eat", "tea", "ate"], "ant": ["tan", "nat"] }
Step 6: "bat" → sorted = "abt" → map = { "aet": ["eat", "tea", "ate"], "ant": ["tan", "nat"], "abt": ["bat"] }

Output: [["eat", "tea", "ate"], ["tan", "nat"], ["bat"]] ✅
```

---

## 7. Variations Asked in Interviews

### Variation 1: First Non-Repeating Character

```csharp
public class Solution
{
    /// <summary>
    /// Find the first non-repeating character in a string.
    /// Return its index, or -1 if none exists.
    /// </summary>
    public int FirstUniqChar(string s)
    {
        var freq = new Dictionary<char, int>();

        // First pass: count frequencies
        foreach (char c in s)
        {
            freq.TryGetValue(c, out int count);
            freq[c] = count + 1;
        }

        // Second pass: find first with frequency 1
        for (int i = 0; i < s.Length; i++)
        {
            if (freq[s[i]] == 1)
            {
                return i;
            }
        }

        return -1;
    }
}
```

### Variation 2: Isomorphic Strings

```csharp
public class Solution
{
    /// <summary>
    /// Two strings are isomorphic if characters in s can be replaced to get t.
    /// No two characters may map to the same character, but a character may map to itself.
    /// "egg" and "add" → true (e→a, g→d)
    /// "foo" and "bar" → false (o maps to both a and r)
    /// </summary>
    public bool IsIsomorphic(string s, string t)
    {
        if (s.Length != t.Length) return false;

        var sToT = new Dictionary<char, char>(); // s char → t char
        var tToS = new Dictionary<char, char>(); // t char → s char (reverse mapping)

        for (int i = 0; i < s.Length; i++)
        {
            char sc = s[i], tc = t[i];

            // Check s→t mapping
            if (sToT.ContainsKey(sc))
            {
                if (sToT[sc] != tc) return false;
            }
            else
            {
                sToT[sc] = tc;
            }

            // Check t→s mapping (to prevent two chars mapping to same target)
            if (tToS.ContainsKey(tc))
            {
                if (tToS[tc] != sc) return false;
            }
            else
            {
                tToS[tc] = sc;
            }
        }

        return true;
    }
}
```

### Variation 3: Subarray Sum Equals K (HashMap + Prefix Sum)

```csharp
public class Solution
{
    /// <summary>
    /// Given an integer array and an integer k, return the total number of 
    /// subarrays whose sum equals to k.
    /// 
    /// Key insight: If prefixSum[j] - prefixSum[i] = k, 
    /// then subarray [i+1...j] has sum k.
    /// We store prefix sum frequencies in a HashMap.
    /// 
    /// Time: O(n), Space: O(n)
    /// </summary>
    public int SubarraySum(int[] nums, int k)
    {
        // Key = prefix sum, Value = how many times it occurred
        var prefixSumCount = new Dictionary<int, int>();
        prefixSumCount[0] = 1; // Empty subarray has sum 0

        int currentSum = 0;
        int result = 0;

        foreach (int num in nums)
        {
            currentSum += num;

            // If (currentSum - k) was seen before, those subarrays sum to k
            if (prefixSumCount.ContainsKey(currentSum - k))
            {
                result += prefixSumCount[currentSum - k];
            }

            // Record current prefix sum
            prefixSumCount.TryGetValue(currentSum, out int count);
            prefixSumCount[currentSum] = count + 1;
        }

        return result;
    }
}
```

### Variation 4: Longest Consecutive Sequence

```csharp
public class Solution
{
    /// <summary>
    /// Given an unsorted array of integers, find the length of the 
    /// longest consecutive elements sequence.
    /// Must run in O(n) time — so sorting is not allowed.
    /// 
    /// Key insight: Use HashSet to check O(1) existence.
    /// Only start counting from the beginning of a sequence.
    /// </summary>
    public int LongestConsecutive(int[] nums)
    {
        var numSet = new HashSet<int>(nums);
        int longestStreak = 0;

        foreach (int num in numSet)
        {
            // Only start counting if this is the START of a sequence
            // (i.e., num - 1 does NOT exist in the set)
            if (!numSet.Contains(num - 1))
            {
                int currentNum = num;
                int currentStreak = 1;

                while (numSet.Contains(currentNum + 1))
                {
                    currentNum++;
                    currentStreak++;
                }

                longestStreak = Math.Max(longestStreak, currentStreak);
            }
        }

        return longestStreak;
    }
}
```

### Variation 5: Two Sum — Return All Pairs (not just one)

```csharp
public class Solution
{
    /// <summary>
    /// Find ALL pairs that sum to target. Each element used at most once.
    /// </summary>
    public IList<int[]> TwoSumAllPairs(int[] nums, int target)
    {
        var result = new List<int[]>();
        var map = new Dictionary<int, List<int>>(); // value → list of indices

        for (int i = 0; i < nums.Length; i++)
        {
            int complement = target - nums[i];

            if (map.ContainsKey(complement) && map[complement].Count > 0)
            {
                int j = map[complement][0];
                map[complement].RemoveAt(0);
                result.Add(new int[] { j, i });
            }
            else
            {
                if (!map.ContainsKey(nums[i]))
                {
                    map[nums[i]] = new List<int>();
                }
                map[nums[i]].Add(i);
            }
        }

        return result;
    }
}
```

---

## 8. Real Backend Analogy (.NET / DB / API)

### Analogy 1: In-Memory Cache (IMemoryCache)

```csharp
// IMemoryCache in ASP.NET Core IS a HashMap
// Key = cache key, Value = cached data

public class ProductService
{
    private readonly IMemoryCache _cache;
    private readonly IProductRepository _repository;

    public ProductService(IMemoryCache cache, IProductRepository repository)
    {
        _cache = cache;
        _repository = repository;
    }

    public async Task<Product> GetProduct(int id)
    {
        string cacheKey = $"product:{id}";

        // This is literally the HashMap pattern:
        // 1. Check if key exists → O(1)
        // 2. If yes → return cached value
        // 3. If no → compute and store
        if (_cache.TryGetValue(cacheKey, out Product product))
        {
            return product; // Cache HIT — O(1) lookup
        }

        product = await _repository.GetByIdAsync(id);
        _cache.Set(cacheKey, product, TimeSpan.FromMinutes(10));
        return product;
    }
}
```

### Analogy 2: Database Index

```sql
-- A database index IS a HashMap (B-Tree, but similar concept)
-- Without index: Full table scan → O(n) → like brute force
-- With index: Direct lookup → O(log n) → like HashMap

-- Without index (brute force):
SELECT * FROM Orders WHERE CustomerId = 123;
-- Scans every row → SLOW

-- With index (HashMap-style):
CREATE INDEX IX_Orders_CustomerId ON Orders(CustomerId);
SELECT * FROM Orders WHERE CustomerId = 123;
-- Jumps directly to matching rows → FAST
```

### Analogy 3: ASP.NET Core Routing

```csharp
// ASP.NET Core request routing IS a HashMap
// Key = route template, Value = controller action

// When a request comes in:
// 1. Hash the request path → O(1)
// 2. Find matching route → O(1)
// 3. Execute controller action

// Without HashMap: scan all routes sequentially → O(n)
// With HashMap: direct lookup → O(1)

app.MapGet("/api/products/{id}", GetProduct);    // Stored in route table (HashMap)
app.MapGet("/api/orders/{id}", GetOrder);         // Stored in route table (HashMap)
app.MapPost("/api/products", CreateProduct);      // Stored in route table (HashMap)
```

### Analogy 4: Dependency Injection Container

```csharp
// The DI container IS a HashMap
// Key = Type (interface), Value = Factory/Instance

// Registration (HashMap.Add):
builder.Services.AddScoped<IProductService, ProductService>();
// Internally: serviceMap[typeof(IProductService)] = () => new ProductService();

// Resolution (HashMap.Lookup):
var service = serviceProvider.GetService<IProductService>();
// Internally: return serviceMap[typeof(IProductService)].Invoke();
```

### Analogy 5: Request Deduplication

```csharp
// In message-driven systems, HashMap prevents processing duplicates
// Key = MessageId, Value = ProcessedTimestamp

public class IdempotentConsumer
{
    private readonly Dictionary<Guid, DateTime> _processedMessages = new();

    public async Task Handle(OrderEvent message)
    {
        // HashMap pattern: check if already processed
        if (_processedMessages.ContainsKey(message.MessageId))
        {
            return; // Already processed — skip (idempotent)
        }

        // Process message...
        await ProcessOrder(message);

        // Mark as processed
        _processedMessages[message.MessageId] = DateTime.UtcNow;
    }
}
```

---

## 9. Common Mistakes

### Mistake 1: Using `ContainsKey` + indexer (double lookup)

```csharp
// ❌ BAD: Two hash lookups
if (map.ContainsKey(key))
{
    var value = map[key]; // Second lookup!
}

// ✅ GOOD: Single hash lookup
if (map.TryGetValue(key, out var value))
{
    // Use value directly
}
```

**Why it matters:** In hot paths (millions of operations), this doubles your hash computations.

### Mistake 2: Forgetting that `Dictionary` throws on missing key

```csharp
// ❌ CRASHES: KeyNotFoundException
var value = map["nonexistent_key"];

// ✅ SAFE: Returns false if key doesn't exist
if (map.TryGetValue("nonexistent_key", out var value))
{
    // Use value
}

// ✅ ALSO SAFE: Provide default
var value = map.GetValueOrDefault("nonexistent_key", defaultValue);
```

### Mistake 3: Using mutable objects as keys

```csharp
// ❌ DANGEROUS: List<int> uses reference equality by default
var map = new Dictionary<List<int>, string>();
var key1 = new List<int> { 1, 2, 3 };
map[key1] = "found";

var key2 = new List<int> { 1, 2, 3 };
Console.WriteLine(map.ContainsKey(key2)); // FALSE! Different reference

// ✅ SAFE: Use immutable types or implement IEqualityComparer
var map = new Dictionary<string, string>(); // strings are immutable
// Or use tuples:
var map = new Dictionary<(int, int), string>();
map[(1, 2)] = "found";
Console.WriteLine(map.ContainsKey((1, 2))); // TRUE!
```

### Mistake 4: Not initializing with capacity

```csharp
// ❌ BAD: Causes multiple resizes for large datasets
var map = new Dictionary<int, int>();
for (int i = 0; i < 1_000_000; i++)
{
    map[i] = i; // Triggers internal array resizing multiple times
}

// ✅ GOOD: Pre-allocate capacity
var map = new Dictionary<int, int>(capacity: 1_000_000);
for (int i = 0; i < 1_000_000; i++)
{
    map[i] = i; // No resizing needed
}
```

### Mistake 5: Using HashMap when array suffices

```csharp
// ❌ OVERKILL: When keys are small integers (0-25)
var charFreq = new Dictionary<char, int>();
foreach (char c in s)
{
    charFreq.TryGetValue(c, out int count);
    charFreq[c] = count + 1;
}

// ✅ BETTER: Use array — faster, less memory
int[] charFreq = new int[26];
foreach (char c in s)
{
    charFreq[c - 'a']++;
}
```

### Mistake 6: Confusing `HashSet` and `Dictionary`

```csharp
// HashSet<T>   → when you only care about EXISTENCE (no value needed)
// Dictionary<K,V> → when you need to ASSOCIATE a value with each key

// ❌ WASTEFUL: Using Dictionary when you only need existence
var map = new Dictionary<int, bool>();
map[5] = true;
if (map.ContainsKey(5)) { ... }

// ✅ CORRECT: Use HashSet
var set = new HashSet<int>();
set.Add(5);
if (set.Contains(5)) { ... }
```

### Mistake 7: Thread-safety issues

```csharp
// ❌ NOT THREAD-SAFE: Dictionary in multi-threaded code
var map = new Dictionary<string, int>();
// Concurrent writes can corrupt internal state!

// ✅ THREAD-SAFE: Use ConcurrentDictionary
var map = new ConcurrentDictionary<string, int>();
map.AddOrUpdate("key", 1, (key, oldValue) => oldValue + 1);

// ✅ OR: Use lock
private readonly object _lock = new();
private readonly Dictionary<string, int> _map = new();

void SafeAdd(string key, int value)
{
    lock (_lock)
    {
        _map[key] = value;
    }
}
```

---

## 10. Advanced Version

### Advanced 1: Custom Equality Comparer

```csharp
// When you need case-insensitive string keys
var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
map["Hello"] = 1;
Console.WriteLine(map["hello"]); // Works! Returns 1

// Custom comparer for complex types
public class PointComparer : IEqualityComparer<int[]>
{
    public bool Equals(int[] x, int[] y)
    {
        if (x.Length != y.Length) return false;
        for (int i = 0; i < x.Length; i++)
        {
            if (x[i] != y[i]) return false;
        }
        return true;
    }

    public int GetHashCode(int[] obj)
    {
        int hash = 17;
        foreach (int val in obj)
        {
            hash = hash * 31 + val;
        }
        return hash;
    }
}

// Usage
var map = new Dictionary<int[], string>(new PointComparer());
map[new int[] { 1, 2 }] = "point";
Console.WriteLine(map[new int[] { 1, 2 }]); // "point"
```

### Advanced 2: `FrozenDictionary` (.NET 8+)

```csharp
using System.Collections.Frozen;

// When your dictionary is set up once and only read after that
// FrozenDictionary is optimized for read-heavy scenarios

var mutable = new Dictionary<string, int>
{
    ["apple"] = 1,
    ["banana"] = 2,
    ["cherry"] = 3
};

FrozenDictionary<string, int> frozen = mutable.ToFrozenDictionary();

// Reads are FASTER than regular Dictionary
// But you CANNOT add/remove after freezing
int value = frozen["apple"]; // Optimized O(1) read
```

### Advanced 3: `ConcurrentDictionary` Patterns

```csharp
// Advanced concurrent patterns for production code

var cache = new ConcurrentDictionary<string, Lazy<Task<ExpensiveResult>>>();

// GetOrAdd with lazy initialization — prevents "thundering herd"
var result = await cache.GetOrAdd(
    "expensive-key",
    key => new Lazy<Task<ExpensiveResult>>(
        () => ComputeExpensiveResultAsync(key)
    )
).Value;

// Only ONE thread computes the value, others wait for the same result
```

### Advanced 4: HashMap with Expiration (TTL)

```csharp
// Simple HashMap with time-based expiration
public class ExpiringDictionary<TKey, TValue> where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, (TValue Value, DateTime Expiry)> _store = new();
    private readonly TimeSpan _ttl;

    public ExpiringDictionary(TimeSpan ttl) => _ttl = ttl;

    public void Set(TKey key, TValue value)
    {
        _store[key] = (value, DateTime.UtcNow + _ttl);
    }

    public bool TryGet(TKey key, out TValue value)
    {
        if (_store.TryGetValue(key, out var entry) && entry.Expiry > DateTime.UtcNow)
        {
            value = entry.Value;
            return true;
        }

        value = default!;
        _store.TryRemove(key, out _); // Clean up expired entry
        return false;
    }
}
```

### Advanced 5: Open Addressing vs Chaining

```
// Two collision resolution strategies:

// 1. CHAINING (what C# Dictionary uses):
//    - Each bucket has a linked list
//    - Collisions → add to the list
//    - PRO: Simple, never runs out of space
//    - CON: Cache-unfriendly (pointer chasing)

Bucket 0: → [("apple", 1)] → [("grape", 7)] → null
Bucket 1: → [("banana", 2)] → null
Bucket 2: → empty
Bucket 3: → [("cherry", 3)] → null

// 2. OPEN ADDRESSING:
//    - All entries stored in the main array
//    - Collision → probe next available slot
//    - PRO: Cache-friendly (sequential memory)
//    - CON: Degrades with high load factor

Bucket 0: ("apple", 1)
Bucket 1: ("banana", 2)
Bucket 2: ("grape", 7)   ← was hashed to bucket 0, but probed here
Bucket 3: ("cherry", 3)
```

---

## 📋 Summary Cheat Sheet

```
HashMap Pattern:
├── When to use → lookup, existence, frequency, pairing, caching
├── C# Type → Dictionary<TKey, TValue> or HashSet<T>
├── Time → O(1) average for add/lookup/delete
├── Space → O(n)
├── Key insight → Trade space for time
├── Interview signal → "find pair", "count", "duplicate", "lookup"
└── Production use → caching, DI, routing, indexing, deduplication
```

---

**Next: [Pattern 2 — Two Sum →](./Part-02_Two-Sum.md)**

# Pattern 10: LRU Cache — Full Deep Dive

> **Where DSA meets System Design.** LRU Cache combines HashMap + Doubly Linked List and is asked in both coding rounds AND system design interviews.

---

## 1. Problem Intuition

### What is LRU Cache?

LRU = **Least Recently Used**. A cache that evicts the least recently used item when it reaches capacity.

### The Core Idea

> *"Build a data structure that supports get() and put() in O(1) time, and automatically removes the oldest unused item when full."*

### Why Two Data Structures?

```
HashMap alone → O(1) lookup, but can't track usage order
LinkedList alone → O(1) insert/remove, but O(n) lookup
HashMap + Doubly Linked List → O(1) for everything!

HashMap: key → pointer to linked list node   → O(1) lookup
DLL:     maintains order of usage             → O(1) move to front / remove from back
```

### Mental Model: Library Reading Desk

- You have a **reading desk** with limited space (capacity)
- Books you use go to the **front** of the desk (most recently used)
- When the desk is full and you bring a new book, the book at the **back** (least recently used) gets returned to the shelf
- You have an **index card** (HashMap) to find any book instantly

---

## 2. When to Use LRU Cache

| Signal | Example |
|--------|---------|
| **"Design a cache"** | LRU Cache |
| **"Limited capacity + eviction"** | Memory cache, browser cache |
| **"Most recently used"** | MRU cache (variant) |
| **"Eviction policy"** | LRU, LFU, FIFO cache |
| **System design: caching layer** | Redis, Memcached internals |

### LRU vs Other Eviction Policies

```
LRU  → Least Recently Used → evict oldest unused → most common
LFU  → Least Frequently Used → evict least popular → complex
FIFO → First In First Out → evict oldest inserted → simple but less smart
MRU  → Most Recently Used → evict newest → special cases only
```

---

## 3. Brute Force Approach

```csharp
// Use a list to track order + dictionary for lookup
// Move to front on access → O(n) because list removal is O(n)
public class LRUCacheBruteForce
{
    private readonly int _capacity;
    private readonly List<int> _order = new();      // Usage order
    private readonly Dictionary<int, int> _map = new(); // Key → Value

    public LRUCacheBruteForce(int capacity) => _capacity = capacity;

    public int Get(int key)
    {
        if (!_map.ContainsKey(key)) return -1;

        // Move to front (most recently used) → O(n)!
        _order.Remove(key);  // O(n) search + remove
        _order.Add(key);

        return _map[key];
    }

    public void Put(int key, int value)
    {
        if (_map.ContainsKey(key))
        {
            _order.Remove(key); // O(n)!
        }
        else if (_order.Count >= _capacity)
        {
            int lru = _order[0];
            _order.RemoveAt(0);
            _map.Remove(lru);
        }

        _order.Add(key);
        _map[key] = value;
    }
}
// Get: O(n), Put: O(n) — too slow!
```

---

## 4. Optimal Approach

### HashMap + Doubly Linked List

```
Structure:
  HashMap: key → Node (direct reference to DLL node)
  DLL: HEAD ↔ Node1 ↔ Node2 ↔ Node3 ↔ TAIL
       ^^^                              ^^^
  Most Recent                    Least Recent

Operations:
  get(key):
    1. HashMap lookup → O(1)
    2. Move node to head of DLL → O(1)
    3. Return value

  put(key, value):
    1. If key exists → update value, move to head → O(1)
    2. If new key:
       a. If at capacity → remove tail node, remove from HashMap → O(1)
       b. Create new node, add to head of DLL → O(1)
       c. Add to HashMap → O(1)
```

---

## 5. C# Implementation

### Full LRU Cache (From Scratch)

```csharp
/// <summary>
/// LRU Cache with O(1) get and put.
/// Uses HashMap + Doubly Linked List.
/// </summary>
public class LRUCache
{
    private class DLinkedNode
    {
        public int Key;
        public int Value;
        public DLinkedNode Prev;
        public DLinkedNode Next;

        public DLinkedNode(int key = 0, int value = 0)
        {
            Key = key;
            Value = value;
        }
    }

    private readonly int _capacity;
    private readonly Dictionary<int, DLinkedNode> _cache;
    private readonly DLinkedNode _head; // Dummy head (most recent side)
    private readonly DLinkedNode _tail; // Dummy tail (least recent side)

    public LRUCache(int capacity)
    {
        _capacity = capacity;
        _cache = new Dictionary<int, DLinkedNode>(capacity);

        // Initialize dummy head and tail
        _head = new DLinkedNode();
        _tail = new DLinkedNode();
        _head.Next = _tail;
        _tail.Prev = _head;
    }

    /// <summary>
    /// Get value by key. Returns -1 if not found.
    /// Time: O(1)
    /// </summary>
    public int Get(int key)
    {
        if (!_cache.TryGetValue(key, out var node))
        {
            return -1;
        }

        // Move to head (most recently used)
        MoveToHead(node);
        return node.Value;
    }

    /// <summary>
    /// Put key-value pair. Evicts LRU if at capacity.
    /// Time: O(1)
    /// </summary>
    public void Put(int key, int value)
    {
        if (_cache.TryGetValue(key, out var existingNode))
        {
            // Update existing
            existingNode.Value = value;
            MoveToHead(existingNode);
        }
        else
        {
            // Evict if at capacity
            if (_cache.Count >= _capacity)
            {
                var lru = _tail.Prev; // Least recently used
                RemoveNode(lru);
                _cache.Remove(lru.Key);
            }

            // Add new node
            var newNode = new DLinkedNode(key, value);
            AddToHead(newNode);
            _cache[key] = newNode;
        }
    }

    // ---- Doubly Linked List Helper Methods ----

    /// <summary>Add node right after head (most recent position).</summary>
    private void AddToHead(DLinkedNode node)
    {
        node.Prev = _head;
        node.Next = _head.Next;
        _head.Next.Prev = node;
        _head.Next = node;
    }

    /// <summary>Remove a node from anywhere in the list.</summary>
    private void RemoveNode(DLinkedNode node)
    {
        node.Prev.Next = node.Next;
        node.Next.Prev = node.Prev;
    }

    /// <summary>Move existing node to head (mark as most recently used).</summary>
    private void MoveToHead(DLinkedNode node)
    {
        RemoveNode(node);
        AddToHead(node);
    }
}
```

### LRU Cache Using `LinkedList<T>` (Simpler C# Version)

```csharp
/// <summary>
/// LRU Cache using C#'s built-in LinkedList.
/// Slightly less control but cleaner code.
/// </summary>
public class LRUCacheSimple
{
    private readonly int _capacity;
    private readonly Dictionary<int, LinkedListNode<(int Key, int Value)>> _cache;
    private readonly LinkedList<(int Key, int Value)> _order;

    public LRUCacheSimple(int capacity)
    {
        _capacity = capacity;
        _cache = new Dictionary<int, LinkedListNode<(int, int)>>(capacity);
        _order = new LinkedList<(int, int)>();
    }

    public int Get(int key)
    {
        if (!_cache.TryGetValue(key, out var node)) return -1;

        // Move to front (most recent)
        _order.Remove(node);           // O(1) with node reference
        _order.AddFirst(node);         // O(1)

        return node.Value.Value;
    }

    public void Put(int key, int value)
    {
        if (_cache.TryGetValue(key, out var existing))
        {
            _order.Remove(existing);
            existing.Value = (key, value);
            _order.AddFirst(existing);
        }
        else
        {
            if (_cache.Count >= _capacity)
            {
                var lru = _order.Last;
                _cache.Remove(lru.Value.Key);
                _order.RemoveLast();
            }

            var node = new LinkedListNode<(int, int)>((key, value));
            _order.AddFirst(node);
            _cache[key] = node;
        }
    }
}
```

### LFU Cache (Advanced Variant)

```csharp
/// <summary>
/// Least Frequently Used cache.
/// Evicts the element with lowest frequency; ties broken by LRU.
/// O(1) get and put.
/// </summary>
public class LFUCache
{
    private class Node
    {
        public int Key, Value, Freq;
        public Node(int key, int value) { Key = key; Value = value; Freq = 1; }
    }

    private readonly int _capacity;
    private int _minFreq;
    private readonly Dictionary<int, Node> _cache;
    private readonly Dictionary<int, LinkedList<Node>> _freqMap;

    public LFUCache(int capacity)
    {
        _capacity = capacity;
        _cache = new Dictionary<int, Node>(capacity);
        _freqMap = new Dictionary<int, LinkedList<Node>>();
    }

    public int Get(int key)
    {
        if (!_cache.TryGetValue(key, out var node)) return -1;
        UpdateFrequency(node);
        return node.Value;
    }

    public void Put(int key, int value)
    {
        if (_capacity == 0) return;

        if (_cache.TryGetValue(key, out var existing))
        {
            existing.Value = value;
            UpdateFrequency(existing);
            return;
        }

        if (_cache.Count >= _capacity)
        {
            // Evict least frequent (LRU among ties)
            var lfuList = _freqMap[_minFreq];
            var lfu = lfuList.Last.Value;
            lfuList.RemoveLast();
            if (lfuList.Count == 0) _freqMap.Remove(_minFreq);
            _cache.Remove(lfu.Key);
        }

        var node = new Node(key, value);
        _cache[key] = node;
        _minFreq = 1;

        if (!_freqMap.ContainsKey(1)) _freqMap[1] = new LinkedList<Node>();
        _freqMap[1].AddFirst(node);
    }

    private void UpdateFrequency(Node node)
    {
        int oldFreq = node.Freq;
        var oldList = _freqMap[oldFreq];

        // Remove from old frequency list
        oldList.Remove(node);
        if (oldList.Count == 0)
        {
            _freqMap.Remove(oldFreq);
            if (_minFreq == oldFreq) _minFreq++;
        }

        // Add to new frequency list
        node.Freq++;
        if (!_freqMap.ContainsKey(node.Freq))
            _freqMap[node.Freq] = new LinkedList<Node>();
        _freqMap[node.Freq].AddFirst(node);
    }
}
```

---

## 6. Step-by-Step Dry Run

### LRU Cache (capacity = 2)

```
Operations: LRUCache(2), put(1,1), put(2,2), get(1), put(3,3), get(2), put(4,4), get(1), get(3), get(4)

put(1,1):
  cache={1:1}, DLL: [1]
  
put(2,2):
  cache={1:1, 2:2}, DLL: [2, 1]
  
get(1) → returns 1:
  Move 1 to head. DLL: [1, 2]
  
put(3,3):
  At capacity! Evict LRU (tail) = 2
  cache={1:1, 3:3}, DLL: [3, 1]
  
get(2) → returns -1:
  Key 2 was evicted ❌
  
put(4,4):
  At capacity! Evict LRU (tail) = 1
  cache={3:3, 4:4}, DLL: [4, 3]
  
get(1) → returns -1:
  Key 1 was evicted ❌
  
get(3) → returns 3:
  Move 3 to head. DLL: [3, 4]
  
get(4) → returns 4:
  Move 4 to head. DLL: [4, 3]
```

### Visual DLL State

```
After put(1,1):    HEAD ↔ (1,1) ↔ TAIL
After put(2,2):    HEAD ↔ (2,2) ↔ (1,1) ↔ TAIL
After get(1):      HEAD ↔ (1,1) ↔ (2,2) ↔ TAIL    ← 1 moved to front
After put(3,3):    HEAD ↔ (3,3) ↔ (1,1) ↔ TAIL    ← 2 evicted
After put(4,4):    HEAD ↔ (4,4) ↔ (3,3) ↔ TAIL    ← 1 evicted
After get(3):      HEAD ↔ (3,3) ↔ (4,4) ↔ TAIL
After get(4):      HEAD ↔ (4,4) ↔ (3,3) ↔ TAIL
```

---

## 7. Variations Asked in Interviews

### Variation 1: LRU Cache with TTL (Time-to-Live)

```csharp
public class LRUCacheWithTTL
{
    private class CacheEntry
    {
        public int Key, Value;
        public DateTime ExpiresAt;
        public CacheEntry Prev, Next;

        public CacheEntry(int key, int value, TimeSpan ttl)
        {
            Key = key;
            Value = value;
            ExpiresAt = DateTime.UtcNow + ttl;
        }

        public bool IsExpired => DateTime.UtcNow > ExpiresAt;
    }

    private readonly int _capacity;
    private readonly TimeSpan _ttl;
    private readonly Dictionary<int, CacheEntry> _cache;
    private readonly CacheEntry _head, _tail;

    public LRUCacheWithTTL(int capacity, TimeSpan ttl)
    {
        _capacity = capacity;
        _ttl = ttl;
        _cache = new Dictionary<int, CacheEntry>();
        _head = new CacheEntry(0, 0, TimeSpan.MaxValue);
        _tail = new CacheEntry(0, 0, TimeSpan.MaxValue);
        _head.Next = _tail;
        _tail.Prev = _head;
    }

    public int Get(int key)
    {
        if (!_cache.TryGetValue(key, out var node)) return -1;

        if (node.IsExpired)
        {
            Remove(node);
            _cache.Remove(key);
            return -1;
        }

        MoveToHead(node);
        return node.Value;
    }

    public void Put(int key, int value)
    {
        if (_cache.TryGetValue(key, out var existing))
        {
            Remove(existing);
            _cache.Remove(key);
        }

        if (_cache.Count >= _capacity)
        {
            var lru = _tail.Prev;
            Remove(lru);
            _cache.Remove(lru.Key);
        }

        var entry = new CacheEntry(key, value, _ttl);
        AddToHead(entry);
        _cache[key] = entry;
    }

    private void AddToHead(CacheEntry node) { /* same as before */ }
    private void Remove(CacheEntry node) { /* same as before */ }
    private void MoveToHead(CacheEntry node) { Remove(node); AddToHead(node); }
}
```

### Variation 2: Thread-Safe LRU Cache

```csharp
public class ConcurrentLRUCache
{
    private readonly int _capacity;
    private readonly Dictionary<int, LinkedListNode<(int Key, int Value)>> _cache;
    private readonly LinkedList<(int Key, int Value)> _order;
    private readonly ReaderWriterLockSlim _lock = new();

    public ConcurrentLRUCache(int capacity)
    {
        _capacity = capacity;
        _cache = new Dictionary<int, LinkedListNode<(int, int)>>(capacity);
        _order = new LinkedList<(int, int)>();
    }

    public int Get(int key)
    {
        _lock.EnterUpgradeableReadLock();
        try
        {
            if (!_cache.TryGetValue(key, out var node)) return -1;

            _lock.EnterWriteLock();
            try
            {
                _order.Remove(node);
                _order.AddFirst(node);
            }
            finally { _lock.ExitWriteLock(); }

            return node.Value.Value;
        }
        finally { _lock.ExitUpgradeableReadLock(); }
    }

    public void Put(int key, int value)
    {
        _lock.EnterWriteLock();
        try
        {
            if (_cache.TryGetValue(key, out var existing))
            {
                _order.Remove(existing);
                existing.Value = (key, value);
                _order.AddFirst(existing);
                return;
            }

            if (_cache.Count >= _capacity)
            {
                var lru = _order.Last;
                _cache.Remove(lru.Value.Key);
                _order.RemoveLast();
            }

            var node = new LinkedListNode<(int, int)>((key, value));
            _order.AddFirst(node);
            _cache[key] = node;
        }
        finally { _lock.ExitWriteLock(); }
    }
}
```

---

## 8. Real Backend Analogy (.NET / DB / API)

### Analogy 1: IMemoryCache with Size Limit

```csharp
// ASP.NET Core IMemoryCache with eviction IS an LRU-like cache
builder.Services.AddMemoryCache(options =>
{
    options.SizeLimit = 1024; // Max entries
});

// Each entry has priority and sliding expiration (LRU behavior)
_cache.Set("key", value, new MemoryCacheEntryOptions
{
    SlidingExpiration = TimeSpan.FromMinutes(10), // LRU-like: reset on access
    Size = 1,
    Priority = CacheItemPriority.Normal
});
```

### Analogy 2: Redis as LRU Cache

```csharp
// Redis supports LRU eviction natively
// maxmemory-policy allkeys-lru

// In .NET with StackExchange.Redis:
var cache = ConnectionMultiplexer.Connect("localhost");
var db = cache.GetDatabase();

db.StringSet("user:123", JsonSerializer.Serialize(user), TimeSpan.FromMinutes(30));
var cached = db.StringGet("user:123");
// Redis automatically evicts least recently used keys when memory is full
```

### Analogy 3: CDN Cache (CloudFront)

```
CDN caching IS LRU at the edge:
1. User requests resource → Cache MISS → fetch from origin, store
2. User requests same resource → Cache HIT → serve from edge
3. Edge cache full → evict LRU resource

CloudFront, Akamai, Cloudflare all use LRU-like eviction
```

### Analogy 4: EF Core Query Cache

```csharp
// EF Core's internal query plan cache uses LRU-like eviction
// When the cache is full, least recently used query plans are evicted
// This is why the first execution of a query is slower!

var products = await _context.Products
    .Where(p => p.Price > 100) // Query plan cached after first execution
    .ToListAsync();
```

---

## 9. Common Mistakes

### Mistake 1: Forgetting to update HashMap when evicting

```csharp
// ❌ Remove from DLL but forget HashMap
RemoveNode(tailNode);
// Missing: _cache.Remove(tailNode.Key);

// ✅ Always remove from BOTH
RemoveNode(tailNode);
_cache.Remove(tailNode.Key);
```

### Mistake 2: Storing key only in HashMap, not in node

```csharp
// ❌ Node doesn't have key → can't remove from HashMap during eviction
class Node { public int Value; }

// ✅ Node stores both key and value
class Node { public int Key; public int Value; }
// When evicting: _cache.Remove(tailNode.Key);
```

### Mistake 3: Not handling "put" with existing key correctly

```csharp
// ❌ Always adding new node without checking if key exists
// Leads to duplicate entries and incorrect capacity tracking

// ✅ Check first, update if exists
if (_cache.TryGetValue(key, out var existing))
{
    existing.Value = value;
    MoveToHead(existing);
    return; // Don't add new node!
}
```

### Mistake 4: Wrong pointer manipulation in DLL

```csharp
// Adding a node requires updating FOUR pointers:
// 1. node.Prev = head
// 2. node.Next = head.Next
// 3. head.Next.Prev = node   ← easy to forget!
// 4. head.Next = node

// ❌ Missing step 3 → broken backward links
// ✅ Always update all four
```

---

## 10. Advanced Version

### LRU Cache with Statistics

```csharp
public class LRUCacheWithStats
{
    private int _hits;
    private int _misses;
    private int _evictions;

    // ... standard LRU implementation ...

    public int Get(int key)
    {
        if (_cache.TryGetValue(key, out var node))
        {
            _hits++;
            MoveToHead(node);
            return node.Value;
        }
        _misses++;
        return -1;
    }

    public double HitRate => _hits + _misses == 0 ? 0 : 
        (double)_hits / (_hits + _misses) * 100;

    public (int Hits, int Misses, int Evictions, double HitRate) GetStats()
    {
        return (_hits, _misses, _evictions, HitRate);
    }
}
```

### Multi-Level Cache (L1 + L2)

```csharp
/// <summary>
/// Two-level cache: fast L1 (small) + slower L2 (larger).
/// L1 miss → check L2 → L2 miss → fetch from source.
/// Evicted from L1 → moved to L2 (not lost).
/// </summary>
public class MultiLevelCache
{
    private readonly LRUCache _l1; // Small, fast
    private readonly LRUCache _l2; // Large, slower

    public MultiLevelCache(int l1Capacity, int l2Capacity)
    {
        _l1 = new LRUCache(l1Capacity);
        _l2 = new LRUCache(l2Capacity);
    }

    public int Get(int key)
    {
        // Check L1 first
        int val = _l1.Get(key);
        if (val != -1) return val;

        // Check L2
        val = _l2.Get(key);
        if (val != -1)
        {
            _l1.Put(key, val); // Promote to L1
            return val;
        }

        return -1; // Cache miss
    }

    public void Put(int key, int value)
    {
        _l1.Put(key, value);
        _l2.Put(key, value); // Write to both levels
    }
}
```

---

## 📋 Summary Cheat Sheet

```
LRU Cache Pattern:
├── Data Structure → HashMap + Doubly Linked List
├── Time → O(1) get, O(1) put
├── Space → O(capacity)
├── Key insight → HashMap for lookup + DLL for ordering
├── Node must store KEY → needed for HashMap cleanup during eviction
├── Dummy head/tail → eliminates edge cases
├── Variants:
│   ├── LFU → HashMap + frequency-indexed linked lists
│   ├── TTL → expiration timestamp per entry
│   └── Thread-safe → ReaderWriterLockSlim or ConcurrentDictionary
├── Interview signal → "cache", "eviction", "limited capacity", "O(1)"
└── Production use → IMemoryCache, Redis, CDN, query plan cache
```

---

**← [Pattern 9: Top K Frequent](./Part-09_Top-K-Frequent.md) | [Pattern Cheat Sheet →](./Part-11_Pattern-Cheat-Sheet.md)**

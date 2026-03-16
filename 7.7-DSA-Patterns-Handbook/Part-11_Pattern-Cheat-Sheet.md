# 🗺️ Pattern Cheat Sheet — Keyword → Pattern → Data Structure

> **Your instant pattern recognition reference.** When you see a keyword in a problem statement, this sheet tells you exactly which pattern and data structure to reach for.

---

## 🔑 Keyword → Pattern Mapping

### HashMap Keywords

| Keyword | Pattern | Data Structure |
|---------|---------|---------------|
| pair | HashMap | `Dictionary<TKey, TValue>` |
| duplicate | HashMap | `HashSet<T>` |
| frequency | HashMap | `Dictionary<T, int>` |
| lookup | HashMap | `Dictionary<TKey, TValue>` |
| visited | HashMap | `HashSet<T>` |
| cache | HashMap | `Dictionary<TKey, TValue>` |
| count occurrences | HashMap | `Dictionary<T, int>` |
| anagram | HashMap | `Dictionary<char, int>` or `int[26]` |
| group by | HashMap | `Dictionary<TKey, List<TValue>>` |
| isomorphic | HashMap | Two `Dictionary<char, char>` |
| prefix sum | HashMap | `Dictionary<int, int>` |
| mapping | HashMap | `Dictionary<TKey, TValue>` |
| complement | HashMap | `Dictionary<int, int>` |

---

### Two Sum Keywords

| Keyword | Pattern | Data Structure |
|---------|---------|---------------|
| two numbers sum to | Two Sum (HashMap) | `Dictionary<int, int>` |
| pair with sum | Two Sum (HashMap) | `Dictionary<int, int>` |
| pair with difference | Two Sum variant | `HashSet<int>` |
| 3 numbers sum to | 3Sum (Sort + Two Pointers) | Sorted Array |
| 4 numbers sum to | 4Sum (Sort + Two Pointers) | Sorted Array |
| sorted + pair | Two Sum II (Two Pointers) | Two Pointers |
| closest pair | Two Sum Closest (Sort + Two Pointers) | Sorted Array |

---

### Binary Search Keywords

| Keyword | Pattern | Data Structure |
|---------|---------|---------------|
| sorted array | Binary Search | Sorted Array |
| find target in sorted | Binary Search (exact match) | Sorted Array |
| first/last position | Binary Search (boundary) | Sorted Array |
| rotated sorted | Binary Search (modified) | Array |
| minimum in rotated | Binary Search | Array |
| search in matrix | Binary Search (2D → 1D) | 2D Array |
| find minimum speed/capacity | Binary Search on Answer | Value Range |
| sqrt / power | Binary Search on Answer | Value Range |
| first bad version | Binary Search (left boundary) | Boolean function |
| peak element | Binary Search | Array |
| koko eating bananas | Binary Search on Answer | Value Range |
| ship packages | Binary Search on Answer | Value Range |

---

### Sliding Window Keywords

| Keyword | Pattern | Data Structure |
|---------|---------|---------------|
| contiguous subarray | Sliding Window | Array + two pointers |
| substring | Sliding Window (variable) | String + HashMap |
| window of size k | Sliding Window (fixed) | Array |
| longest substring | Sliding Window (max) | `Dictionary<char, int>` |
| shortest/minimum substring | Sliding Window (min) | `Dictionary<char, int>` |
| at most k distinct | Sliding Window | `Dictionary<T, int>` |
| consecutive | Sliding Window | Array |
| maximum sum subarray of size k | Sliding Window (fixed) | Array |
| permutation in string | Sliding Window (fixed) | `int[26]` |
| minimum window containing | Sliding Window (variable) | `Dictionary<char, int>` |

---

### Stack / Queue Keywords

| Keyword | Pattern | Data Structure |
|---------|---------|---------------|
| matching parentheses | Stack | `Stack<char>` |
| valid brackets | Stack | `Stack<char>` |
| next greater element | Monotonic Stack (decreasing) | `Stack<int>` |
| next smaller element | Monotonic Stack (increasing) | `Stack<int>` |
| daily temperatures | Monotonic Stack | `Stack<int>` |
| evaluate expression | Stack | `Stack<int>` |
| reverse polish notation | Stack | `Stack<int>` |
| simplify path | Stack | `Stack<string>` |
| decode string | Stack (two stacks) | `Stack<int>` + `Stack<string>` |
| histogram / rectangle | Monotonic Stack | `Stack<int>` |
| trapping rain water | Monotonic Stack | `Stack<int>` |
| BFS / level order | Queue | `Queue<T>` |
| shortest path (unweighted) | BFS + Queue | `Queue<T>` |
| undo / redo | Stack | `Stack<T>` |

---

### Linked List Keywords

| Keyword | Pattern | Data Structure |
|---------|---------|---------------|
| reverse list | Three-pointer (prev/curr/next) | `ListNode` |
| detect cycle | Floyd's (fast/slow) | `ListNode` |
| find middle | Fast/slow pointers | `ListNode` |
| merge two lists | Two pointers | `ListNode` |
| nth from end | Two pointers (gap of n) | `ListNode` + dummy |
| palindrome list | Find middle + reverse + compare | `ListNode` |
| reorder list | Find middle + reverse + merge | `ListNode` |
| add two numbers | Carry + iteration | `ListNode` + dummy |
| intersection | Two pointers (redirect at end) | `ListNode` |
| merge k lists | Divide & conquer or heap | `PriorityQueue<ListNode, int>` |

---

### Tree Traversal Keywords

| Keyword | Pattern | Data Structure |
|---------|---------|---------------|
| maximum depth | DFS (postorder) | Recursion |
| path sum | DFS (preorder) | Recursion + backtracking |
| level order | BFS | `Queue<TreeNode>` |
| right/left side view | BFS (last/first per level) | `Queue<TreeNode>` |
| validate BST | DFS with range (inorder) | Recursion |
| lowest common ancestor | DFS (postorder) | Recursion |
| diameter | DFS (postorder) | Recursion |
| serialize / deserialize | DFS (preorder) | String + Queue |
| invert / mirror tree | DFS | Recursion |
| kth smallest in BST | Inorder DFS | `Stack<TreeNode>` |
| symmetric tree | DFS (both sides) | Recursion |
| construct tree from traversals | Preorder + Inorder map | `Dictionary<int, int>` |

---

### Merge Intervals Keywords

| Keyword | Pattern | Data Structure |
|---------|---------|---------------|
| overlapping intervals | Sort + linear merge | `List<int[]>` |
| merge intervals | Sort by start + merge | `List<int[]>` |
| insert interval | Three-phase linear scan | `List<int[]>` |
| meeting rooms (conflicts) | Sort by start + compare adjacent | Array |
| minimum rooms | Sort + min-heap of end times | `PriorityQueue<int, int>` |
| non-overlapping | Sort by END + greedy | Array |
| interval intersection | Two-pointer merge | Two sorted arrays |
| free time / gaps | Merge all + find gaps | `List<int[]>` |
| sweep line / events | Event sorting | `SortedDictionary<int, int>` |

---

### Top K Frequent Keywords

| Keyword | Pattern | Data Structure |
|---------|---------|---------------|
| top k frequent | Count + Min-Heap K | `Dictionary` + `PriorityQueue` |
| kth largest | Min-Heap of size K | `PriorityQueue<int, int>` |
| kth smallest | Max-Heap of size K | `PriorityQueue<int, int>` |
| k closest points | Max-Heap of size K | `PriorityQueue<int[], int>` |
| sort by frequency | Count + sort/heap | `Dictionary` + sort |
| most common | Count + Max | `Dictionary<T, int>` |
| median from stream | Two heaps (max + min) | Two `PriorityQueue` |
| reorganize string | Count + Max-Heap | `PriorityQueue<char, int>` |

---

### LRU Cache Keywords

| Keyword | Pattern | Data Structure |
|---------|---------|---------------|
| design cache | LRU Cache | `Dictionary` + `LinkedList` |
| limited capacity + eviction | LRU / LFU Cache | HashMap + DLL |
| O(1) get and put | LRU Cache | HashMap + DLL |
| least recently used | LRU Cache | HashMap + DLL |
| least frequently used | LFU Cache | HashMap + Freq Map + DLL |
| eviction policy | Cache Design | HashMap + ordering structure |

---

## 🎯 Pattern → Optimal Data Structure Decision Matrix

| Pattern | Primary Data Structure | Secondary | C# Type |
|---------|----------------------|-----------|---------|
| **HashMap** | Hash Table | — | `Dictionary<K,V>`, `HashSet<T>` |
| **Two Sum** | Hash Table | Two Pointers (if sorted) | `Dictionary<int,int>` |
| **Binary Search** | Sorted Array | — | `int[]` (sorted) |
| **Sliding Window** | Two Pointers | Hash Table (for tracking) | `int left, right` + `Dictionary` |
| **Stack** | Stack | — | `Stack<T>` |
| **Queue** | Queue | — | `Queue<T>`, `PriorityQueue<T,P>` |
| **Linked List** | Linked List | Hash Table (for random ptr) | `ListNode` |
| **Tree Traversal** | Tree | Queue (BFS) / Stack (DFS) | `TreeNode` + `Queue`/`Stack` |
| **Merge Intervals** | Sorted Array | Heap (for rooms) | `int[][]` + `PriorityQueue` |
| **Top K** | Heap | Hash Table (for counting) | `PriorityQueue<T,P>` + `Dictionary` |
| **LRU Cache** | Hash Table + DLL | — | `Dictionary` + `LinkedList` |

---

## ⚡ Complexity Quick Reference

| Pattern | Time | Space |
|---------|------|-------|
| **HashMap** | O(1) per op avg | O(n) |
| **Two Sum** | O(n) | O(n) |
| **Binary Search** | O(log n) | O(1) |
| **Sliding Window** | O(n) | O(1) to O(k) |
| **Stack / Queue** | O(n) total | O(n) |
| **Linked List** | O(n) traverse | O(1) in-place |
| **Tree DFS** | O(n) | O(h) height |
| **Tree BFS** | O(n) | O(w) width |
| **Merge Intervals** | O(n log n) | O(n) |
| **Top K Frequent** | O(n log k) | O(n) |
| **LRU Cache** | O(1) per op | O(capacity) |

---

## 🧠 Problem Type → Pattern Quick Selector

```
"Find pair/complement"          → HashMap / Two Sum
"Find duplicate/exists"         → HashSet
"Count frequency"               → Dictionary<T, int>
"Sorted + find"                 → Binary Search
"Minimize/maximize answer"      → Binary Search on Answer
"Contiguous subarray"           → Sliding Window
"Matching/pairing brackets"     → Stack
"Next greater/smaller"          → Monotonic Stack
"Level by level"                → BFS (Queue)
"Reverse in-place"              → Three pointers (Linked List)
"Find cycle"                    → Fast/Slow pointers
"Tree depth/path"               → DFS (Recursion)
"Overlapping ranges"            → Sort + Merge Intervals
"Top K / Kth largest"           → Heap (PriorityQueue)
"Design cache with eviction"    → HashMap + Doubly Linked List
```

---

## 🏗️ Real-World System → Pattern Mapping

| System Component | DSA Pattern Used |
|-----------------|-----------------|
| **IMemoryCache** | HashMap (LRU eviction) |
| **Database Index (B-Tree)** | Binary Search |
| **Redis** | HashMap + LRU Cache |
| **Message Queue (RabbitMQ)** | Queue (FIFO) |
| **Middleware Pipeline** | Stack (LIFO for response) + Linked List |
| **Rate Limiter** | Sliding Window |
| **API Routing** | Trie (Tree) + HashMap |
| **DI Container** | HashMap |
| **Database JOIN** | HashMap (Hash Join) |
| **Log Search** | Binary Search (timestamp) |
| **Git Bisect** | Binary Search |
| **CDN Caching** | LRU Cache |
| **Auto-Scaling** | Binary Search on Answer |
| **Task Scheduling** | Priority Queue (Heap) |
| **JSON Parsing** | Tree Traversal (DFS) |
| **Org Chart Queries** | Tree (LCA, depth) |

---

**← [Pattern 10: LRU Cache](./Part-10_LRU-Cache.md) | [Back to README →](./README.md)**

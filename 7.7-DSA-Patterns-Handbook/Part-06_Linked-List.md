# Pattern 6: Linked List — Full Deep Dive

> **Master pointer manipulation.** Linked List problems test your ability to think in terms of references, not indices. This is where C# `next` pointers meet real interview pressure.

---

## 1. Problem Intuition

### What is a Linked List?

A Linked List is a linear data structure where elements are **not stored contiguously** in memory. Each element (node) contains data and a **reference (pointer) to the next node**.

```csharp
public class ListNode
{
    public int val;
    public ListNode next;
    public ListNode(int val = 0, ListNode next = null)
    {
        this.val = val;
        this.next = next;
    }
}
```

### Mental Model: Train Cars

- Each car (node) holds a passenger (value)
- Each car is connected to the next car via a coupler (next pointer)
- To find car #5, you must walk from car #1 through 2, 3, 4
- You can't jump directly to car #5 (no random access)

### Array vs Linked List

| Operation | Array | Linked List |
|-----------|-------|-------------|
| Access by index | O(1) | O(n) |
| Insert at head | O(n) | O(1) |
| Insert at tail | O(1)* | O(n) or O(1)** |
| Delete by value | O(n) | O(n) search + O(1) delete |
| Memory | Contiguous | Scattered |

*amortized, **with tail pointer

### The Key Technique: Dummy Node

Most linked list problems become easier with a **dummy node** (sentinel) that points to the head. This eliminates edge cases around modifying the head.

```csharp
// Without dummy: must handle head changes separately
// With dummy:
var dummy = new ListNode(0);
dummy.next = head;
// ... manipulate list ...
return dummy.next; // New head
```

---

## 2. When to Use Linked List Pattern

| Signal | Example |
|--------|---------|
| **"Reverse a list"** | Reverse Linked List |
| **"Find middle"** | Middle of Linked List |
| **"Detect cycle"** | Linked List Cycle |
| **"Merge two lists"** | Merge Two Sorted Lists |
| **"Remove nth from end"** | Two-pass or fast/slow pointers |
| **"In-place manipulation"** | Reorder List |
| **"Intersection point"** | Intersection of Two Lists |

### Core Techniques

```
1. Fast/Slow Pointers (Tortoise and Hare)
   → Detect cycle, find middle, find cycle start

2. Dummy Node
   → Simplify head manipulation

3. Reverse in-place
   → Three pointers: prev, curr, next

4. Merge
   → Two pointers, one on each list
```

---

## 3. Brute Force Approach

### Problem: Reverse a Linked List

```csharp
// Brute force: Copy to array, reverse array, build new list
// Time: O(n), Space: O(n) — extra space is bad
public ListNode ReverseBruteForce(ListNode head)
{
    var values = new List<int>();
    var curr = head;
    while (curr != null)
    {
        values.Add(curr.val);
        curr = curr.next;
    }

    values.Reverse();

    var dummy = new ListNode(0);
    curr = dummy;
    foreach (int val in values)
    {
        curr.next = new ListNode(val);
        curr = curr.next;
    }

    return dummy.next;
}
```

**Why it's bad:** Uses O(n) extra space. The interviewer wants **in-place** reversal with O(1) space.

---

## 4. Optimal Approach

### Reverse: Three-Pointer Technique

```
prev = null, curr = head

At each step:
  1. Save next: next = curr.next
  2. Reverse pointer: curr.next = prev
  3. Advance: prev = curr, curr = next

After loop: prev is the new head
```

### Cycle Detection: Floyd's Algorithm

```
slow moves 1 step, fast moves 2 steps

If cycle exists → they WILL meet
If no cycle → fast reaches null

To find cycle START:
  After meeting, put one pointer back to head
  Move both one step at a time
  They meet at the cycle start
```

---

## 5. C# Implementation

### Reverse Linked List

```csharp
public class Solution
{
    /// <summary>
    /// Reverse a linked list in-place.
    /// Time: O(n), Space: O(1)
    /// </summary>
    public ListNode ReverseList(ListNode head)
    {
        ListNode prev = null;
        ListNode curr = head;

        while (curr != null)
        {
            ListNode next = curr.next; // Save next
            curr.next = prev;          // Reverse pointer
            prev = curr;               // Advance prev
            curr = next;               // Advance curr
        }

        return prev; // New head
    }

    /// <summary>
    /// Recursive version.
    /// Time: O(n), Space: O(n) call stack
    /// </summary>
    public ListNode ReverseListRecursive(ListNode head)
    {
        if (head == null || head.next == null) return head;

        ListNode newHead = ReverseListRecursive(head.next);
        head.next.next = head; // Reverse the pointer
        head.next = null;      // Remove old forward pointer

        return newHead;
    }
}
```

### Detect Cycle (Floyd's Algorithm)

```csharp
public class Solution
{
    /// <summary>
    /// Detect if linked list has a cycle.
    /// Floyd's Tortoise and Hare algorithm.
    /// Time: O(n), Space: O(1)
    /// </summary>
    public bool HasCycle(ListNode head)
    {
        ListNode slow = head, fast = head;

        while (fast != null && fast.next != null)
        {
            slow = slow.next;       // 1 step
            fast = fast.next.next;   // 2 steps

            if (slow == fast) return true; // They met → cycle exists
        }

        return false; // Fast reached end → no cycle
    }

    /// <summary>
    /// Find the NODE where cycle begins.
    /// Time: O(n), Space: O(1)
    /// </summary>
    public ListNode DetectCycle(ListNode head)
    {
        ListNode slow = head, fast = head;

        // Phase 1: Detect cycle
        while (fast != null && fast.next != null)
        {
            slow = slow.next;
            fast = fast.next.next;

            if (slow == fast)
            {
                // Phase 2: Find cycle start
                ListNode entry = head;
                while (entry != slow)
                {
                    entry = entry.next;
                    slow = slow.next;
                }
                return entry; // Cycle start node
            }
        }

        return null; // No cycle
    }
}
```

### Find Middle of Linked List

```csharp
public class Solution
{
    /// <summary>
    /// Find the middle node. If two middles, return the second.
    /// Fast/Slow pointer: when fast reaches end, slow is at middle.
    /// Time: O(n), Space: O(1)
    /// </summary>
    public ListNode MiddleNode(ListNode head)
    {
        ListNode slow = head, fast = head;

        while (fast != null && fast.next != null)
        {
            slow = slow.next;
            fast = fast.next.next;
        }

        return slow;
    }
}
```

### Merge Two Sorted Lists

```csharp
public class Solution
{
    /// <summary>
    /// Merge two sorted linked lists into one sorted list.
    /// Time: O(n + m), Space: O(1)
    /// </summary>
    public ListNode MergeTwoLists(ListNode list1, ListNode list2)
    {
        var dummy = new ListNode(0);
        var current = dummy;

        while (list1 != null && list2 != null)
        {
            if (list1.val <= list2.val)
            {
                current.next = list1;
                list1 = list1.next;
            }
            else
            {
                current.next = list2;
                list2 = list2.next;
            }
            current = current.next;
        }

        // Attach remaining nodes
        current.next = list1 ?? list2;

        return dummy.next;
    }
}
```

### Remove Nth Node From End

```csharp
public class Solution
{
    /// <summary>
    /// Remove the nth node from the end.
    /// Two-pointer technique: advance fast by n steps, then move both.
    /// When fast reaches the end, slow is at the node BEFORE the one to remove.
    /// Time: O(n), Space: O(1)
    /// </summary>
    public ListNode RemoveNthFromEnd(ListNode head, int n)
    {
        var dummy = new ListNode(0, head);
        ListNode fast = dummy, slow = dummy;

        // Advance fast by n + 1 steps
        for (int i = 0; i <= n; i++)
        {
            fast = fast.next;
        }

        // Move both until fast reaches end
        while (fast != null)
        {
            fast = fast.next;
            slow = slow.next;
        }

        // Skip the nth node from end
        slow.next = slow.next.next;

        return dummy.next;
    }
}
```

### Palindrome Linked List

```csharp
public class Solution
{
    /// <summary>
    /// Check if linked list is a palindrome.
    /// 1. Find middle using fast/slow
    /// 2. Reverse second half
    /// 3. Compare both halves
    /// Time: O(n), Space: O(1)
    /// </summary>
    public bool IsPalindrome(ListNode head)
    {
        if (head == null || head.next == null) return true;

        // Step 1: Find middle
        ListNode slow = head, fast = head;
        while (fast.next != null && fast.next.next != null)
        {
            slow = slow.next;
            fast = fast.next.next;
        }

        // Step 2: Reverse second half
        ListNode secondHalf = ReverseList(slow.next);

        // Step 3: Compare
        ListNode firstHalf = head;
        ListNode temp = secondHalf;

        while (temp != null)
        {
            if (firstHalf.val != temp.val) return false;
            firstHalf = firstHalf.next;
            temp = temp.next;
        }

        // Optional: Restore the list
        slow.next = ReverseList(secondHalf);

        return true;
    }

    private ListNode ReverseList(ListNode head)
    {
        ListNode prev = null, curr = head;
        while (curr != null)
        {
            var next = curr.next;
            curr.next = prev;
            prev = curr;
            curr = next;
        }
        return prev;
    }
}
```

### Reorder List

```csharp
public class Solution
{
    /// <summary>
    /// Reorder: L0→L1→...→Ln becomes L0→Ln→L1→Ln-1→...
    /// 1. Find middle, 2. Reverse second half, 3. Merge alternating
    /// Time: O(n), Space: O(1)
    /// </summary>
    public void ReorderList(ListNode head)
    {
        if (head == null || head.next == null) return;

        // Step 1: Find middle
        ListNode slow = head, fast = head;
        while (fast.next != null && fast.next.next != null)
        {
            slow = slow.next;
            fast = fast.next.next;
        }

        // Step 2: Reverse second half
        ListNode secondHalf = Reverse(slow.next);
        slow.next = null; // Cut first half

        // Step 3: Merge alternating
        ListNode first = head, second = secondHalf;
        while (second != null)
        {
            ListNode temp1 = first.next, temp2 = second.next;
            first.next = second;
            second.next = temp1;
            first = temp1;
            second = temp2;
        }
    }

    private ListNode Reverse(ListNode head)
    {
        ListNode prev = null, curr = head;
        while (curr != null)
        {
            var next = curr.next;
            curr.next = prev;
            prev = curr;
            curr = next;
        }
        return prev;
    }
}
```

---

## 6. Step-by-Step Dry Run

### Reverse Linked List
**Input:** 1 → 2 → 3 → 4 → 5

```
Initial: prev=null, curr=1

Step 1: next=2, 1.next=null, prev=1, curr=2
  null ← 1   2 → 3 → 4 → 5

Step 2: next=3, 2.next=1, prev=2, curr=3
  null ← 1 ← 2   3 → 4 → 5

Step 3: next=4, 3.next=2, prev=3, curr=4
  null ← 1 ← 2 ← 3   4 → 5

Step 4: next=5, 4.next=3, prev=4, curr=5
  null ← 1 ← 2 ← 3 ← 4   5

Step 5: next=null, 5.next=4, prev=5, curr=null
  null ← 1 ← 2 ← 3 ← 4 ← 5

Return prev = 5 → 4 → 3 → 2 → 1 ✅
```

### Floyd's Cycle Detection
**Input:** 1 → 2 → 3 → 4 → 5 → 3 (cycle at node 3)

```
Step 1: slow=2, fast=3
Step 2: slow=3, fast=5
Step 3: slow=4, fast=4 → slow == fast → CYCLE DETECTED ✅

Phase 2 (find start):
  entry=1, slow=4
  entry=2, slow=5
  entry=3, slow=3 → entry == slow → cycle starts at node 3 ✅
```

### Remove Nth From End (n=2)
**Input:** 1 → 2 → 3 → 4 → 5

```
dummy → 1 → 2 → 3 → 4 → 5

Advance fast by n+1=3:
  fast = dummy → 1 → 2 → 3 (at node 3)
  slow = dummy

Move both:
  fast=4, slow=1
  fast=5, slow=2
  fast=null, slow=3

slow.next = slow.next.next → skip node 4
Result: 1 → 2 → 3 → 5 ✅
```

---

## 7. Variations Asked in Interviews

### Variation 1: Reverse Linked List II (Reverse sub-section)

```csharp
public class Solution
{
    /// <summary>
    /// Reverse nodes from position left to right (1-indexed).
    /// Time: O(n), Space: O(1)
    /// </summary>
    public ListNode ReverseBetween(ListNode head, int left, int right)
    {
        var dummy = new ListNode(0, head);
        ListNode prev = dummy;

        // Move to node before left position
        for (int i = 0; i < left - 1; i++)
        {
            prev = prev.next;
        }

        ListNode curr = prev.next;

        // Reverse (right - left) times
        for (int i = 0; i < right - left; i++)
        {
            ListNode next = curr.next;
            curr.next = next.next;
            next.next = prev.next;
            prev.next = next;
        }

        return dummy.next;
    }
}
```

### Variation 2: Add Two Numbers (Linked List)

```csharp
public class Solution
{
    /// <summary>
    /// Numbers stored in reverse order. Add them.
    /// 342 + 465 = 807 → (2→4→3) + (5→6→4) = (7→0→8)
    /// </summary>
    public ListNode AddTwoNumbers(ListNode l1, ListNode l2)
    {
        var dummy = new ListNode(0);
        var curr = dummy;
        int carry = 0;

        while (l1 != null || l2 != null || carry > 0)
        {
            int sum = carry;
            if (l1 != null) { sum += l1.val; l1 = l1.next; }
            if (l2 != null) { sum += l2.val; l2 = l2.next; }

            carry = sum / 10;
            curr.next = new ListNode(sum % 10);
            curr = curr.next;
        }

        return dummy.next;
    }
}
```

### Variation 3: Intersection of Two Linked Lists

```csharp
public class Solution
{
    /// <summary>
    /// Find the node where two lists intersect.
    /// Two pointers: when one reaches end, redirect to other list's head.
    /// They meet at intersection (or both reach null).
    /// Time: O(n + m), Space: O(1)
    /// </summary>
    public ListNode GetIntersectionNode(ListNode headA, ListNode headB)
    {
        ListNode a = headA, b = headB;

        while (a != b)
        {
            a = a == null ? headB : a.next;
            b = b == null ? headA : b.next;
        }

        return a; // Intersection node or null
    }
}
```

---

## 8. Real Backend Analogy (.NET / DB / API)

### Analogy 1: Middleware Chain (Linked List)

```csharp
// ASP.NET middleware IS a linked list
// Each middleware has a "next" delegate → pointer to next middleware

app.Use(async (context, next) =>
{
    // This node's logic
    Console.WriteLine("Auth");
    await next(); // Follow "next" pointer
});

app.Use(async (context, next) =>
{
    Console.WriteLine("Logging");
    await next(); // Follow "next" pointer
});

// Middleware 1 → Middleware 2 → ... → Endpoint
// Just like: Node 1 → Node 2 → ... → null
```

### Analogy 2: Request-Response Chain (Reverse)

```csharp
// HTTP request goes through middleware chain (forward traversal)
// HTTP response goes BACK through the chain (reverse traversal)
// This is like reversing a linked list!
```

### Analogy 3: Database Cursor / Iterator

```csharp
// Database cursor IS a linked list traversal
// You can only move forward (next), not jump to position

using var reader = await command.ExecuteReaderAsync();
while (await reader.ReadAsync())  // reader.next != null
{
    var name = reader.GetString(0);  // node.val
    // Can't jump to row 500! Must iterate through
}
```

---

## 9. Common Mistakes

### Mistake 1: Losing reference to nodes

```csharp
// ❌ Lost reference! Can't access node after this
curr.next = newNode;
// Where did the original curr.next go? Lost forever!

// ✅ Save first
ListNode temp = curr.next;
curr.next = newNode;
newNode.next = temp;
```

### Mistake 2: Not using dummy node

```csharp
// ❌ Must handle head separately
if (head.val == target)
{
    head = head.next; // Special case for head
}

// ✅ Dummy eliminates this
var dummy = new ListNode(0, head);
// ... process normally ...
return dummy.next;
```

### Mistake 3: Null pointer dereference

```csharp
// ❌ NullReferenceException when list is shorter than expected
fast = fast.next.next; // If fast.next is null, CRASH!

// ✅ Check both
while (fast != null && fast.next != null)
{
    fast = fast.next.next;
}
```

### Mistake 4: Modifying the list while returning original head

```csharp
// If you reverse the list, the original head is now the TAIL
// return head; → returns last element only!
// return prev; → returns the new head ✅
```

---

## 10. Advanced Version

### Merge K Sorted Lists (Divide and Conquer)

```csharp
public class Solution
{
    /// <summary>
    /// Merge k sorted linked lists using divide and conquer.
    /// Time: O(N log k) where N = total nodes, k = number of lists
    /// Space: O(log k) for recursion
    /// </summary>
    public ListNode MergeKLists(ListNode[] lists)
    {
        if (lists == null || lists.Length == 0) return null;
        return MergeRange(lists, 0, lists.Length - 1);
    }

    private ListNode MergeRange(ListNode[] lists, int left, int right)
    {
        if (left == right) return lists[left];

        int mid = left + (right - left) / 2;
        var leftList = MergeRange(lists, left, mid);
        var rightList = MergeRange(lists, mid + 1, right);

        return MergeTwoLists(leftList, rightList);
    }

    private ListNode MergeTwoLists(ListNode l1, ListNode l2)
    {
        var dummy = new ListNode(0);
        var curr = dummy;

        while (l1 != null && l2 != null)
        {
            if (l1.val <= l2.val) { curr.next = l1; l1 = l1.next; }
            else { curr.next = l2; l2 = l2.next; }
            curr = curr.next;
        }

        curr.next = l1 ?? l2;
        return dummy.next;
    }
}
```

### Copy List with Random Pointer

```csharp
public class Node
{
    public int val;
    public Node next;
    public Node random;
    public Node(int val) { this.val = val; }
}

public class Solution
{
    /// <summary>
    /// Deep copy a list where each node has a random pointer.
    /// Use HashMap to map original → copy.
    /// Time: O(n), Space: O(n)
    /// </summary>
    public Node CopyRandomList(Node head)
    {
        if (head == null) return null;

        var map = new Dictionary<Node, Node>();

        // Pass 1: Create all nodes
        var curr = head;
        while (curr != null)
        {
            map[curr] = new Node(curr.val);
            curr = curr.next;
        }

        // Pass 2: Wire up next and random pointers
        curr = head;
        while (curr != null)
        {
            map[curr].next = curr.next != null ? map[curr.next] : null;
            map[curr].random = curr.random != null ? map[curr.random] : null;
            curr = curr.next;
        }

        return map[head];
    }
}
```

---

## 📋 Summary Cheat Sheet

```
Linked List Pattern:
├── Core techniques:
│   ├── Fast/Slow pointers → cycle detection, find middle
│   ├── Dummy node → simplify head manipulation
│   ├── Reverse in-place → prev/curr/next three-pointer
│   └── Merge → two pointers, one per list
├── Time → O(n) for most operations
├── Space → O(1) for in-place, O(n) for HashMap-based
├── Interview signal → "reverse", "cycle", "middle", "merge", "nth from end"
└── Production use → middleware chains, cursors, request pipelines
```

---

**← [Pattern 5: Stack / Queue](./Part-05_Stack-Queue.md) | [Pattern 7: Tree Traversal →](./Part-07_Tree-Traversal.md)**

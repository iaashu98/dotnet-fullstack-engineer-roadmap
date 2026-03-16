# Pattern 5: Stack / Queue — Full Deep Dive

> **The backbone of parsing, DFS, BFS, and expression evaluation.** Stack = LIFO (undo), Queue = FIFO (process in order).

---

## 1. Problem Intuition

### What is a Stack?

A **Stack** is a Last-In, First-Out (LIFO) data structure. The last element added is the first one removed.

**Mental Model: Stack of plates** — you add plates on top, and remove from the top.

### What is a Queue?

A **Queue** is a First-In, First-Out (FIFO) data structure. The first element added is the first one removed.

**Mental Model: Line at a coffee shop** — first person in line gets served first.

### Why These Matter for Interviews

```
Stack solves: matching/pairing problems (parentheses, tags)
             undo/redo, backtracking, DFS
             expression evaluation, monotonic patterns

Queue solves: BFS, level-order traversal
              task scheduling, sliding window maximum
              producer-consumer patterns
```

### Time Complexity

| Operation | Stack (`Stack<T>`) | Queue (`Queue<T>`) |
|-----------|-------------------|-------------------|
| Push/Enqueue | O(1) | O(1) |
| Pop/Dequeue | O(1) | O(1) |
| Peek | O(1) | O(1) |
| Contains | O(n) | O(n) |

---

## 2. When to Use Stack / Queue

### Use Stack When:

| Signal | Example |
|--------|---------|
| **"Matching pairs"** | Valid Parentheses |
| **"Nearest greater/smaller"** | Next Greater Element |
| **"Undo/redo"** | Browser history |
| **"Evaluate expression"** | Reverse Polish Notation |
| **"DFS traversal"** | Iterative DFS |
| **"Backtracking"** | Path finding |
| **"Monotonic pattern"** | Stock span, temperatures |
| **"Most recent first"** | Call stack, recursion |

### Use Queue When:

| Signal | Example |
|--------|---------|
| **"BFS traversal"** | Level order, shortest path |
| **"Process in order"** | Task scheduler |
| **"Level by level"** | Binary tree level order |
| **"Sliding window"** | Moving average |
| **"Producer-consumer"** | Message queue |

---

## 3. Brute Force Approach

### Problem: Valid Parentheses

```csharp
// Brute force: Keep replacing innermost pairs until empty
// Time: O(n²) or worse
public bool IsValidBruteForce(string s)
{
    while (s.Contains("()") || s.Contains("{}") || s.Contains("[]"))
    {
        s = s.Replace("()", "").Replace("{}", "").Replace("[]", "");
    }
    return s.Length == 0;
}
```

### Problem: Next Greater Element

```csharp
// Brute force: For each element, scan right for the next greater
// Time: O(n²)
public int[] NextGreaterBruteForce(int[] nums)
{
    var result = new int[nums.Length];
    for (int i = 0; i < nums.Length; i++)
    {
        result[i] = -1;
        for (int j = i + 1; j < nums.Length; j++)
        {
            if (nums[j] > nums[i])
            {
                result[i] = nums[j];
                break;
            }
        }
    }
    return result;
}
```

---

## 4. Optimal Approach

### Stack for Matching: Process elements, match with most recent

```
For each character:
  If opening bracket → push to stack
  If closing bracket → pop from stack and check match
At end → stack should be empty
```

### Monotonic Stack for "Next Greater/Smaller"

```
Traverse from right to left (or left to right):
  While stack top is NOT greater than current → pop
  If stack is empty → no greater element → -1
  Else → stack top IS the next greater element
  Push current to stack

Stack always maintains decreasing order → "Monotonic Decreasing Stack"
```

---

## 5. C# Implementation

### Valid Parentheses

```csharp
public class Solution
{
    /// <summary>
    /// Check if brackets are valid: (), {}, [].
    /// Time: O(n), Space: O(n)
    /// </summary>
    public bool IsValid(string s)
    {
        var stack = new Stack<char>();
        var matching = new Dictionary<char, char>
        {
            { ')', '(' },
            { '}', '{' },
            { ']', '[' }
        };

        foreach (char c in s)
        {
            if (matching.ContainsKey(c))
            {
                // Closing bracket: check if matches top of stack
                if (stack.Count == 0 || stack.Pop() != matching[c])
                {
                    return false;
                }
            }
            else
            {
                // Opening bracket: push to stack
                stack.Push(c);
            }
        }

        return stack.Count == 0; // All brackets matched
    }
}
```

### Min Stack

```csharp
/// <summary>
/// Stack that supports push, pop, top, and retrieving minimum element in O(1).
/// Key insight: Store minimum alongside each element.
/// </summary>
public class MinStack
{
    private readonly Stack<(int val, int min)> _stack = new();

    public void Push(int val)
    {
        int currentMin = _stack.Count == 0 ? val : Math.Min(val, _stack.Peek().min);
        _stack.Push((val, currentMin));
    }

    public void Pop() => _stack.Pop();

    public int Top() => _stack.Peek().val;

    public int GetMin() => _stack.Peek().min;
}
```

### Evaluate Reverse Polish Notation

```csharp
public class Solution
{
    /// <summary>
    /// Evaluate expression in Reverse Polish Notation.
    /// ["2","1","+","3","*"] → ((2 + 1) * 3) → 9
    /// Time: O(n), Space: O(n)
    /// </summary>
    public int EvalRPN(string[] tokens)
    {
        var stack = new Stack<int>();
        var operators = new HashSet<string> { "+", "-", "*", "/" };

        foreach (string token in tokens)
        {
            if (operators.Contains(token))
            {
                int b = stack.Pop(); // Second operand (popped first!)
                int a = stack.Pop(); // First operand

                int result = token switch
                {
                    "+" => a + b,
                    "-" => a - b,
                    "*" => a * b,
                    "/" => a / b, // Truncates toward zero in C#
                    _ => throw new ArgumentException($"Unknown operator: {token}")
                };

                stack.Push(result);
            }
            else
            {
                stack.Push(int.Parse(token));
            }
        }

        return stack.Pop();
    }
}
```

### Daily Temperatures (Monotonic Stack)

```csharp
public class Solution
{
    /// <summary>
    /// For each day, find how many days until a warmer temperature.
    /// Use Monotonic Decreasing Stack (stores indices).
    /// Time: O(n), Space: O(n)
    /// </summary>
    public int[] DailyTemperatures(int[] temperatures)
    {
        int n = temperatures.Length;
        var result = new int[n];
        var stack = new Stack<int>(); // Stores indices

        for (int i = 0; i < n; i++)
        {
            // Pop all days that found their warmer day (today)
            while (stack.Count > 0 && temperatures[i] > temperatures[stack.Peek()])
            {
                int prevDay = stack.Pop();
                result[prevDay] = i - prevDay;
            }

            stack.Push(i);
        }

        // Remaining indices in stack have no warmer day → stays 0

        return result;
    }
}
```

### Next Greater Element

```csharp
public class Solution
{
    /// <summary>
    /// Find the next greater element for each element.
    /// Monotonic Decreasing Stack approach.
    /// Time: O(n), Space: O(n)
    /// </summary>
    public int[] NextGreaterElement(int[] nums)
    {
        int n = nums.Length;
        var result = new int[n];
        Array.Fill(result, -1);
        var stack = new Stack<int>(); // Stores indices

        for (int i = 0; i < n; i++)
        {
            while (stack.Count > 0 && nums[i] > nums[stack.Peek()])
            {
                result[stack.Pop()] = nums[i];
            }
            stack.Push(i);
        }

        return result;
    }
}
```

### BFS using Queue (Level Order Traversal)

```csharp
public class TreeNode
{
    public int val;
    public TreeNode left, right;
    public TreeNode(int val) { this.val = val; }
}

public class Solution
{
    /// <summary>
    /// Level order traversal of binary tree.
    /// BFS uses Queue → process level by level.
    /// Time: O(n), Space: O(w) where w = max width
    /// </summary>
    public IList<IList<int>> LevelOrder(TreeNode root)
    {
        var result = new List<IList<int>>();
        if (root == null) return result;

        var queue = new Queue<TreeNode>();
        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            int levelSize = queue.Count;
            var level = new List<int>();

            for (int i = 0; i < levelSize; i++)
            {
                var node = queue.Dequeue();
                level.Add(node.val);

                if (node.left != null) queue.Enqueue(node.left);
                if (node.right != null) queue.Enqueue(node.right);
            }

            result.Add(level);
        }

        return result;
    }
}
```

### Implement Queue using Stacks

```csharp
/// <summary>
/// Implement FIFO queue using two LIFO stacks.
/// Amortized O(1) per operation.
/// </summary>
public class MyQueue
{
    private readonly Stack<int> _pushStack = new(); // For push operations
    private readonly Stack<int> _popStack = new();  // For pop/peek operations

    public void Push(int x) => _pushStack.Push(x);

    public int Pop()
    {
        EnsurePopStack();
        return _popStack.Pop();
    }

    public int Peek()
    {
        EnsurePopStack();
        return _popStack.Peek();
    }

    public bool Empty() => _pushStack.Count == 0 && _popStack.Count == 0;

    private void EnsurePopStack()
    {
        if (_popStack.Count == 0)
        {
            // Transfer all from push to pop (reverses order → FIFO)
            while (_pushStack.Count > 0)
            {
                _popStack.Push(_pushStack.Pop());
            }
        }
    }
}
```

### Implement Stack using Queues

```csharp
/// <summary>
/// Implement LIFO stack using a single FIFO queue.
/// Push: O(n), Pop: O(1)
/// </summary>
public class MyStack
{
    private readonly Queue<int> _queue = new();

    public void Push(int x)
    {
        _queue.Enqueue(x);
        // Rotate queue so newest element is at front
        for (int i = 0; i < _queue.Count - 1; i++)
        {
            _queue.Enqueue(_queue.Dequeue());
        }
    }

    public int Pop() => _queue.Dequeue();

    public int Top() => _queue.Peek();

    public bool Empty() => _queue.Count == 0;
}
```

---

## 6. Step-by-Step Dry Run

### Valid Parentheses
**Input:** s = "{[()]}"

```
i=0: c='{' → opening → push → stack: ['{']
i=1: c='[' → opening → push → stack: ['{', '[']
i=2: c='(' → opening → push → stack: ['{', '[', '(']
i=3: c=')' → closing → pop '(' → matches ')' ✅ → stack: ['{', '[']
i=4: c=']' → closing → pop '[' → matches ']' ✅ → stack: ['{']
i=5: c='}' → closing → pop '{' → matches '}' ✅ → stack: []

Stack empty → return true ✅
```

### Daily Temperatures (Monotonic Stack)
**Input:** temperatures = [73, 74, 75, 71, 69, 72, 76, 73]

```
i=0: temp=73, stack=[] → push 0 → stack=[0]
i=1: temp=74 > 73 → pop 0, result[0]=1-0=1 → push 1 → stack=[1]
i=2: temp=75 > 74 → pop 1, result[1]=2-1=1 → push 2 → stack=[2]
i=3: temp=71 < 75 → push 3 → stack=[2, 3]
i=4: temp=69 < 71 → push 4 → stack=[2, 3, 4]
i=5: temp=72 > 69 → pop 4, result[4]=5-4=1
     temp=72 > 71 → pop 3, result[3]=5-3=2
     temp=72 < 75 → push 5 → stack=[2, 5]
i=6: temp=76 > 72 → pop 5, result[5]=6-5=1
     temp=76 > 75 → pop 2, result[2]=6-2=4
     push 6 → stack=[6]
i=7: temp=73 < 76 → push 7 → stack=[6, 7]

Result: [1, 1, 4, 2, 1, 1, 0, 0] ✅
```

### Level Order Traversal (BFS with Queue)
**Input:** Tree: [3, 9, 20, null, null, 15, 7]

```
        3
       / \
      9   20
         /  \
        15    7

Queue: [3]

Level 0: dequeue 3, enqueue 9, 20 → level = [3]
Queue: [9, 20]

Level 1: dequeue 9 (no children), dequeue 20 (enqueue 15, 7) → level = [9, 20]
Queue: [15, 7]

Level 2: dequeue 15, dequeue 7 → level = [15, 7]
Queue: []

Result: [[3], [9, 20], [15, 7]] ✅
```

---

## 7. Variations Asked in Interviews

### Variation 1: Largest Rectangle in Histogram

```csharp
public class Solution
{
    /// <summary>
    /// Find the largest rectangle in histogram.
    /// Monotonic Increasing Stack approach.
    /// Time: O(n), Space: O(n)
    /// </summary>
    public int LargestRectangleArea(int[] heights)
    {
        var stack = new Stack<int>(); // Stores indices
        int maxArea = 0;

        for (int i = 0; i <= heights.Length; i++)
        {
            int currentHeight = i < heights.Length ? heights[i] : 0;

            while (stack.Count > 0 && currentHeight < heights[stack.Peek()])
            {
                int height = heights[stack.Pop()];
                int width = stack.Count == 0 ? i : i - stack.Peek() - 1;
                maxArea = Math.Max(maxArea, height * width);
            }

            stack.Push(i);
        }

        return maxArea;
    }
}
```

### Variation 2: Trapping Rain Water

```csharp
public class Solution
{
    /// <summary>
    /// Calculate trapped rainwater using stack.
    /// Time: O(n), Space: O(n)
    /// </summary>
    public int Trap(int[] height)
    {
        var stack = new Stack<int>();
        int water = 0;

        for (int i = 0; i < height.Length; i++)
        {
            while (stack.Count > 0 && height[i] > height[stack.Peek()])
            {
                int bottom = stack.Pop();

                if (stack.Count == 0) break;

                int width = i - stack.Peek() - 1;
                int h = Math.Min(height[i], height[stack.Peek()]) - height[bottom];
                water += width * h;
            }

            stack.Push(i);
        }

        return water;
    }
}
```

### Variation 3: Simplify Path (Unix-style)

```csharp
public class Solution
{
    /// <summary>
    /// Simplify Unix file path.
    /// "/a/./b/../../c/" → "/c"
    /// </summary>
    public string SimplifyPath(string path)
    {
        var stack = new Stack<string>();

        foreach (string part in path.Split('/'))
        {
            if (part == ".." && stack.Count > 0)
            {
                stack.Pop(); // Go up one directory
            }
            else if (part != "" && part != "." && part != "..")
            {
                stack.Push(part); // Valid directory name
            }
        }

        return "/" + string.Join("/", stack.Reverse());
    }
}
```

### Variation 4: Decode String

```csharp
public class Solution
{
    /// <summary>
    /// "3[a2[c]]" → "accaccacc"
    /// Use two stacks: one for counts, one for strings.
    /// </summary>
    public string DecodeString(string s)
    {
        var countStack = new Stack<int>();
        var stringStack = new Stack<string>();
        string current = "";
        int num = 0;

        foreach (char c in s)
        {
            if (char.IsDigit(c))
            {
                num = num * 10 + (c - '0');
            }
            else if (c == '[')
            {
                countStack.Push(num);
                stringStack.Push(current);
                current = "";
                num = 0;
            }
            else if (c == ']')
            {
                int repeatCount = countStack.Pop();
                string prev = stringStack.Pop();
                current = prev + string.Concat(Enumerable.Repeat(current, repeatCount));
            }
            else
            {
                current += c;
            }
        }

        return current;
    }
}
```

---

## 8. Real Backend Analogy (.NET / DB / API)

### Analogy 1: ASP.NET Middleware Pipeline (Stack Behavior)

```csharp
// ASP.NET Core middleware executes like a stack:
// Request goes IN through middleware 1 → 2 → 3 → endpoint
// Response comes OUT through middleware 3 → 2 → 1

// Each middleware "pushes" onto the call stack on the way in
// And "pops" on the way out

app.Use(async (context, next) =>
{
    // PUSH: Before next middleware (request phase)
    Console.WriteLine("Auth middleware: checking token");
    
    await next(); // Process rest of pipeline
    
    // POP: After inner middleware returns (response phase)
    Console.WriteLine("Auth middleware: adding headers");
});
```

### Analogy 2: Message Queue (RabbitMQ / SQS)

```csharp
// Message broker IS a Queue pattern
// Messages are processed FIFO (First-In, First-Out)

// Producer (Enqueue)
await _bus.Publish(new OrderCreatedEvent { OrderId = 123 });

// Consumer (Dequeue) — processes in order received
public class OrderCreatedConsumer : IConsumer<OrderCreatedEvent>
{
    public async Task Consume(ConsumeContext<OrderCreatedEvent> context)
    {
        var order = context.Message;
        await ProcessOrder(order); // Process first-in message first
    }
}
```

### Analogy 3: Undo/Redo in Applications (Stack)

```csharp
public class UndoRedoManager<T>
{
    private readonly Stack<T> _undoStack = new();
    private readonly Stack<T> _redoStack = new();

    public void Execute(T action)
    {
        _undoStack.Push(action);
        _redoStack.Clear(); // New action invalidates redo history
    }

    public T Undo()
    {
        var action = _undoStack.Pop();
        _redoStack.Push(action);
        return action;
    }

    public T Redo()
    {
        var action = _redoStack.Pop();
        _undoStack.Push(action);
        return action;
    }
}
```

### Analogy 4: Background Job Queue (Hangfire)

```csharp
// Hangfire job queue IS a Queue (FIFO processing)
BackgroundJob.Enqueue(() => SendEmail("user@example.com"));
BackgroundJob.Enqueue(() => GenerateReport(orderId));
BackgroundJob.Enqueue(() => NotifyAdmins());

// Jobs processed in order → Queue behavior
// If a job fails → retried (re-enqueued) → still FIFO fairness
```

---

## 9. Common Mistakes

### Mistake 1: Peeking/popping empty stack

```csharp
// ❌ CRASH: InvalidOperationException
var stack = new Stack<int>();
stack.Pop(); // Empty!

// ✅ SAFE: Check before operation
if (stack.Count > 0)
{
    stack.Pop();
}

// ✅ OR: TryPop (.NET Core)
if (stack.TryPop(out int value))
{
    // Use value
}
```

### Mistake 2: Wrong monotonic stack direction

```csharp
// Next GREATER element → Monotonic DECREASING stack
// Next SMALLER element → Monotonic INCREASING stack

// For next greater: pop when current > stack top
while (stack.Count > 0 && nums[i] > nums[stack.Peek()]) // Greater

// For next smaller: pop when current < stack top
while (stack.Count > 0 && nums[i] < nums[stack.Peek()]) // Smaller
```

### Mistake 3: Forgetting to handle remaining elements in stack

```csharp
// After processing all elements, stack may not be empty
// Remaining elements have no "next greater" → set to -1
// (or handle as needed by the problem)

// ✅ Initialize result with -1
Array.Fill(result, -1);
// OR process remaining stack elements explicitly
```

### Mistake 4: Using Queue where Stack is needed (and vice versa)

```csharp
// DFS → Stack (or recursion which uses call stack)
// BFS → Queue

// ❌ WRONG: Using Queue for DFS
var queue = new Queue<TreeNode>(); // This gives BFS, not DFS!

// ✅ CORRECT: Use Stack for iterative DFS
var stack = new Stack<TreeNode>();
```

---

## 10. Advanced Version

### Monotonic Stack Template

```csharp
/// <summary>
/// Generic monotonic stack template.
/// Can find next greater, next smaller, previous greater, previous smaller.
/// </summary>
public class MonotonicStack
{
    // Next Greater Element (left to right, decreasing stack)
    public int[] NextGreater(int[] nums)
    {
        int n = nums.Length;
        var result = new int[n];
        Array.Fill(result, -1);
        var stack = new Stack<int>();

        for (int i = 0; i < n; i++)
        {
            while (stack.Count > 0 && nums[i] > nums[stack.Peek()])
                result[stack.Pop()] = nums[i];
            stack.Push(i);
        }
        return result;
    }

    // Previous Greater Element (left to right, decreasing stack)
    public int[] PreviousGreater(int[] nums)
    {
        int n = nums.Length;
        var result = new int[n];
        Array.Fill(result, -1);
        var stack = new Stack<int>();

        for (int i = 0; i < n; i++)
        {
            while (stack.Count > 0 && nums[stack.Peek()] <= nums[i])
                stack.Pop();
            if (stack.Count > 0)
                result[i] = nums[stack.Peek()];
            stack.Push(i);
        }
        return result;
    }

    // Next Smaller Element (left to right, increasing stack)
    public int[] NextSmaller(int[] nums)
    {
        int n = nums.Length;
        var result = new int[n];
        Array.Fill(result, -1);
        var stack = new Stack<int>();

        for (int i = 0; i < n; i++)
        {
            while (stack.Count > 0 && nums[i] < nums[stack.Peek()])
                result[stack.Pop()] = nums[i];
            stack.Push(i);
        }
        return result;
    }

    // Previous Smaller Element (left to right, increasing stack)
    public int[] PreviousSmaller(int[] nums)
    {
        int n = nums.Length;
        var result = new int[n];
        Array.Fill(result, -1);
        var stack = new Stack<int>();

        for (int i = 0; i < n; i++)
        {
            while (stack.Count > 0 && nums[stack.Peek()] >= nums[i])
                stack.Pop();
            if (stack.Count > 0)
                result[i] = nums[stack.Peek()];
            stack.Push(i);
        }
        return result;
    }
}
```

### Priority Queue (Heap) — C# 10+

```csharp
// PriorityQueue<TElement, TPriority> — available in .NET 6+
// Min-heap by default (lowest priority dequeued first)

var pq = new PriorityQueue<string, int>();
pq.Enqueue("Low priority task", 3);
pq.Enqueue("High priority task", 1);
pq.Enqueue("Medium priority task", 2);

pq.Dequeue(); // "High priority task" (priority 1)
pq.Dequeue(); // "Medium priority task" (priority 2)
pq.Dequeue(); // "Low priority task" (priority 3)

// For Max-Heap: negate priorities
pq.Enqueue("item", -priority);
```

---

## 📋 Summary Cheat Sheet

```
Stack / Queue Pattern:
├── Stack (LIFO):
│   ├── When → matching, undo, expression eval, DFS, monotonic
│   ├── C# → Stack<T>, TryPop, TryPeek
│   └── Key insight → most recent element matters
├── Queue (FIFO):
│   ├── When → BFS, scheduling, level-order, producer-consumer
│   ├── C# → Queue<T>, PriorityQueue<T,P>
│   └── Key insight → process in order
├── Monotonic Stack:
│   ├── Next greater → decreasing stack
│   ├── Next smaller → increasing stack
│   └── Each element pushed/popped at most once → O(n)
├── Interview signal → "parentheses", "next greater", "evaluate", "BFS"
└── Production use → middleware pipeline, message queues, undo/redo
```

---

**← [Pattern 4: Sliding Window](./Part-04_Sliding-Window.md) | [Pattern 6: Linked List →](./Part-06_Linked-List.md)**

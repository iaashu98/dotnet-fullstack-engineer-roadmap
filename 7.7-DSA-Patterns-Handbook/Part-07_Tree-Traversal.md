# Pattern 7: Tree Traversal — Full Deep Dive

> **DFS, BFS, recursion — the holy trinity of tree problems.** Master these and 30% of medium/hard interview questions become manageable.

---

## 1. Problem Intuition

### What is a Tree?

A tree is a **hierarchical** data structure with:
- A **root** node (top)
- Each node has zero or more **children**
- No cycles (unlike graphs)

### Binary Tree

Each node has at most **2 children** (left and right).

```csharp
public class TreeNode
{
    public int val;
    public TreeNode left;
    public TreeNode right;
    public TreeNode(int val = 0, TreeNode left = null, TreeNode right = null)
    {
        this.val = val;
        this.left = left;
        this.right = right;
    }
}
```

### Three DFS Traversals

```
        1
       / \
      2    3
     / \
    4    5

Preorder  (Root → Left → Right): 1, 2, 4, 5, 3
Inorder   (Left → Root → Right): 4, 2, 5, 1, 3
Postorder (Left → Right → Root): 4, 5, 2, 3, 1
Level Order (BFS):               [1], [2, 3], [4, 5]
```

### Mental Model

```
Preorder  = "Visit node FIRST, then explore children" → copying/serializing
Inorder   = "Left, then visit, then right" → BST gives sorted order
Postorder = "Explore children first, THEN visit" → delete/cleanup
BFS       = "Process level by level" → shortest path, level information
```

---

## 2. When to Use Tree Traversal

| Signal | Traversal | Example |
|--------|-----------|---------|
| **"Maximum depth"** | DFS (postorder) | Max Depth of Binary Tree |
| **"Path sum"** | DFS (preorder) | Path Sum |
| **"Level by level"** | BFS | Level Order Traversal |
| **"BST operations"** | Inorder DFS | Validate BST, Kth Smallest |
| **"Serialize/deserialize"** | Preorder DFS | Codec |
| **"Lowest common ancestor"** | Postorder DFS | LCA |
| **"Right/left view"** | BFS | Right Side View |
| **"Symmetric/mirror"** | DFS (both sides) | Symmetric Tree |
| **"Diameter/height"** | Postorder DFS | Diameter of Binary Tree |
| **"Flatten tree"** | DFS | Flatten to Linked List |

---

## 3. Brute Force Approach

Most tree problems don't have a "brute force" vs "optimal" split — they're inherently O(n) since you must visit every node. The real difference is:

```
Approach 1: Recursive (easy to write, uses call stack)
Approach 2: Iterative with explicit stack/queue (harder, but O(1) stack space)
Approach 3: Morris Traversal (O(1) space, modifies tree temporarily)
```

---

## 4. Optimal Approach

### DFS Template (Recursive)

```csharp
void Dfs(TreeNode node)
{
    if (node == null) return;

    // PREORDER: process here (before children)
    
    Dfs(node.left);
    
    // INORDER: process here (between children)
    
    Dfs(node.right);
    
    // POSTORDER: process here (after children)
}
```

### BFS Template

```csharp
void Bfs(TreeNode root)
{
    var queue = new Queue<TreeNode>();
    queue.Enqueue(root);

    while (queue.Count > 0)
    {
        int levelSize = queue.Count;
        for (int i = 0; i < levelSize; i++)
        {
            var node = queue.Dequeue();
            // Process node
            if (node.left != null) queue.Enqueue(node.left);
            if (node.right != null) queue.Enqueue(node.right);
        }
    }
}
```

---

## 5. C# Implementation

### All Three DFS Traversals (Recursive)

```csharp
public class Solution
{
    public IList<int> PreorderTraversal(TreeNode root)
    {
        var result = new List<int>();
        void Dfs(TreeNode node)
        {
            if (node == null) return;
            result.Add(node.val);  // Root first
            Dfs(node.left);
            Dfs(node.right);
        }
        Dfs(root);
        return result;
    }

    public IList<int> InorderTraversal(TreeNode root)
    {
        var result = new List<int>();
        void Dfs(TreeNode node)
        {
            if (node == null) return;
            Dfs(node.left);
            result.Add(node.val);  // Root in middle
            Dfs(node.right);
        }
        Dfs(root);
        return result;
    }

    public IList<int> PostorderTraversal(TreeNode root)
    {
        var result = new List<int>();
        void Dfs(TreeNode node)
        {
            if (node == null) return;
            Dfs(node.left);
            Dfs(node.right);
            result.Add(node.val);  // Root last
        }
        Dfs(root);
        return result;
    }
}
```

### Iterative DFS (Using Stack)

```csharp
public class Solution
{
    /// <summary>
    /// Iterative preorder using explicit stack.
    /// </summary>
    public IList<int> PreorderIterative(TreeNode root)
    {
        var result = new List<int>();
        if (root == null) return result;

        var stack = new Stack<TreeNode>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var node = stack.Pop();
            result.Add(node.val);

            // Push right first so left is processed first (LIFO)
            if (node.right != null) stack.Push(node.right);
            if (node.left != null) stack.Push(node.left);
        }

        return result;
    }

    /// <summary>
    /// Iterative inorder using explicit stack.
    /// Go as far left as possible, then process, then go right.
    /// </summary>
    public IList<int> InorderIterative(TreeNode root)
    {
        var result = new List<int>();
        var stack = new Stack<TreeNode>();
        var curr = root;

        while (curr != null || stack.Count > 0)
        {
            // Go all the way left
            while (curr != null)
            {
                stack.Push(curr);
                curr = curr.left;
            }

            curr = stack.Pop();
            result.Add(curr.val); // Process
            curr = curr.right;    // Go right
        }

        return result;
    }
}
```

### Maximum Depth (Classic DFS)

```csharp
public class Solution
{
    /// <summary>
    /// Find the maximum depth of a binary tree.
    /// Time: O(n), Space: O(h) where h = height
    /// </summary>
    public int MaxDepth(TreeNode root)
    {
        if (root == null) return 0;

        int leftDepth = MaxDepth(root.left);
        int rightDepth = MaxDepth(root.right);

        return 1 + Math.Max(leftDepth, rightDepth);
    }
}
```

### Validate Binary Search Tree

```csharp
public class Solution
{
    /// <summary>
    /// Check if tree is a valid BST.
    /// Every node must be within a valid range.
    /// Time: O(n), Space: O(h)
    /// </summary>
    public bool IsValidBST(TreeNode root)
    {
        return Validate(root, long.MinValue, long.MaxValue);
    }

    private bool Validate(TreeNode node, long min, long max)
    {
        if (node == null) return true;

        if (node.val <= min || node.val >= max) return false;

        return Validate(node.left, min, node.val) &&     // Left must be < node
               Validate(node.right, node.val, max);       // Right must be > node
    }
}
```

### Lowest Common Ancestor (LCA)

```csharp
public class Solution
{
    /// <summary>
    /// Find the lowest common ancestor of two nodes p and q.
    /// Postorder traversal: check both subtrees.
    /// Time: O(n), Space: O(h)
    /// </summary>
    public TreeNode LowestCommonAncestor(TreeNode root, TreeNode p, TreeNode q)
    {
        if (root == null || root == p || root == q) return root;

        var left = LowestCommonAncestor(root.left, p, q);
        var right = LowestCommonAncestor(root.right, p, q);

        // If both sides found something → this node is the LCA
        if (left != null && right != null) return root;

        // Otherwise, return whichever side found something
        return left ?? right;
    }
}
```

### Path Sum

```csharp
public class Solution
{
    /// <summary>
    /// Check if there is a root-to-leaf path with given sum.
    /// Preorder DFS: subtract node value as you go down.
    /// </summary>
    public bool HasPathSum(TreeNode root, int targetSum)
    {
        if (root == null) return false;

        // Leaf node: check if remaining sum equals node value
        if (root.left == null && root.right == null)
        {
            return root.val == targetSum;
        }

        int remaining = targetSum - root.val;
        return HasPathSum(root.left, remaining) || 
               HasPathSum(root.right, remaining);
    }

    /// <summary>
    /// Return ALL root-to-leaf paths with given sum.
    /// </summary>
    public IList<IList<int>> PathSum(TreeNode root, int targetSum)
    {
        var result = new List<IList<int>>();
        var path = new List<int>();

        void Dfs(TreeNode node, int remaining)
        {
            if (node == null) return;

            path.Add(node.val);

            if (node.left == null && node.right == null && remaining == node.val)
            {
                result.Add(new List<int>(path)); // Copy current path
            }

            Dfs(node.left, remaining - node.val);
            Dfs(node.right, remaining - node.val);

            path.RemoveAt(path.Count - 1); // Backtrack
        }

        Dfs(root, targetSum);
        return result;
    }
}
```

### Diameter of Binary Tree

```csharp
public class Solution
{
    private int _diameter = 0;

    /// <summary>
    /// Diameter = longest path between any two nodes (in edges).
    /// At each node, diameter through that node = leftHeight + rightHeight.
    /// Time: O(n), Space: O(h)
    /// </summary>
    public int DiameterOfBinaryTree(TreeNode root)
    {
        Height(root);
        return _diameter;
    }

    private int Height(TreeNode node)
    {
        if (node == null) return 0;

        int leftHeight = Height(node.left);
        int rightHeight = Height(node.right);

        // Update diameter: path through this node
        _diameter = Math.Max(_diameter, leftHeight + rightHeight);

        return 1 + Math.Max(leftHeight, rightHeight);
    }
}
```

### Level Order Traversal (BFS)

```csharp
public class Solution
{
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

### Right Side View

```csharp
public class Solution
{
    /// <summary>
    /// Return values visible from right side (last element of each level).
    /// </summary>
    public IList<int> RightSideView(TreeNode root)
    {
        var result = new List<int>();
        if (root == null) return result;

        var queue = new Queue<TreeNode>();
        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            int levelSize = queue.Count;

            for (int i = 0; i < levelSize; i++)
            {
                var node = queue.Dequeue();
                if (i == levelSize - 1) result.Add(node.val); // Last in level

                if (node.left != null) queue.Enqueue(node.left);
                if (node.right != null) queue.Enqueue(node.right);
            }
        }

        return result;
    }
}
```

---

## 6. Step-by-Step Dry Run

### Maximum Depth
**Input Tree:**
```
        3
       / \
      9   20
         /  \
        15    7
```

```
MaxDepth(3)
├── MaxDepth(9)
│   ├── MaxDepth(null) → 0
│   └── MaxDepth(null) → 0
│   → 1 + max(0, 0) = 1
├── MaxDepth(20)
│   ├── MaxDepth(15)
│   │   ├── MaxDepth(null) → 0
│   │   └── MaxDepth(null) → 0
│   │   → 1 + max(0, 0) = 1
│   └── MaxDepth(7)
│       ├── MaxDepth(null) → 0
│       └── MaxDepth(null) → 0
│       → 1 + max(0, 0) = 1
│   → 1 + max(1, 1) = 2
→ 1 + max(1, 2) = 3

Output: 3 ✅
```

### LCA
**Input:** p = 5, q = 1
```
        3
       / \
      5    1
     / \  / \
    6   2 0   8
```

```
LCA(3, 5, 1)
├── LCA(5, 5, 1) → root == p → return 5
├── LCA(1, 5, 1) → root == q → return 1
← left = 5 (not null), right = 1 (not null) → return 3

Output: 3 ✅ (node 3 is the LCA)
```

---

## 7. Variations Asked in Interviews

### Variation 1: Serialize and Deserialize Binary Tree

```csharp
public class Codec
{
    public string Serialize(TreeNode root)
    {
        var sb = new System.Text.StringBuilder();
        void Dfs(TreeNode node)
        {
            if (node == null) { sb.Append("null,"); return; }
            sb.Append(node.val).Append(',');
            Dfs(node.left);
            Dfs(node.right);
        }
        Dfs(root);
        return sb.ToString();
    }

    public TreeNode Deserialize(string data)
    {
        var queue = new Queue<string>(data.Split(','));
        TreeNode Dfs()
        {
            string val = queue.Dequeue();
            if (val == "null") return null;
            var node = new TreeNode(int.Parse(val));
            node.left = Dfs();
            node.right = Dfs();
            return node;
        }
        return Dfs();
    }
}
```

### Variation 2: Invert Binary Tree

```csharp
public TreeNode InvertTree(TreeNode root)
{
    if (root == null) return null;
    (root.left, root.right) = (root.right, root.left);
    InvertTree(root.left);
    InvertTree(root.right);
    return root;
}
```

### Variation 3: Kth Smallest Element in BST

```csharp
public int KthSmallest(TreeNode root, int k)
{
    // Inorder traversal of BST gives sorted order
    var stack = new Stack<TreeNode>();
    var curr = root;

    while (curr != null || stack.Count > 0)
    {
        while (curr != null)
        {
            stack.Push(curr);
            curr = curr.left;
        }
        curr = stack.Pop();
        k--;
        if (k == 0) return curr.val;
        curr = curr.right;
    }

    throw new ArgumentException("k is out of range");
}
```

### Variation 4: Construct Tree from Preorder and Inorder

```csharp
public TreeNode BuildTree(int[] preorder, int[] inorder)
{
    var inorderMap = new Dictionary<int, int>();
    for (int i = 0; i < inorder.Length; i++)
        inorderMap[inorder[i]] = i;

    int preIndex = 0;

    TreeNode Build(int left, int right)
    {
        if (left > right) return null;

        int rootVal = preorder[preIndex++];
        var root = new TreeNode(rootVal);

        root.left = Build(left, inorderMap[rootVal] - 1);
        root.right = Build(inorderMap[rootVal] + 1, right);

        return root;
    }

    return Build(0, inorder.Length - 1);
}
```

---

## 8. Real Backend Analogy (.NET / DB / API)

### Analogy 1: File System (Tree Structure)

```csharp
// File system IS a tree
// Root → directories → subdirectories → files

// DFS = recursively list all files
// BFS = list level by level

public IEnumerable<string> ListAllFiles(string path)
{
    // This IS tree DFS (preorder)
    foreach (var file in Directory.GetFiles(path))
        yield return file;

    foreach (var dir in Directory.GetDirectories(path))
        foreach (var file in ListAllFiles(dir)) // Recursive DFS
            yield return file;
}
```

### Analogy 2: Organization Hierarchy

```csharp
// Company org chart IS a tree
// CEO → VPs → Directors → Managers → Engineers

// "Find common manager" = Lowest Common Ancestor
// "Count all reports" = Subtree size (DFS)
// "Find all people at same level" = BFS level order
```

### Analogy 3: JSON/XML Parsing (Tree Traversal)

```csharp
// JSON is a tree structure
// Parsing JSON = tree traversal

var json = JsonDocument.Parse(data);
void TraverseJson(JsonElement element)
{
    switch (element.ValueKind)
    {
        case JsonValueKind.Object:
            foreach (var prop in element.EnumerateObject())
            {
                TraverseJson(prop.Value); // DFS into children
            }
            break;
        case JsonValueKind.Array:
            foreach (var item in element.EnumerateArray())
            {
                TraverseJson(item); // DFS into children
            }
            break;
        default:
            // Leaf node — process value
            break;
    }
}
```

### Analogy 4: ASP.NET Core Routing (Trie/Tree)

```
URL routing in ASP.NET uses a tree (trie) structure:

/api
├── /products
│   ├── /{id}      → GetProduct
│   └── /search    → SearchProducts
├── /orders
│   ├── /{id}      → GetOrder
│   └── /recent    → GetRecentOrders
└── /users
    └── /{id}      → GetUser

Route matching = tree traversal from root to leaf
```

---

## 9. Common Mistakes

### Mistake 1: Forgetting base case

```csharp
// ❌ StackOverflow: no base case
int MaxDepth(TreeNode root)
{
    return 1 + Math.Max(MaxDepth(root.left), MaxDepth(root.right));
    // Crashes when root is null!
}

// ✅ Always handle null
if (root == null) return 0;
```

### Mistake 2: Modifying result without backtracking

```csharp
// ❌ Path keeps growing, never shrinks
path.Add(node.val);
Dfs(node.left);
Dfs(node.right);
// Missing: path.RemoveAt(path.Count - 1); // Backtrack!
```

### Mistake 3: Confusing depth vs height

```
Depth = distance from ROOT to node (top-down)
Height = distance from node to LEAF (bottom-up)

Max Depth of tree = Height of root
```

### Mistake 4: BST validation with wrong bounds

```csharp
// ❌ WRONG: Only checks immediate parent
bool IsValid(TreeNode node)
{
    if (node.left != null && node.left.val >= node.val) return false;
    if (node.right != null && node.right.val <= node.val) return false;
    return IsValid(node.left) && IsValid(node.right);
}
// Fails for:   5
//             / \
//            1   6
//               / \
//              3   7   ← 3 < 5 but passes above check!

// ✅ CORRECT: Pass valid range
bool Validate(TreeNode node, long min, long max) { ... }
```

---

## 10. Advanced Version

### Morris Traversal (O(1) Space Inorder)

```csharp
/// <summary>
/// Inorder traversal with O(1) space (no stack, no recursion).
/// Temporarily modifies tree structure using threaded binary tree concept.
/// Time: O(n), Space: O(1)
/// </summary>
public IList<int> MorrisInorder(TreeNode root)
{
    var result = new List<int>();
    var curr = root;

    while (curr != null)
    {
        if (curr.left == null)
        {
            result.Add(curr.val);
            curr = curr.right;
        }
        else
        {
            // Find inorder predecessor
            var predecessor = curr.left;
            while (predecessor.right != null && predecessor.right != curr)
            {
                predecessor = predecessor.right;
            }

            if (predecessor.right == null)
            {
                // Create thread
                predecessor.right = curr;
                curr = curr.left;
            }
            else
            {
                // Remove thread (restore tree)
                predecessor.right = null;
                result.Add(curr.val);
                curr = curr.right;
            }
        }
    }

    return result;
}
```

---

## 📋 Summary Cheat Sheet

```
Tree Traversal Pattern:
├── DFS:
│   ├── Preorder  → Root, Left, Right → serialization, copy
│   ├── Inorder   → Left, Root, Right → BST sorted order
│   └── Postorder → Left, Right, Root → delete, diameter, LCA
├── BFS:
│   └── Level Order → level info, right view, shortest path in unweighted
├── Time → O(n) for all traversals
├── Space → O(h) for DFS, O(w) for BFS
├── Key techniques:
│   ├── Recursive DFS → clean, but uses call stack
│   ├── Iterative DFS → explicit stack, O(1) extra
│   └── Morris → O(1) space, modifies tree
├── Interview signal → "depth", "path", "level", "BST", "ancestor", "view"
└── Production use → file systems, JSON parsing, routing, org charts
```

---

**← [Pattern 6: Linked List](./Part-06_Linked-List.md) | [Pattern 8: Merge Intervals →](./Part-08_Merge-Intervals.md)**

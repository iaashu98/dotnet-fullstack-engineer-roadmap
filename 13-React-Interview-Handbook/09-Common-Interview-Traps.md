# React Interview Handbook — Part 9

# 9. Common Interview Traps

> **What interviewers are actually testing:** Can they trip you up with subtle questions? Do you know the difference between what *looks* right and what *is* right? These are the questions that separate a 3 YOE engineer from a tutorial-follower.

---

## 9.1 "What's the Virtual DOM?"

### The Trap
Most candidates say: "It's a lightweight copy of the real DOM that React uses for performance." That's a surface-level answer.

### The Strong Answer

> "The Virtual DOM is a programming concept where React maintains an in-memory representation of the UI as a tree of React elements (plain JavaScript objects). When state changes, React creates a new element tree, diffs it against the previous one (reconciliation), and computes the minimal set of DOM operations needed. The real performance gain isn't from having a 'virtual' copy — it's from **batching** DOM writes and applying them in a single commit. Raw DOM manipulation isn't slow; scattered, uncoordinated DOM reads and writes that trigger layout thrashing are slow. React solves this by computing all changes first, then applying them in one batch."

**The nuance:** The Virtual DOM abstraction also enables React to target non-DOM environments (React Native, React PDF, React Three Fiber for 3D) because components describe *what* to render, and the renderer decides *how*.

---

## 9.2 "Are Keys Required?"

### The Trap
Many candidates think keys are always required. They're not — only in lists (arrays of elements).

### The Strong Answer

> "Keys are required when rendering arrays of elements — they help React identify which items changed, were added, or removed. Without keys, React falls back to index-based diffing, which works fine for static lists but breaks when items are reordered, inserted, or deleted — causing state mismatches and visual bugs. Keys should be stable, unique identifiers from your data (like `id`), not array indices. Outside of arrays, React uses the element's position in the tree for identity."

### The Follow-Up Trap: "What If I Don't Have a Unique ID?"

```jsx
// Option 1: Combine multiple fields
key={`${item.name}-${item.timestamp}`}

// Option 2: Generate IDs when data arrives (not during render)
const processedItems = rawItems.map(item => ({
  ...item,
  id: crypto.randomUUID()
}));

// ❌ NEVER generate IDs during render
items.map(item => <Item key={crypto.randomUUID()} item={item} />)
// This creates new keys every render → React remounts every item every time
```

---

## 9.3 "Do Hooks Replace Class Components?"

### The Trap
The expected answer is "yes" but the nuance is what matters.

### The Strong Answer

> "Functionally, yes — hooks cover almost all class component use cases: state (`useState`), lifecycle (`useEffect`), context (`useContext`), refs (`useRef`), and error handling (`componentDidCatch` — the one exception). There's still no hook for error boundaries, which require `getDerivedStateFromError` and `componentDidCatch`. So you maintain one class component — your `ErrorBoundary` — and everything else is functional. Hooks are also more composable: custom hooks let you extract and share stateful logic, which was hard with HOCs and render props."

---

## 9.4 "What Happens If You Call setState Inside Render?"

### The Trap
Some candidates don't realize this causes an infinite loop.

### The Strong Answer

```jsx
// ❌ This loops infinitely
const Counter = () => {
  const [count, setCount] = useState(0);
  setCount(count + 1); // Triggers re-render → calls setCount again → infinite loop
  return <div>{count}</div>;
};

// React will throw: "Too many re-renders"
```

> "Calling `setState` during render triggers another render, which calls `setState` again — infinite loop. State updates must happen in response to events (click handlers, form submissions) or in `useEffect` (with proper dependencies). The render phase must be pure — no side effects."

**The one exception:** You *can* call `setState` during render if you guard it with a condition that prevents infinite calling:

```jsx
// ✅ Derived state pattern (rare but valid)
const List = ({ items }) => {
  const [prevItems, setPrevItems] = useState(items);
  const [selection, setSelection] = useState(new Set());

  // If items changed, reset selection
  if (items !== prevItems) {
    setPrevItems(items);
    setSelection(new Set());
    // React will restart the render with the new state — no extra commit
  }

  return /* ... */;
};
```

This is the "setState during render" pattern from React docs — it's for synchronizing state with props without `useEffect`. Use it sparingly.

---

## 9.5 "Is `useEffect` Called Before or After Paint?"

### The Trap
Most candidates say "after render" but don't specify "after paint."

### The Strong Answer

> "`useEffect` runs asynchronously **after** the browser paints. The sequence is: React renders → React commits DOM mutations → browser paints → `useEffect` runs. This means users see the updated UI before effects fire. `useLayoutEffect` is the alternative — it runs synchronously after DOM mutations but before paint. Use `useLayoutEffect` when you need to measure DOM elements or prevent visual flicker."

```
setState → render → DOM update → browser paint → useEffect
                              ↑
                    useLayoutEffect runs here (before paint)
```

---

## 9.6 "Are Props Immutable?"

### The Trap
"Yes" is correct but incomplete.

### The Strong Answer

> "Props should be treated as immutable by the receiving component — you should never mutate `props` directly. However, JavaScript doesn't enforce this. If a parent passes an object as a prop, the child could technically mutate that object's properties, which would silently corrupt the parent's state. React won't detect this mutation (no re-render), so the UI becomes inconsistent. This is why you spread objects when updating state: `setUser(prev => ({ ...prev, name: 'new' }))` — it creates a new object so React sees a state change."

```jsx
// ❌ This "works" but is a bug
const Child = ({ user }) => {
  const handleClick = () => {
    user.name = 'Modified'; // Mutates parent's object
    // No re-render anywhere — React doesn't know
  };
};

// ✅ Communicate changes through callbacks
const Child = ({ user, onUpdateName }) => {
  const handleClick = () => {
    onUpdateName('Modified');
  };
};
```

---

## 9.7 "What Are Synthetic Events?"

### The Strong Answer

> "React wraps the browser's native events in `SyntheticEvent` objects. They have the same interface as native events (`stopPropagation`, `preventDefault`, `target`) but are cross-browser compatible. React uses event delegation — instead of attaching handlers to individual DOM nodes, React attaches a single handler to the root. When an event fires, React determines which component handler should run using its own event system."

**Gotcha:** In React 17+, events are attached to the root DOM node (where you call `createRoot`), not to `document`. This matters if you have multiple React apps on the same page or if you're mixing React with non-React code.

```jsx
// Accessing native event (rare but sometimes needed)
const handleClick = (e) => {
  console.log(e.nativeEvent); // The original browser event
};
```

---

## 9.8 "Why Do We Need `key` and Not Just `id`?"

### The Strong Answer

> "`key` is a React concept — it tells React *how to match elements across renders*. `id` is an HTML attribute — it creates a global identifier in the DOM. They serve fundamentally different purposes. You might have an item with `id="user-1"` but use `key={user.id}` for React's reconciliation. Keys don't appear in the DOM as attributes. You can't access `props.key` inside a child component — it's consumed by React itself."

```jsx
// key is not passed as a prop
const Item = ({ key, name }) => {
  console.log(key); // undefined — ❌ key is not a prop
};

// If you need the value, pass it separately
<Item key={item.id} id={item.id} name={item.name} />
```

---

## 9.9 "Can a Custom Hook Return JSX?"

### The Strong Answer

> "Technically yes — a custom hook is just a function, and it can return anything including JSX. But it's an anti-pattern. If a hook returns JSX, it's behaving like a component but without component semantics — React won't track it as a separate instance in the tree, and it can't be independently memoized or error-bounded. If you need to return UI, make it a component. Custom hooks should return data, state, or callbacks — not rendered output."

```jsx
// ❌ Anti-pattern — hook returning JSX
const useUserBadge = (user) => {
  return <span className="badge">{user.role}</span>;
};

// ✅ Correct — component for UI
const UserBadge = ({ user }) => {
  return <span className="badge">{user.role}</span>;
};

// ✅ Correct — hook for data/logic
const useUserRole = (userId) => {
  const [role, setRole] = useState(null);
  useEffect(() => { /* fetch role */ }, [userId]);
  return role;
};
```

---

## 9.10 Frontend System Design Follow-Ups (Basic Level)

At the 3 YOE level, interviewers may ask you to outline a frontend architecture. They're not expecting a distributed systems answer — they want to see you think about component structure, data flow, and user experience.

### "Design a Search Page"

```
Component Tree:
SearchPage
├── SearchBar (debounced input)
├── FilterPanel (category, price range, rating)
├── SortDropdown
├── ResultsGrid
│   └── ResultCard (x N)
├── Pagination
└── LoadingOverlay

State Management:
- Local: search query, selected filters, sort option, current page
- API: search results, total count, loading, error
- URL sync: query, filters, page → reflected in URL params
  (so users can share/bookmark search results)

Data Flow:
1. User types in SearchBar → debounce 300ms → update query state
2. Query/filter/sort changes → trigger API call
3. URL params sync via useEffect + useSearchParams
4. Results cached per query (or use React Query)

Key Decisions:
- Debounce search input (300ms prevents API spam)
- Skeleton loading per result card (not full page spinner)
- Optimistic filter application (update UI immediately, fetch in background)
- URL-driven state for shareability
```

### "Design an Admin Dashboard"

```
Component Tree:
AdminLayout
├── TopNav (user menu, notifications)
├── Sidebar (navigation, collapsible)
└── MainContent
    └── <Route-based content>
        ├── DashboardPage
        │   ├── MetricCard (x 4)
        │   ├── RevenueChart
        │   └── RecentActivityTable
        ├── UsersPage
        │   ├── UserFilters
        │   ├── UserTable (virtualized if >500 rows)
        │   └── UserDetailModal
        └── SettingsPage

State Architecture:
- Auth (Context): current user, permissions
- Theme (Context): dark/light
- Users, Orders (Redux or React Query): shared business data
- UI state (local): modal open, sidebar collapsed, selected tab

Performance:
- Route-level code splitting (lazy load each page)
- Virtualized tables for large datasets
- Memoized chart components (expensive renders)
```

---

## Follow-Up Interview Questions

1. **"What is the difference between `React.createElement` and JSX?"**
   JSX is syntactic sugar that compiles to `React.createElement()` calls via Babel/SWC. They produce the same output — plain JavaScript objects (React elements). JSX is more readable; `createElement` is what actually runs.

2. **"Why does React need a root element (or Fragment)?"**
   A component must return a single React element. In JavaScript, a function can only return one value. `<>...</>` (Fragment) lets you return multiple elements without adding an extra DOM node.

---

*Previous: [← Part 8 — Debugging & Real-World Problems](./08-Debugging-and-Real-World-Problems.md)* | *Next: [Part 10 — Rapid Fire Questions →](./10-Rapid-Fire-Questions.md)*

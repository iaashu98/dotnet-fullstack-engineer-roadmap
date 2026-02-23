# React Interview Handbook — Part 2

# 2. Rendering & Reconciliation

> **What interviewers are actually testing:** Do you understand *when* and *why* React re-renders? Can you predict re-render behavior in a non-trivial component tree? Do you know what reconciliation does without going full computer-science deep dive?

---

## 2.1 What Triggers a Re-Render

There are exactly three things that cause a component to re-render:

1. **Its own state changes** (`useState` setter, `useReducer` dispatch)
2. **Its parent re-renders** (the default — all children re-render when parent renders)
3. **Its subscribed context value changes** (`useContext`)

Nothing else. Not props changing. A component re-renders because its **parent** re-rendered, and the parent passed it new (or even the same) props. The prop change didn't trigger the re-render — the parent's re-render did.

```jsx
const Parent = () => {
  const [count, setCount] = useState(0);

  return (
    <div>
      <button onClick={() => setCount(c => c + 1)}>Increment</button>
      <ExpensiveChild /> {/* Re-renders every time Parent re-renders */}
      <AnotherChild data="static" /> {/* Also re-renders, even though props are identical */}
    </div>
  );
};

const ExpensiveChild = () => {
  console.log('ExpensiveChild rendered');
  return <div>I'm expensive</div>;
};

const AnotherChild = ({ data }) => {
  console.log('AnotherChild rendered');
  return <div>{data}</div>;
};
```

**Every click on "Increment" renders Parent, ExpensiveChild, AND AnotherChild** — even though neither child's props changed.

**Common 3-year mistake:** Believing that "React only re-renders when props change." This is wrong. React re-renders the entire subtree by default. `React.memo` is what enables the "skip if props haven't changed" optimization.

```jsx
// Now ExpensiveChild only re-renders if its props change
const ExpensiveChild = React.memo(() => {
  console.log('ExpensiveChild rendered');
  return <div>I'm expensive</div>;
});
```

---

## 2.2 Re-Render vs. Re-Mount

This is a subtle but important distinction:

| Action | What Happens |
|---|---|
| **Re-render** | React calls your component function again. State is preserved. DOM nodes are reused. |
| **Re-mount** | React destroys the instance (including state). Cleanup effects run. React creates a new instance from scratch. |

**Re-mount happens when:**
- The component type changes at a position (e.g., `<div>` → `<span>`, or `<LoginForm>` → `<SignupForm>`)
- The `key` prop changes

```jsx
// This causes a RE-MOUNT every toggle (different component types)
{isAdmin ? <AdminDashboard /> : <UserDashboard />}

// This causes a RE-RENDER (same component type, different props)
{isAdmin ? <Dashboard role="admin" /> : <Dashboard role="user" />}

// This causes a RE-MOUNT (key changes)
<Dashboard key={isAdmin ? 'admin' : 'user'} role={isAdmin ? 'admin' : 'user'} />
```

**Performance insight:** Re-mounts are expensive — the entire subtree is destroyed and recreated. If two components share the same structure, use the same component with different props instead of switching between two separate components.

---

## 2.3 Reconciliation — The Interviewer-Ready Explanation

Reconciliation is React's algorithm for determining the minimum number of DOM operations needed to update the UI after a state change.

**The two key heuristics:**

1. **Different type → tear down entire subtree.** If a `<div>` becomes a `<section>`, React destroys the entire `<div>` subtree (including children and their state) and rebuilds from scratch.

2. **Same type → update props in place.** If both old and new are `<div className="old">` → `<div className="new">`, React only updates the `className` attribute on the existing DOM node.

**For lists — the `key` heuristic:**

Without keys, React compares children by index. This breaks when items are reordered, inserted, or deleted.

```jsx
// ❌ Without proper keys — inserting at the beginning breaks everything
// Before: [Item A, Item B, Item C]
// After:  [Item D, Item A, Item B, Item C]
// React compares by index:
//   Index 0: "Item A" → "Item D" → updates text
//   Index 1: "Item B" → "Item A" → updates text
//   Index 2: "Item C" → "Item B" → updates text
//   Index 3: (new) → "Item C" → creates new node
// Result: 4 DOM operations instead of 1 insertion

// ✅ With stable keys — React matches by key
// React sees: Key "D" is new → insert one node
// Result: 1 DOM operation
```

**The production consequence of bad keys:**

```jsx
// ❌ Using index as key when list can reorder
const TodoList = ({ todos }) => {
  return todos.map((todo, index) => (
    <TodoItem key={index} todo={todo} />
  ));
};

// What goes wrong: If TodoItem has internal state (like an input being edited),
// and you delete todo at index 0, React thinks index 0 is now the old index 1,
// and the internal state (the text being typed) stays on the wrong item.
```

**When index-as-key is actually fine:**
- The list is static (never reordered, filtered, or mutated)
- Items have no internal state
- Items are never added/removed from the middle

**Strong interview answer for "Explain reconciliation":**

> "React's reconciliation is a heuristic O(n) diffing algorithm. It compares the old and new element trees level-by-level. When element types differ, it tears down the old subtree entirely. When they're the same, it updates props in place and recurses into children. For lists, it uses `key` props to match children across renders — without keys, it falls back to index-based comparison, which breaks with reordering or mutations. The output of reconciliation is a minimal set of DOM operations that get applied in the commit phase."

---

## 2.4 The Fiber Architecture (High-Level, Interview-Ready)

You don't need to know Fiber internals for a 3 YOE interview, but you should know what it enables:

**Before Fiber (React 15 and earlier):**
- Reconciliation was synchronous and couldn't be interrupted
- A large tree update would block the main thread → janky UI

**After Fiber (React 16+):**
- Each component instance gets a "fiber" — a JavaScript object that represents a unit of work
- Reconciliation can be **paused, resumed, and prioritized**
- High-priority updates (user input) can interrupt low-priority updates (background data fetch)

**What Fiber enables in React 18+:**
- `startTransition` — mark updates as low-priority so they don't block user input
- `useDeferredValue` — defer expensive re-renders of a value
- Concurrent rendering — React can prepare multiple versions of the UI simultaneously

```jsx
// startTransition example: search input that filters a large list
const SearchPage = ({ items }) => {
  const [query, setQuery] = useState('');
  const [filteredItems, setFilteredItems] = useState(items);

  const handleChange = (e) => {
    const value = e.target.value;
    setQuery(value); // High priority — keep the input responsive

    startTransition(() => {
      // Low priority — filtering 10,000 items can be interrupted
      setFilteredItems(
        items.filter(item =>
          item.name.toLowerCase().includes(value.toLowerCase())
        )
      );
    });
  };

  return (
    <div>
      <input value={query} onChange={handleChange} />
      <ItemList items={filteredItems} />
    </div>
  );
};
```

**Interview tip:** You don't need to explain the fiber linked-list structure. Just know that Fiber made rendering interruptible, and that's the foundation for concurrent features in React 18.

---

## 2.5 Batching — What Changed in React 18

### React 17 and earlier:
- Batching only happened inside **React event handlers**
- Updates inside `setTimeout`, `Promise.then`, or native event listeners were NOT batched

```jsx
// React 17: Two separate re-renders
setTimeout(() => {
  setCount(c => c + 1);  // Render 1
  setFlag(f => !f);       // Render 2
}, 1000);
```

### React 18 (Automatic Batching):
- **All** updates are batched, regardless of where they originate
- `setTimeout`, Promises, native event handlers — all batched

```jsx
// React 18: One single re-render
setTimeout(() => {
  setCount(c => c + 1);
  setFlag(f => !f);
  // Both updates applied in ONE render
}, 1000);
```

**If you need to opt out of batching** (rare):

```jsx
import { flushSync } from 'react-dom';

const handleClick = () => {
  flushSync(() => {
    setCount(c => c + 1);
  });
  // DOM is updated here
  flushSync(() => {
    setFlag(f => !f);
  });
  // DOM is updated again here
};
```

**Performance insight:** Automatic batching is one of the most impactful React 18 features. If you're migrating from React 17 to 18, you get free performance improvements — fewer renders, fewer DOM mutations.

---

## 2.6 Bail Out of Re-Renders — How React Optimizes Internally

Even without `React.memo`, React has a built-in optimization: if a `setState` call produces the exact same value (by `Object.is` comparison), React will bail out early and skip the re-render of that component's children.

```jsx
const App = () => {
  const [count, setCount] = useState(0);

  const handleClick = () => {
    setCount(0); // Same value — React bails out
  };

  console.log('App rendered');
  // On first click: App renders (React still calls the function to verify)
  // On second click with same value: React skips entirely

  return <button onClick={handleClick}>Click</button>;
};
```

**Gotcha:** This only works for primitive values. For objects and arrays, you must ensure referential stability:

```jsx
// ❌ This ALWAYS re-renders because a new object is created every time
setUser({ name: 'Ashutosh' }); // New object reference every call

// ✅ This only works if you avoid creating a new object when data hasn't changed
setUser(prev => {
  if (prev.name === 'Ashutosh') return prev; // Same reference → bail out
  return { name: 'Ashutosh' };
});
```

---

## 2.7 Conditional Rendering Pitfalls

```jsx
// ❌ Classic bug: renders "0" instead of nothing
const Notifications = ({ count }) => {
  return (
    <div>
      {count && <Badge count={count} />}  {/* When count is 0, renders "0" */}
    </div>
  );
};

// ✅ Fix: explicit boolean check
const Notifications = ({ count }) => {
  return (
    <div>
      {count > 0 && <Badge count={count} />}
    </div>
  );
};

// ✅ Also good: ternary
const Notifications = ({ count }) => {
  return (
    <div>
      {count ? <Badge count={count} /> : null}
    </div>
  );
};
```

**Why this happens:** JavaScript's `&&` operator returns the first falsy value. `0 && <Badge />` returns `0`, which React renders as the text "0". `false && <Badge />` returns `false`, which React ignores.

**Other falsy values that might bite you:** `""` (empty string) also renders as empty text. `null`, `undefined`, `false` are all safely ignored by React.

---

## 2.8 Children and Composition Patterns

One powerful pattern that avoids unnecessary re-renders:

```jsx
// ❌ Slow: ExpensiveTree re-renders on every Parent state change
const Parent = () => {
  const [count, setCount] = useState(0);
  return (
    <div>
      <button onClick={() => setCount(c => c + 1)}>{count}</button>
      <ExpensiveTree />
    </div>
  );
};

// ✅ Pattern 1: Lift state into a wrapper, pass children
const App = () => {
  return (
    <CounterWrapper>
      <ExpensiveTree />
    </CounterWrapper>
  );
};

const CounterWrapper = ({ children }) => {
  const [count, setCount] = useState(0);
  return (
    <div>
      <button onClick={() => setCount(c => c + 1)}>{count}</button>
      {children} {/* children don't re-render — same reference from App */}
    </div>
  );
};
```

**Why this works:** `children` is a prop. When `CounterWrapper` re-renders due to `count` changing, its `children` prop is still the same React element object created by `App`. Since `App` didn't re-render, the children elements are referentially stable, and React skips re-rendering them.

This is called the **"children as props" pattern** or **"composition pattern"** — a zero-cost alternative to `React.memo` in many cases.

```jsx
// ✅ Pattern 2: Slot pattern for complex layouts
const Layout = ({ sidebar, content, header }) => {
  const [collapsed, setCollapsed] = useState(false);
  return (
    <div className={`layout ${collapsed ? 'collapsed' : ''}`}>
      <div className="header">{header}</div>
      <div className="sidebar">{sidebar}</div>
      <div className="content">{content}</div>
    </div>
  );
};

// Usage — none of these re-render when Layout's internal state changes
<Layout
  header={<Navbar />}
  sidebar={<Sidebar />}
  content={<Dashboard />}
/>
```

---

## Follow-Up Interview Questions

1. **"If I have a list of 1000 items and I add one item at the top, what does React do?"**
   Without keys, React diffs by index — it thinks every item changed (index shifted). With stable keys, React identifies the new item and inserts a single DOM node. This is O(n) either way in the diffing phase, but the DOM mutation count drops from n to 1 with proper keys.

2. **"What's automatic batching and why does it matter?"**
   In React 18, multiple state updates — regardless of whether they happen in event handlers, timeouts, or promises — are grouped into a single render. This dramatically reduces unnecessary renders, especially in async flows where React 17 would trigger separate renders for each `setState` call.

3. **"How would you prevent an expensive child component from re-rendering when its parent state changes?"**
   Three approaches: (1) `React.memo` on the child — skips re-render if props haven't changed. (2) Composition pattern — pass the expensive component as `children` so its element reference remains stable. (3) Move the state down — isolate the frequently changing state into a small wrapper component, keeping the expensive component outside the re-render boundary.

---

*Previous: [← Part 1 — React Mental Model](./01-React-Mental-Model.md)* | *Next: [Part 3 — Hooks in Production →](./03-Hooks-in-Production.md)*

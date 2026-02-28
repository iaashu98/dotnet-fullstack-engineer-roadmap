# Part 2 — Hooks & State Management

> **Rapid Fire React Interview Handbook — Fullstack Engineer (3-4 YOE)**

---

## Question 15: useState Deep Behavior

### 🔹 What
`useState` declares a state variable that persists across re-renders. It returns a tuple: `[currentValue, setterFunction]`.

```jsx
const [count, setCount] = useState(0);
```

Critical mental model: **state is a snapshot**. When you call `setCount(1)`, React schedules a re-render. During that re-render, `count` will be `1`. But in the CURRENT render closure, `count` is still `0`.

### 🔹 Why
Function components run top-to-bottom on every render. Without `useState`, local variables would be re-initialized to their initial values every render. `useState` gives you a "memory slot" that React maintains across renders.

### 🔹 When
Use `useState` for any data that:
1. Changes over time.
2. Affects the rendered output.
3. Can't be derived from other state or props.

Don't use `useState` for data that doesn't affect rendering (use `useRef` instead).

### 🔹 How
React stores state in the Fiber node's `memoizedState` linked list. The first `useState` call hooks into slot 0, the second into slot 1, etc. This is why **hooks must be called in the same order every render** — React identifies hooks by position, not name.

When you call `setState`:
1. React compares old and new values using `Object.is()`.
2. If same → no re-render (bail out).
3. If different → mark component as needing re-render.
4. React batches all state updates in the current event handler.
5. After the event handler completes, React processes the batch (one re-render).

### 🔹 Example

```jsx
function Counter() {
  const [count, setCount] = useState(0);

  const handleClick = () => {
    setCount(count + 1); // Uses current snapshot value (0)
    setCount(count + 1); // Still uses snapshot (0) → sets to 1, not 2!
    setCount(count + 1); // Still 0 → sets to 1
    // Result: count becomes 1, not 3
  };

  // FIX: Use functional update
  const handleClickCorrect = () => {
    setCount(c => c + 1); // c is the latest pending value
    setCount(c => c + 1); // c is now previous + 1
    setCount(c => c + 1); // c is now previous + 2
    // Result: count becomes 3 ✅
  };

  return <button onClick={handleClickCorrect}>{count}</button>;
}

// Lazy initialization — expensive initial value
const [data, setData] = useState(() => {
  return parseExpensiveJsonPayload(rawData);
  // The function runs ONCE on mount, not on every render
  // Without the function: parseExpensiveJsonPayload runs EVERY render
});
```

### 🔹 Common Interview Traps

1. **"setState updates immediately"** — No. It schedules an update. The state reflects the new value on the NEXT render.
2. **"Calling setState three times increments by 3"** — Not with direct values. `setCount(count + 1)` three times = increment by 1 (uses the same snapshot). Use functional updates: `setCount(c => c + 1)`.
3. **"Initializer function runs every render"** — Only if you call it: `useState(expensiveFn())`. Pass the function reference instead: `useState(expensiveFn)`.
4. **"Setting state to the same value triggers re-render"** — No. React uses `Object.is` comparison. Same value = bail out (but the first render after it may still run — then bail out).
5. **"useState for objects merges like setState in classes"** — No. `useState` REPLACES the entire value. For objects, spread manually: `setState(prev => ({ ...prev, name: 'new' }))`.

---

## Question 16: Batching in React 18

### 🔹 What
**Batching** means React groups multiple state updates into a single re-render. In React 18, batching is **automatic everywhere** — event handlers, promises, timeouts, native event listeners.

Before React 18, batching only worked inside React event handlers. In `setTimeout` or `fetch().then()`, each `setState` triggered a separate re-render.

### 🔹 Why
Without batching, three `setState` calls = three re-renders = three times the work. Batching reduces renders to one.

### 🔹 When
React 18 batches by default. You almost never need to think about it. If you need to force a synchronous update (very rare), use `flushSync`:

```jsx
import { flushSync } from 'react-dom';

flushSync(() => {
  setCount(1); // This re-renders immediately
});
// DOM is already updated here
```

### 🔹 How

```jsx
// React 17 — batching only in event handlers
function handleClick() {
  setA(1);  // Batched ✅
  setB(2);  // Batched ✅
  // ONE re-render
}

setTimeout(() => {
  setA(1);  // NOT batched ❌ — re-render 1
  setB(2);  // NOT batched ❌ — re-render 2
}, 0);

// React 18 — automatic batching everywhere
setTimeout(() => {
  setA(1);  // Batched ✅
  setB(2);  // Batched ✅
  // ONE re-render 🎉
}, 0);

fetch('/api').then(() => {
  setA(1);  // Batched ✅
  setB(2);  // Batched ✅
  // ONE re-render 🎉
});
```

### 🔹 Common Interview Traps

1. **"React 18 always batches"** — Yes, except inside `flushSync`.
2. **"I need to wait for state to update"** — You don't. Use `useEffect` to react to state changes. React guarantees the next render has the updated state.
3. **"Batching can cause stale closures"** — Not directly. Stale closures happen due to the closure capturing a specific render's values, not batching.

---

## Question 17: useEffect Deep Internals

### 🔹 What
`useEffect` lets you run **side effects** after React has committed changes to the DOM. Side effects include: data fetching, subscriptions, timers, DOM measurements, and anything that interacts with the outside world.

```jsx
useEffect(() => {
  // Effect: runs after render is committed to DOM
  const sub = api.subscribe(channelId);

  return () => {
    // Cleanup: runs before the next effect execution, and on unmount
    sub.unsubscribe();
  };
}, [channelId]); // Dependency array: effect re-runs when channelId changes
```

### 🔹 Why
Function components are pure — they should only compute JSX from props and state. Any interaction with the outside world (API calls, DOM manipulation, event listeners) must happen AFTER rendering, in effects.

### 🔹 When
**Use useEffect for:**
- Data fetching on mount or when params change.
- Setting up subscriptions (WebSocket, event listeners).
- Syncing with external systems (analytics, browser APIs).

**Don't use useEffect for:**
- Derived state computation (compute during render instead).
- Transforming data from props (useMemo).
- Event handlers (handle in the handler function, not effects).

### 🔹 How
**Execution order:**
1. React calls your component function (render).
2. React commits changes to the DOM.
3. **Browser paints.**
4. React runs `useEffect` callbacks (asynchronous, after paint).

**Dependency array:**
- `[]` → runs once after mount, cleanup on unmount.
- `[a, b]` → runs after mount AND whenever `a` or `b` change (compared with `Object.is`).
- No array → runs after every render (almost never what you want).

**Cleanup:**
- Before every effect re-execution (deps changed).
- On component unmount.
- Cleanup of render N runs before effect of render N+1.

### 🔹 Example

```jsx
// Data fetching with proper cleanup
function useUser(userId) {
  const [user, setUser] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setError(null);

    fetch(`/api/users/${userId}`, { signal: controller.signal })
      .then(res => {
        if (!res.ok) throw new Error(`HTTP ${res.status}`);
        return res.json();
      })
      .then(data => { setUser(data); setLoading(false); })
      .catch(err => {
        if (err.name !== 'AbortError') {
          setError(err.message);
          setLoading(false);
        }
      });

    return () => controller.abort(); // Cleanup: cancel in-flight request
  }, [userId]);

  return { user, loading, error };
}
```

### 🔹 Common Interview Traps

1. **"useEffect runs before the browser paints"** — No. It runs AFTER paint. Use `useLayoutEffect` for before-paint logic.
2. **"Missing dependency won't cause issues"** — It causes stale closures. The effect uses the value from the render when it was created, not the current value.
3. **"useEffect with no dependency array = componentDidMount"** — No. No dependency array = runs after EVERY render. Empty array `[]` ≈ componentDidMount.
4. **"Cleanup runs on unmount only"** — Wrong. Cleanup runs before every re-execution AND on unmount. It's how React "cleans up the previous effect before starting the new one."
5. **"You can use async directly in useEffect"** — You can't: `useEffect(async () => ...)` returns a Promise, but React expects a cleanup function (or nothing). Wrap in a named async function inside.

---

## Question 18: Dependency Array Traps

### 🔹 What
The dependency array tells React when to re-run the effect. React compares each dependency with its previous value using `Object.is`. If any dependency changed → re-run the effect.

The biggest source of bugs is getting dependencies wrong:
- **Missing dependency** → stale closure (uses old values).
- **Unnecessary dependency** → effect runs too often.
- **Object/array dependency** → infinite loop (new reference every render).

### 🔹 Why
Dependencies form a contract: "this effect depends on these values." If a value used inside the effect isn't in the dependency array, the effect won't re-run when it changes — reading a stale value.

### 🔹 When
**Always include every reactive value used inside the effect.** The `eslint-plugin-react-hooks` (exhaustive-deps rule) enforces this. Trust it.

### 🔹 How

```jsx
// ❌ Missing dependency — stale closure
useEffect(() => {
  const interval = setInterval(() => {
    setCount(count + 1); // 'count' is captured from the closure
    // Always reads the initial count (0) — stale!
  }, 1000);
  return () => clearInterval(interval);
}, []); // 'count' is missing from deps

// ✅ Fix with functional update — no dependency on count
useEffect(() => {
  const interval = setInterval(() => {
    setCount(c => c + 1); // Functional update — doesn't depend on 'count'
  }, 1000);
  return () => clearInterval(interval);
}, []); // ✅ No missing deps

// ❌ Object dependency — infinite loop
useEffect(() => {
  fetchData(options);
}, [options]); // If options = { page: 1 } is created inline, it's a new object every render!

// ✅ Fix — memoize or destructure
const { page, sort } = options;
useEffect(() => {
  fetchData({ page, sort });
}, [page, sort]); // Primitives — stable comparison
```

### 🔹 Common Interview Traps

1. **"I'll just put `// eslint-disable-next-line`"** — Never. If the lint rule complains, your effect has a bug or needs restructuring.
2. **"Functions in deps cause infinite loops"** — Unless the function is stable (`useCallback`), it's a new reference every render.
3. **"Objects/arrays as deps"** — React uses `Object.is` (reference equality). `{ a: 1 } !== { a: 1 }`. Destructure to primitives, or `useMemo` the object.

---

## Question 19: Stale Closures

### 🔹 What
A **stale closure** occurs when a function captures a variable from a previous render and continues using that old value, even though the component has re-rendered with a new value.

```jsx
function Counter() {
  const [count, setCount] = useState(0);

  useEffect(() => {
    const id = setInterval(() => {
      console.log(count); // Always logs 0! Stale closure!
      // This closure captured 'count' from the render when the effect was created
    }, 1000);
    return () => clearInterval(id);
  }, []); // Empty deps = effect created once, closure frozen at count=0
}
```

### 🔹 Why
In JavaScript, functions capture the environment where they were created (closure). Each render creates a new closure with that render's values. An effect with `[]` deps is created once, closing over the INITIAL values — they never update.

### 🔹 When
Stale closures bite you with:
- `setInterval` / `setTimeout` inside `useEffect` with `[]` deps.
- Event handlers stored as refs.
- Callbacks passed to child components that don't update.

### 🔹 How — Fixes

```jsx
// Fix 1: Functional update (for state updates)
setCount(c => c + 1); // 'c' is always current

// Fix 2: Add dependency (may cause re-subscriptions)
useEffect(() => {
  const id = setInterval(() => console.log(count), 1000);
  return () => clearInterval(id);
}, [count]); // Re-creates interval on every count change

// Fix 3: useRef to hold latest value
const countRef = useRef(count);
countRef.current = count; // Update ref on every render

useEffect(() => {
  const id = setInterval(() => {
    console.log(countRef.current); // Always reads latest value
  }, 1000);
  return () => clearInterval(id);
}, []);
```

### 🔹 Common Interview Traps

1. **"Just add count to deps"** — Works but creates/destroys the interval on every count change. For intervals, functional updates or refs are better.
2. **"useRef solves all stale closures"** — It works but is a workaround. Prefer functional updates or proper dependency management.
3. **"This only happens with useEffect"** — No. Any callback that captures a closure value can go stale: `setTimeout` in event handlers, debounced functions, etc.

---

## Question 20: useRef vs useState

### 🔹 What

| Feature | `useState` | `useRef` |
|---------|-----------|---------|
| Triggers re-render | ✅ Yes | ❌ No |
| Persists across renders | ✅ Yes | ✅ Yes |
| Access | `value` directly | `.current` property |
| Use case | Data that affects UI | Data that doesn't affect UI, DOM refs |

`useRef` is a "box" that holds a mutable `.current` property. Changing it does NOT trigger a re-render.

### 🔹 Why
Not everything that changes needs to re-render the UI. Timer IDs, previous values, DOM references, in-flight request flags — these are "silent" data that should persist but not cause renders.

### 🔹 When
**useState for:** Anything displayed to the user or affecting the render output.
**useRef for:** DOM references, timer IDs, previous values, mutable flags, values needed in callbacks but not in render.

### 🔹 Example

```jsx
function StopWatch() {
  const [elapsed, setElapsed] = useState(0);
  const [running, setRunning] = useState(false);
  const intervalRef = useRef(null); // Timer ID — doesn't need to trigger re-render

  const start = () => {
    setRunning(true);
    intervalRef.current = setInterval(() => {
      setElapsed(e => e + 100);
    }, 100);
  };

  const stop = () => {
    setRunning(false);
    clearInterval(intervalRef.current); // Access the mutable ref
  };

  return (
    <div>
      <span>{(elapsed / 1000).toFixed(1)}s</span>
      <button onClick={running ? stop : start}>
        {running ? 'Stop' : 'Start'}
      </button>
    </div>
  );
}

// Tracking previous value
function usePrevious(value) {
  const ref = useRef();
  useEffect(() => { ref.current = value; }); // Updates after render
  return ref.current; // Returns the PREVIOUS value during render
}
```

### 🔹 Common Interview Traps

1. **"useRef triggers a re-render"** — No. Changing `.current` is silent. If you need UI to update, use `useState`.
2. **"useRef is only for DOM elements"** — No. It's for any mutable value that needs to persist across renders without causing re-renders.
3. **"Reading ref.current during render is safe"** — It works but it's an escape hatch. Refs are mutable — React can't track changes. Avoid reading refs in render logic for predictability.

---

## Question 21: useMemo vs useCallback

### 🔹 What
Both are **memoization hooks** — they cache values between renders.

- **`useMemo(fn, deps)`** — Caches the **return value** of `fn`. Re-computes only when deps change.
- **`useCallback(fn, deps)`** — Caches the **function itself** (`fn`). Returns the same function reference when deps haven't changed.

`useCallback(fn, deps)` is equivalent to `useMemo(() => fn, deps)`.

### 🔹 Why
On every render, function components create new functions, objects, and computed values. Most of the time this is fine. Memoization matters when:
1. A child component is wrapped in `React.memo` — new function props = re-render despite no real change.
2. An expensive computation runs on every render — `useMemo` skips re-computation.
3. A function is a `useEffect` dependency — new reference = effect re-runs.

### 🔹 When
**Don't memoize everything.** Memoization has costs (memory for cached values, comparison overhead). Only memoize when:
- You've measured a performance problem.
- A value is an expensive computation.
- A reference needs to be stable for `React.memo` or `useEffect` deps.

**Premature memoization is a common mistake** — it adds complexity without measurable benefit for most components.

### 🔹 Example

```jsx
function ProductList({ products, onSelect }) {
  // useMemo — expensive filtering + sorting
  const processed = useMemo(() => {
    return products
      .filter(p => p.inStock)
      .sort((a, b) => a.price - b.price);
  }, [products]); // Only recompute when products array changes

  // useCallback — stable reference for memoized child
  const handleSelect = useCallback((productId) => {
    onSelect(productId);
    logAnalytics('product_selected', productId);
  }, [onSelect]);

  return processed.map(product => (
    <ProductCard
      key={product.id}
      product={product}
      onSelect={handleSelect} // Stable reference — ProductCard won't re-render unnecessarily
    />
  ));
}

const ProductCard = React.memo(({ product, onSelect }) => {
  // Only re-renders when product or onSelect REFERENCE changes
  return (
    <div onClick={() => onSelect(product.id)}>
      {product.name} - ${product.price}
    </div>
  );
});
```

### 🔹 Common Interview Traps

1. **"useMemo guarantees the value won't recompute"** — No. React can discard memoized values under memory pressure. It's a performance optimization, not a semantic guarantee.
2. **"useCallback prevents re-renders"** — Not by itself. It only helps when combined with `React.memo` on the child. Without `React.memo`, the child re-renders anyway.
3. **"Memoize everything for performance"** — Anti-pattern. The overhead of memoization (storing previous values, comparing deps) can exceed the cost of recomputation for cheap operations.
4. **"useCallback with inline objects"** — `useCallback(() => fn({ page }), [page])` — the callback is stable, but if it creates new objects/arrays on invocation, that's fine (it's invocation-time allocation, not render-time).

---

## Question 22: When Memoization Is Harmful

### 🔹 What
Memoization costs:
1. **Memory** — React stores the previous value/function.
2. **Computation** — React must compare all dependencies on every render.
3. **Complexity** — Code is harder to read and maintain.

For cheap operations, the cost of memoization exceeds the cost of re-computing.

### 🔹 Example

```jsx
// ❌ Pointless memoization
const greeting = useMemo(() => `Hello, ${name}!`, [name]);
// String interpolation is nearly free. useMemo overhead > computation cost.

// ❌ useCallback without React.memo child
const handleClick = useCallback(() => onClick(id), [onClick, id]);
<NormalChildComponent onClick={handleClick} />
// NormalChildComponent is NOT wrapped in React.memo → re-renders anyway
// useCallback does nothing useful here

// ✅ Worthwhile memoization
const sortedData = useMemo(() => {
  return data.slice().sort((a, b) => complexSort(a, b));
}, [data]);
// Sorting 10K items is expensive — worth memoizing
```

### 🔹 Common Interview Traps

1. **"Best practice: wrap every handler in useCallback"** — No. Only when the callback is a dep of `useEffect`/`useMemo` or is passed to a `React.memo` child.
2. **"useMemo prevents components from rendering"** — No. `useMemo` caches values, not components. `React.memo` prevents component re-renders.

---

## Question 23: React.memo

### 🔹 What
`React.memo` is a **higher-order component** that prevents a component from re-rendering if its props haven't changed (shallow comparison by default).

```jsx
const ExpensiveList = React.memo(function ExpensiveList({ items, onSelect }) {
  // This only re-renders when items or onSelect REFERENCES change
  return items.map(item => <Item key={item.id} item={item} onSelect={onSelect} />);
});
```

### 🔹 Why
By default, when a parent re-renders, ALL children re-render — even if their props haven't changed. For expensive children (large lists, heavy computations), this is wasteful. `React.memo` short-circuits the re-render if props are the same.

### 🔹 When
**Use React.memo on:**
- Components that render large lists or complex UIs.
- Components that re-render frequently due to parent state changes.
- Components where you've measured unnecessary re-renders.

**Don't use on:** Components that almost always receive new props, simple/cheap components, or components that need to re-render on every parent update.

### 🔹 How
`React.memo` wraps your component and performs a **shallow comparison** of old and new props before calling the render function. Shallow comparison checks:
- Primitives: same value?
- Objects/arrays/functions: same reference?

If all props have the same reference → skip re-render. If any prop is new → re-render.

### 🔹 Example

```jsx
// Parent re-renders on every keystroke — child shouldn't
function Dashboard() {
  const [searchQuery, setSearchQuery] = useState('');
  const [orders, setOrders] = useState([]);

  return (
    <div>
      <input value={searchQuery} onChange={e => setSearchQuery(e.target.value)} />
      {/* Without React.memo, OrderTable re-renders on every keystroke 
          even though orders haven't changed */}
      <OrderTable orders={orders} />
    </div>
  );
}

const OrderTable = React.memo(function OrderTable({ orders }) {
  console.log('OrderTable rendered'); // Only logs when orders reference changes
  return (
    <table>
      {orders.map(o => <tr key={o.id}><td>{o.id}</td><td>{o.total}</td></tr>)}
    </table>
  );
});

// Custom comparison function
const UserCard = React.memo(
  function UserCard({ user }) { /* render */ },
  (prevProps, nextProps) => prevProps.user.id === nextProps.user.id
  // Only re-render when user.id changes, ignore other user fields
);
```

### 🔹 Common Interview Traps

1. **"React.memo makes all components faster"** — No. The shallow comparison has its own cost. For simple components, the comparison costs more than the re-render.
2. **"React.memo compares deeply"** — No. Shallow comparison only. `{ name: 'A' } !== { name: 'A' }`. Ensure stable references with `useMemo`/`useCallback`.
3. **"React.memo prevents internal re-renders"** — It only prevents re-renders caused by parent updates. If the component calls `setState` internally, it still re-renders.
4. **"Why not memo everything?"** — Memory overhead for storing previous props, comparison overhead, and false sense of safety. Most components don't benefit.

---

## Question 24: useContext Internals

### 🔹 What
`useContext` reads and subscribes to a React Context. When the context value changes, EVERY component that calls `useContext(MyContext)` re-renders.

```jsx
const ThemeContext = createContext('light');

function App() {
  const [theme, setTheme] = useState('light');
  return (
    <ThemeContext.Provider value={theme}>
      <Header />
      <Main />
      <Footer />
    </ThemeContext.Provider>
  );
}

function Header() {
  const theme = useContext(ThemeContext); // Subscribes — re-renders when theme changes
  return <header className={theme}>...</header>;
}
```

### 🔹 Why
Context solves **prop drilling** — passing props through many levels of components that don't use them:

```jsx
// Without context: prop drilling through 5 levels
<App theme={theme}>
  <Layout theme={theme}>
    <Sidebar theme={theme}>
      <Menu theme={theme}>
        <MenuItem theme={theme} />   // 😩 Every level passes theme
```

### 🔹 When
**Use Context for:** Truly global data: theme, locale, auth user, feature flags.

**Don't use Context for:** Frequently changing data (every consumer re-renders on every change). Use state management (Zustand, Jotai) for fine-grained subscriptions.

### 🔹 How
When the `Provider`'s `value` changes (reference comparison with `Object.is`), React walks the tree and finds ALL components calling `useContext(ThatContext)`, marking them for re-render. **`React.memo` does NOT protect against context changes** — context bypasses memo.

### 🔹 Example

```jsx
// Performance trap — object value creates new reference every render
function App() {
  const [user, setUser] = useState(null);
  const [theme, setTheme] = useState('dark');

  // ❌ BAD — new object on every render = all consumers re-render
  return (
    <AppContext.Provider value={{ user, theme, setUser, setTheme }}>
      <Main />
    </AppContext.Provider>
  );
}

// ✅ FIX — memoize the value
function App() {
  const [user, setUser] = useState(null);
  const [theme, setTheme] = useState('dark');

  const value = useMemo(
    () => ({ user, theme, setUser, setTheme }),
    [user, theme]
  );

  return (
    <AppContext.Provider value={value}>
      <Main />
    </AppContext.Provider>
  );
}

// ✅ BETTER — split contexts by update frequency
const UserContext = createContext(null);
const ThemeContext = createContext('light');

function App() {
  const [user, setUser] = useState(null);
  const [theme, setTheme] = useState('dark');

  return (
    <UserContext.Provider value={user}>
      <ThemeContext.Provider value={theme}>
        <Main />
      </ThemeContext.Provider>
    </UserContext.Provider>
  );
}
// Now changing theme doesn't re-render user consumers and vice versa
```

### 🔹 Common Interview Traps

1. **"React.memo prevents context re-renders"** — No. Context bypasses `React.memo`. Only splitting contexts or using external state managers gives you surgical re-renders.
2. **"Context is state management"** — No. Context is a DELIVERY mechanism (dependency injection). It doesn't manage state — `useState`/`useReducer` inside the provider does.
3. **"useContext is slow"** — The hook itself is fast. The problem is that ALL consumers re-render when the value changes, even if they only use part of the value.

---

## Question 25: Custom Hooks Design Patterns

### 🔹 What
Custom hooks are functions that start with `use` and compose built-in hooks to encapsulate reusable logic. They're not components — they return data/functions, not JSX.

### 🔹 Why
Code reuse. Before hooks, you had HOCs and render props for logic reuse — both added wrapper elements and complexity. Custom hooks extract logic without adding components to the tree.

### 🔹 When
Extract a custom hook when:
- Two+ components share the same stateful logic.
- A component has complex logic that muddies the render.
- You want to test stateful logic independently.

### 🔹 Example

```jsx
// Hook: useDebounce — reusable debouncing logic
function useDebounce(value, delay = 300) {
  const [debounced, setDebounced] = useState(value);

  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), delay);
    return () => clearTimeout(timer);
  }, [value, delay]);

  return debounced;
}

// Hook: useLocalStorage — persist state to localStorage
function useLocalStorage(key, initialValue) {
  const [stored, setStored] = useState(() => {
    try {
      const item = localStorage.getItem(key);
      return item ? JSON.parse(item) : initialValue;
    } catch { return initialValue; }
  });

  useEffect(() => {
    localStorage.setItem(key, JSON.stringify(stored));
  }, [key, stored]);

  return [stored, setStored];
}

// Hook: useOnClickOutside — close dropdowns/modals
function useOnClickOutside(ref, handler) {
  useEffect(() => {
    const listener = (e) => {
      if (!ref.current || ref.current.contains(e.target)) return;
      handler(e);
    };
    document.addEventListener('mousedown', listener);
    return () => document.removeEventListener('mousedown', listener);
  }, [ref, handler]);
}

// Usage in component
function SearchBar() {
  const [query, setQuery] = useState('');
  const debouncedQuery = useDebounce(query, 500);

  useEffect(() => {
    if (debouncedQuery) searchApi(debouncedQuery);
  }, [debouncedQuery]);

  return <input value={query} onChange={e => setQuery(e.target.value)} />;
}
```

### 🔹 Common Interview Traps

1. **"Custom hooks share state between components"** — No. Each component using `useDebounce` gets its own independent state. Custom hooks share LOGIC, not state.
2. **"Hooks must return JSX"** — No. Hooks return data/functions. Components return JSX.
3. **"Can I call hooks conditionally?"** — No. Hooks must be called in the same order every render (Rules of Hooks). This applies to custom hooks too.

---

## Question 26: State Colocation vs Global State

### 🔹 What
**State colocation** — Keep state as close to where it's used as possible. If only `<SearchBar>` uses the search query, put the state in `<SearchBar>`, not the root.

**Global state** — State accessible everywhere: auth user, theme, feature flags, shopping cart.

### 🔹 Why
Global state creates implicit dependencies. Every component that accesses global state is coupled to it. Changes to the global shape affect everyone. Colocated state is isolated, testable, and doesn't cause unnecessary re-renders.

### 🔹 When

| State Type | Location | Tool |
|-----------|----------|------|
| Form input value | Component | `useState` |
| Expanded/collapsed | Component | `useState` |
| List of fetched items | Parent of consumers | `useState` + lifting |
| Auth token | Global | Context / Zustand |
| Theme | Global | Context |
| Shopping cart | Global | Zustand / Redux |
| Server data | Dedicated | React Query / SWR |

### 🔹 How — The state placement decision tree:
1. **Used by one component?** → Local `useState`.
2. **Used by siblings?** → Lift to parent.
3. **Used across many unrelated components?** → Context or state manager.
4. **Comes from an API?** → React Query / SWR (server state ≠ client state).

### 🔹 Common Interview Traps

1. **"Put everything in Redux"** — Over-engineering. Redux is for complex cross-cutting state. Most state is local or server-derived.
2. **"Server data is state"** — It's a CACHE of the server's data. Use React Query/SWR to handle caching, refetching, and staleness. Don't manually manage server data in `useState`.
3. **"Context replaces Redux"** — Context + `useReducer` can, but for frequently updating state with many consumers, a dedicated state manager (Zustand) is more performant.

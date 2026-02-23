# React Interview Handbook — Part 6

# 6. Performance & Optimization

> **What interviewers are actually testing:** Do you know how to identify real performance problems vs. premature optimization? Can you use React's built-in tools? Do you understand the cost of over-memoizing?

---

## 6.1 The Performance Mindset

**Rule #1:** Don't optimize until you've measured. Most React apps are fast enough without any optimization. The 3 YOE mistake is wrapping everything in `React.memo` and `useMemo` "just in case."

**When to actually optimize:**
- Users report jank or lag (perceivable delay)
- React DevTools Profiler shows components taking >16ms to render (blocking 60fps)
- You have a list with 1000+ items re-rendering on every keystroke
- Your app drops frames during animations

**When NOT to optimize:**
- A component renders in 0.5ms but re-renders frequently (still fast)
- You "think" it might be slow (measure first)
- The component renders 10 items with simple JSX

---

## 6.2 React.memo — When It Works, When It Doesn't

`React.memo` is a higher-order component that skips re-rendering if props haven't changed (shallow comparison by default).

```jsx
// ✅ Good use: Expensive list item that doesn't need to re-render often
const ExpensiveRow = React.memo(({ user, onDelete }) => {
  // Expensive computation or heavy JSX
  const formattedData = heavyFormatting(user);
  return (
    <tr>
      <td>{formattedData.name}</td>
      <td>{formattedData.email}</td>
      <td><button onClick={() => onDelete(user.id)}>Delete</button></td>
    </tr>
  );
});
```

**But `React.memo` is broken by unstable props:**

```jsx
const UserTable = ({ users }) => {
  return (
    <table>
      {users.map(user => (
        <ExpensiveRow
          key={user.id}
          user={user}
          // ❌ New function reference on every render → memo is useless
          onDelete={(id) => handleDelete(id)}
        />
      ))}
    </table>
  );
};
```

**Fix: Stabilize the callback with `useCallback`:**

```jsx
const UserTable = ({ users }) => {
  const handleDelete = useCallback((id) => {
    setUsers(prev => prev.filter(u => u.id !== id));
  }, []);

  return (
    <table>
      {users.map(user => (
        <ExpensiveRow
          key={user.id}
          user={user}
          onDelete={handleDelete} // ✅ Stable reference
        />
      ))}
    </table>
  );
};
```

### Custom Comparison Function

```jsx
// When shallow comparison isn't enough
const UserCard = React.memo(
  ({ user, config }) => {
    return (
      <div>
        <h3>{user.name}</h3>
        <p>{user.role}</p>
      </div>
    );
  },
  (prevProps, nextProps) => {
    // Return true if props are equal (skip re-render)
    // Return false if props are different (re-render)
    return prevProps.user.id === nextProps.user.id
      && prevProps.user.name === nextProps.user.name
      && prevProps.config.theme === nextProps.config.theme;
  }
);
```

**Caution:** Custom comparators are a maintenance risk. If you add a new prop and forget to add it to the comparator, you get stale rendering bugs that are extremely hard to debug.

---

## 6.3 Virtualization — Rendering Large Lists

When you have 1000+ items, don't render them all. Render only what's visible in the viewport.

```jsx
// Using react-window (lightweight virtualization library)
import { FixedSizeList } from 'react-window';

const VirtualizedUserList = ({ users }) => {
  const Row = ({ index, style }) => (
    <div style={style} className="user-row">
      <span>{users[index].name}</span>
      <span>{users[index].email}</span>
    </div>
  );

  return (
    <FixedSizeList
      height={600}        // Viewport height
      itemCount={users.length}
      itemSize={50}        // Row height
      width="100%"
    >
      {Row}
    </FixedSizeList>
  );
};
```

**When to virtualize:**
- Lists with >200 items (depending on row complexity)
- Tables with 1000+ rows
- Infinite scroll implementations
- Autocomplete dropdowns with hundreds of suggestions

**When NOT to virtualize:**
- Lists with <50 simple items
- When you need `Ctrl+F` browser search to work on all items
- When SEO needs all items rendered in the DOM

---

## 6.4 Code Splitting and Lazy Loading

### Route-Level Code Splitting

```jsx
import { lazy, Suspense } from 'react';
import { BrowserRouter, Routes, Route } from 'react-router-dom';

// Lazy-loaded route components
const Dashboard = lazy(() => import('./pages/Dashboard'));
const UserManagement = lazy(() => import('./pages/UserManagement'));
const Settings = lazy(() => import('./pages/Settings'));
const Reports = lazy(() => import('./pages/Reports'));

const App = () => {
  return (
    <BrowserRouter>
      <Suspense fallback={<PageSkeleton />}>
        <Routes>
          <Route path="/" element={<Dashboard />} />
          <Route path="/users" element={<UserManagement />} />
          <Route path="/settings" element={<Settings />} />
          <Route path="/reports" element={<Reports />} />
        </Routes>
      </Suspense>
    </BrowserRouter>
  );
};
```

### Component-Level Lazy Loading

```jsx
// Heavy chart library that shouldn't block initial page load
const AnalyticsChart = lazy(() => import('./components/AnalyticsChart'));

const Dashboard = () => {
  const [showChart, setShowChart] = useState(false);

  return (
    <div>
      <MetricsGrid />  {/* Always loaded */}
      <button onClick={() => setShowChart(true)}>Show Analytics</button>
      {showChart && (
        <Suspense fallback={<ChartSkeleton />}>
          <AnalyticsChart />  {/* Loaded on demand */}
        </Suspense>
      )}
    </div>
  );
};
```

**Performance insight:** Route-level splitting is almost always worth it. If your admin panel has 10 routes, the user only needs the bundle for the route they're viewing. The other 9 bundles are loaded on demand. This can cut initial load time by 60-80%.

---

## 6.5 Debouncing and Throttling in React

### Debounce: Execute After User Stops Acting

```jsx
// Search that fires API call 300ms after user stops typing
const SearchPage = () => {
  const [query, setQuery] = useState('');
  const [results, setResults] = useState([]);

  // Using a ref to persist the timeout across renders
  const timeoutRef = useRef(null);

  const handleChange = (e) => {
    const value = e.target.value;
    setQuery(value);

    // Clear previous timeout
    clearTimeout(timeoutRef.current);

    // Set new timeout
    timeoutRef.current = setTimeout(async () => {
      if (value.trim()) {
        const response = await searchService.search(value);
        setResults(response.data);
      } else {
        setResults([]);
      }
    }, 300);
  };

  // Cleanup on unmount
  useEffect(() => {
    return () => clearTimeout(timeoutRef.current);
  }, []);

  return (
    <div>
      <input value={query} onChange={handleChange} placeholder="Search..." />
      <ResultsList results={results} />
    </div>
  );
};
```

### Custom Debounce Hook (Cleaner)

```jsx
const useDebouncedCallback = (callback, delay) => {
  const timeoutRef = useRef(null);
  const callbackRef = useRef(callback);
  callbackRef.current = callback;

  useEffect(() => {
    return () => clearTimeout(timeoutRef.current);
  }, []);

  return useCallback((...args) => {
    clearTimeout(timeoutRef.current);
    timeoutRef.current = setTimeout(() => {
      callbackRef.current(...args);
    }, delay);
  }, [delay]);
};

// Usage
const SearchPage = () => {
  const [query, setQuery] = useState('');

  const debouncedSearch = useDebouncedCallback(async (searchTerm) => {
    const response = await searchService.search(searchTerm);
    setResults(response.data);
  }, 300);

  const handleChange = (e) => {
    setQuery(e.target.value);
    debouncedSearch(e.target.value);
  };

  return <input value={query} onChange={handleChange} />;
};
```

### Throttle: Execute At Most Once Per Interval

Use for scroll handlers, resize handlers, and other high-frequency events:

```jsx
const useThrottledCallback = (callback, limit) => {
  const lastCall = useRef(0);
  const callbackRef = useRef(callback);
  callbackRef.current = callback;

  return useCallback((...args) => {
    const now = Date.now();
    if (now - lastCall.current >= limit) {
      lastCall.current = now;
      callbackRef.current(...args);
    }
  }, [limit]);
};

// Usage — infinite scroll
const InfiniteList = () => {
  const handleScroll = useThrottledCallback(() => {
    const { scrollTop, scrollHeight, clientHeight } = document.documentElement;
    if (scrollHeight - scrollTop - clientHeight < 200) {
      loadNextPage();
    }
  }, 200);

  useEffect(() => {
    window.addEventListener('scroll', handleScroll);
    return () => window.removeEventListener('scroll', handleScroll);
  }, [handleScroll]);

  return <div>{/* list items */}</div>;
};
```

---

## 6.6 Avoiding Unnecessary Work in the Render Phase

### Expensive Computations

```jsx
// ❌ Sorting 10,000 items on every render
const ProductList = ({ products, sortBy }) => {
  const sorted = [...products].sort((a, b) => a[sortBy] - b[sortBy]); // Runs every render

  return sorted.map(p => <ProductCard key={p.id} product={p} />);
};

// ✅ Only sort when products or sortBy changes
const ProductList = ({ products, sortBy }) => {
  const sorted = useMemo(
    () => [...products].sort((a, b) => a[sortBy] - b[sortBy]),
    [products, sortBy]
  );

  return sorted.map(p => <ProductCard key={p.id} product={p} />);
};
```

### Moving State Down

```jsx
// ❌ Entire page re-renders on every cursor position change
const EditorPage = () => {
  const [cursorPosition, setCursorPosition] = useState({ x: 0, y: 0 });

  return (
    <div>
      <Header />  {/* Re-renders on every mouse move */}
      <Sidebar /> {/* Re-renders on every mouse move */}
      <Canvas onMouseMove={(e) => setCursorPosition({ x: e.clientX, y: e.clientY })} />
      <CursorInfo position={cursorPosition} />
    </div>
  );
};

// ✅ Isolate fast-changing state into its own component
const EditorPage = () => {
  return (
    <div>
      <Header />
      <Sidebar />
      <CanvasWithCursor />  {/* Only this component re-renders */}
    </div>
  );
};

const CanvasWithCursor = () => {
  const [cursorPosition, setCursorPosition] = useState({ x: 0, y: 0 });
  return (
    <>
      <Canvas onMouseMove={(e) => setCursorPosition({ x: e.clientX, y: e.clientY })} />
      <CursorInfo position={cursorPosition} />
    </>
  );
};
```

---

## 6.7 React DevTools Profiler — How to Actually Use It

### The Profiler Tab

1. Open React DevTools → Profiler tab
2. Click "Record" → interact with the app → click "Stop"
3. You'll see a flame chart showing each component's render time

**What to look for:**
- Components that render when they shouldn't (highlighted in the "Why did this render?" view)
- Components taking >16ms (indicates potential jank)
- Components rendering multiple times in a single user interaction

### Programmatic Profiler

```jsx
import { Profiler } from 'react';

const onRenderCallback = (
  id,            // The "id" prop of the Profiler tree
  phase,         // "mount" or "update"
  actualDuration // Time spent rendering the committed update
) => {
  if (actualDuration > 16) {
    console.warn(`Slow render: ${id} took ${actualDuration.toFixed(2)}ms (${phase})`);
  }
};

const Dashboard = () => {
  return (
    <Profiler id="Dashboard" onRender={onRenderCallback}>
      <ExpensiveComponent />
    </Profiler>
  );
};
```

**Interview tip:** "When I notice a performance issue, my first step is the React DevTools Profiler — not memoization. I record a session, identify which components are re-rendering unnecessarily or taking too long, then apply targeted optimizations: composition patterns, `React.memo`, `useMemo`, or virtualization — whichever addresses the measured bottleneck."

---

## 6.8 Web Vitals and React

| Metric | What It Measures | React Impact |
|---|---|---|
| **LCP** (Largest Contentful Paint) | Time until largest visible element renders | Code splitting reduces bundle size → faster LCP |
| **FID** (First Input Delay) | Time until app responds to first interaction | Heavy renders block the main thread → worse FID |
| **CLS** (Cumulative Layout Shift) | Visual stability | Loading states without proper dimensions cause layout shifts |

```jsx
// ❌ Layout shift: image loads and pushes content down
<img src={user.avatar} alt={user.name} />

// ✅ Reserve space with explicit dimensions
<img src={user.avatar} alt={user.name} width={48} height={48} />

// ❌ Layout shift: skeleton has different height than actual content
<div className="skeleton" style={{ height: 20 }} />
// Actual content is 24px tall → shift

// ✅ Skeleton matches actual content dimensions
<div className="skeleton" style={{ height: 24 }} />
```

---

## Follow-Up Interview Questions

1. **"How do you decide between `useMemo`, `React.memo`, and restructuring the component tree?"**
   Start with restructuring (composition pattern, moving state down) — it's free and doesn't add API complexity. If that's not enough, use `React.memo` on children that receive stable props. Use `useMemo` for genuinely expensive computations. Always measure with the Profiler first.

2. **"What are the downsides of `React.memo`?"**
   It adds a shallow prop comparison on every render. For simple components that render fast, the comparison cost can exceed the render cost. It adds code complexity. It can mask bugs if you use a custom comparator and miss a prop. And it forces you to stabilize all function/object props with `useCallback`/`useMemo`, creating a chain of memoization.

3. **"How would you optimize a page that renders 5,000 table rows?"**
   Virtualization (react-window or react-virtualized). Only render ~50 visible rows at a time. Pair with `React.memo` on each row component, stable `useCallback` for row-level event handlers, and `useMemo` for any expensive computed columns. If filtering/sorting is involved, debounce the user input.

---

*Previous: [← Part 5 — API Handling & Async Flows](./05-API-Handling-and-Async-Flows.md)* | *Next: [Part 7 — Forms & Complex UI →](./07-Forms-and-Complex-UI.md)*

# Part 3 — Rendering & Performance

> **Rapid Fire React Interview Handbook — Fullstack Engineer (3-4 YOE)**

---

## Question 27: Why Components Re-render

### 🔹 What
A React component re-renders when:
1. **Its state changes** (`setState` called).
2. **Its parent re-renders** (even if props haven't changed — default behavior).
3. **Context it consumes changes** (`useContext` value updated).

A component does NOT re-render when:
- Props change (on their own). The parent must re-render to pass new props.
- The child's ref changes (`useRef` mutations don't cause re-renders).

### 🔹 Why
React's default is: when a component re-renders, ALL its children re-render too (recursively). This is intentional — it's simpler and correct. Performance optimization (preventing re-renders) is opt-in via `React.memo`.

### 🔹 When
Understanding re-render triggers matters for:
- Performance optimization (where to add `React.memo`).
- Debugging ("why is this component re-rendering 50 times?").
- Architecture decisions (where to place state).

### 🔹 How

```
App (state change) → re-renders
├── Header → re-renders (child of re-rendering parent)
│   ├── Logo → re-renders
│   └── Nav → re-renders
├── Content → re-renders
│   └── OrderTable → re-renders (even if orders prop didn't change!)
└── Footer → re-renders
```

**Key insight:** React doesn't do prop comparison by default. It re-renders the ENTIRE subtree from the point of state change. You opt into prop comparison with `React.memo`.

### 🔹 Example

```jsx
// Problem: typing in search re-renders the expensive table
function Dashboard() {
  const [search, setSearch] = useState('');
  const [orders, setOrders] = useState(bigOrderList);

  return (
    <>
      <input value={search} onChange={e => setSearch(e.target.value)} />
      <OrderTable orders={orders} /> {/* Re-renders on every keystroke! */}
    </>
  );
}

// Fix 1: React.memo
const OrderTable = React.memo(({ orders }) => {
  return orders.map(o => <OrderRow key={o.id} order={o} />);
});

// Fix 2: Move state down (colocate)
function SearchInput() {
  const [search, setSearch] = useState(''); // Only THIS component re-renders
  return <input value={search} onChange={e => setSearch(e.target.value)} />;
}

function Dashboard() {
  const [orders] = useState(bigOrderList);
  return (
    <>
      <SearchInput />       {/* Owns its own state */}
      <OrderTable orders={orders} /> {/* Doesn't re-render on search changes */}
    </>
  );
}

// Fix 3: Composition (children pattern)
function SearchWrapper({ children }) {
  const [search, setSearch] = useState('');
  return (
    <>
      <input value={search} onChange={e => setSearch(e.target.value)} />
      {children} {/* children prop reference doesn't change! Already created by parent */}
    </>
  );
}

function Dashboard() {
  return (
    <SearchWrapper>
      <OrderTable orders={bigOrderList} />
    </SearchWrapper>
  );
}
```

### 🔹 Common Interview Traps

1. **"Components re-render when props change"** — Misleading. Components re-render when their parent re-renders. New props are a CONSEQUENCE, not the trigger.
2. **"React diffs props before re-rendering"** — Only with `React.memo`. Default behavior: parent re-renders → child re-renders, no questions asked.
3. **"Re-render = DOM update"** — No. Re-render means React calls your function and diffs the output. If the output is identical, no DOM changes happen (but the function still ran).

---

## Question 28: Render Phase vs Commit Phase

### 🔹 What
React's update cycle has two distinct phases:

**Render Phase** (pure, interruptible):
- React calls component functions.
- Produces new Virtual DOM (React element tree).
- Diffs new tree against previous tree.
- NO DOM mutations, NO side effects.
- Can be paused, aborted, or restarted (Fiber architecture).

**Commit Phase** (synchronous, uninterruptible):
- React applies DOM mutations (add/remove/update DOM nodes).
- Runs `useLayoutEffect` callbacks (synchronous, before paint).
- Browser paints.
- Runs `useEffect` callbacks (asynchronous, after paint).

### 🔹 Why
Separating these phases enables:
- **Concurrent rendering** (React can interrupt the render phase to handle urgent updates).
- **StrictMode** (React can render twice in dev to detect impure renders — only possible because render phase has no DOM side effects).
- **Performance** (batch DOM mutations in one commit).

### 🔹 When
This matters when:
- You accidentally put side effects in the render phase (API calls, DOM mutations in the function body).
- You need to run code before browser paint (`useLayoutEffect`).
- You're debugging StrictMode double renders.

### 🔹 How

```
State change
    ↓
┌────────────────────────┐
│   RENDER PHASE         │
│   - Call component fns │
│   - Build element tree │
│   - Diff (reconcile)   │
│   - CAN be interrupted │
│   - NO side effects!   │
└────────────────────────┘
    ↓
┌────────────────────────┐
│   COMMIT PHASE         │
│   - Apply DOM changes  │
│   - useLayoutEffect    │
│   - Browser paint      │
│   - useEffect          │
│   - CANNOT be interrupted │
└────────────────────────┘
```

### 🔹 Common Interview Traps

1. **"useEffect runs in the render phase"** — No. useEffect runs in the commit phase, after paint.
2. **"Side effects in render are fine"** — In concurrent mode, React can call your render function multiple times. Side effects (API calls, subscriptions) would fire multiple times.
3. **"All re-renders touch the DOM"** — No. If the diff finds no changes, the commit phase does nothing.

---

## Question 29: StrictMode Behavior

### 🔹 What
`<React.StrictMode>` is a development-only tool that intentionally:
1. **Renders components twice** (to detect impure renders).
2. **Runs effects twice** (mount → unmount → remount in dev) to verify cleanup logic.
3. **Warns about deprecated APIs** and unsafe lifecycle methods.

All of this is dev-only. Removed in production builds.

### 🔹 Why
Fiber can discard and redo render work (concurrent rendering). If your render has side effects, they'd fire twice — or be partially applied. StrictMode exposes these bugs early by simulating them.

### 🔹 When
**Always keep StrictMode on. Don't disable it to "fix" double render issues** — fix the underlying impure code instead.

### 🔹 Example

```jsx
// This fires twice in dev (StrictMode) — looks like a bug but isn't
useEffect(() => {
  console.log('mounted');
  const sub = subscribe(channelId);
  return () => {
    console.log('cleanup');
    sub.unsubscribe();
  };
}, [channelId]);

// Dev log:
// mounted
// cleanup
// mounted
// StrictMode simulates unmount + remount to verify your cleanup works
```

### 🔹 Common Interview Traps

1. **"StrictMode causes performance issues"** — Only in dev. Zero impact in production.
2. **"My API is called twice because of StrictMode"** — Yes, in dev. Your cleanup should handle this (AbortController, flags). In prod, it fires once.
3. **"I should disable StrictMode"** — If StrictMode reveals a bug, the bug exists. StrictMode just makes it visible.

---

## Question 30: Concurrent Rendering (React 18)

### 🔹 What
Concurrent rendering means React can work on multiple state updates simultaneously, prioritizing urgent ones (user input) over non-urgent ones (data fetching results). It's NOT multithreading — it's cooperative scheduling on the main thread.

Key APIs:
- **`startTransition`**: Mark a state update as non-urgent ("it's okay to defer this").
- **`useDeferredValue`**: Get a deferred version of a value that "lags behind" the current value.
- **`Suspense`**: Show a fallback while waiting for async work.

### 🔹 Why
Without concurrent rendering, a large state update (filtering 50K items) blocks the main thread. The user types, but the input doesn't respond until filtering completes. With concurrent rendering, React can interrupt the filtering to handle the keystroke, then resume.

### 🔹 When
Use `startTransition` for:
- Search filtering of large datasets.
- Navigation transitions (mark the navigation as non-urgent).
- Any expensive re-render that doesn't need to be immediate.

### 🔹 Example

```jsx
function FilterableList({ items }) {
  const [query, setQuery] = useState('');
  const [filteredItems, setFilteredItems] = useState(items);

  const handleChange = (e) => {
    const value = e.target.value;
    setQuery(value); // URGENT — update input immediately

    startTransition(() => {
      // NON-URGENT — React can defer this
      setFilteredItems(items.filter(item =>
        item.name.toLowerCase().includes(value.toLowerCase())
      ));
    });
  };

  return (
    <>
      <input value={query} onChange={handleChange} />
      {isPending && <Spinner />}
      <List items={filteredItems} />
    </>
  );
}

// useDeferredValue — alternative approach
function FilterableList({ items }) {
  const [query, setQuery] = useState('');
  const deferredQuery = useDeferredValue(query);
  // query updates immediately, deferredQuery lags

  const filtered = useMemo(
    () => items.filter(i => i.name.includes(deferredQuery)),
    [items, deferredQuery]
  );

  return (
    <>
      <input value={query} onChange={e => setQuery(e.target.value)} />
      <List items={filtered} style={{ opacity: query !== deferredQuery ? 0.5 : 1 }} />
    </>
  );
}
```

### 🔹 Common Interview Traps

1. **"Concurrent rendering is automatic"** — The engine is always on in React 18, but you opt into concurrent features with `startTransition`/`useDeferredValue`.
2. **"startTransition makes things faster"** — No. It makes the UI MORE RESPONSIVE by deprioritizing expensive updates, not by making them faster.
3. **"useDeferredValue debounces"** — No. It doesn't wait a fixed time. It defers until React has time, which could be immediate or several frames.

---

## Question 31: Suspense & Lazy Loading

### 🔹 What
**`Suspense`** — A component that shows a fallback while its children are "loading" (suspended). Currently works with `React.lazy` for code splitting. React 18 also supports Suspense for data fetching (with frameworks like Next.js).

**`React.lazy`** — Dynamically imports a component. The component is loaded on demand (code splitting).

```jsx
const OrderDetails = React.lazy(() => import('./OrderDetails'));

function App() {
  return (
    <Suspense fallback={<Spinner />}>
      <OrderDetails orderId={123} />
    </Suspense>
  );
}
```

### 🔹 Why
Without code splitting, your entire app is bundled into one giant JavaScript file. Users download and parse ALL code even if they only visit one page. With lazy loading, code is split into chunks and loaded on demand.

### 🔹 When
**Code split at route boundaries:**
```jsx
const Dashboard = React.lazy(() => import('./pages/Dashboard'));
const Settings = React.lazy(() => import('./pages/Settings'));
const Reports = React.lazy(() => import('./pages/Reports'));
```

**Code split heavy components:**
```jsx
const RichTextEditor = React.lazy(() => import('./RichTextEditor'));
// Only loaded when user actually needs to edit
```

### 🔹 How
`React.lazy` returns a special component that "suspends" during its first render (while the JS chunk is downloading). React looks up the tree for the nearest `<Suspense>` and shows its `fallback` until the component is ready.

### 🔹 Example

```jsx
// Route-based code splitting
const routes = [
  { path: '/', component: React.lazy(() => import('./pages/Home')) },
  { path: '/dashboard', component: React.lazy(() => import('./pages/Dashboard')) },
  { path: '/reports', component: React.lazy(() => import('./pages/Reports')) },
];

function App() {
  return (
    <Suspense fallback={<PageLoader />}>
      <Routes>
        {routes.map(({ path, component: Component }) => (
          <Route key={path} path={path} element={<Component />} />
        ))}
      </Routes>
    </Suspense>
  );
}
```

### 🔹 Common Interview Traps

1. **"Suspense works for data fetching in client-side React"** — Only with specific integrations (React Query + Suspense mode, use hook in React 19). You can't just `throw` a Promise in a component and expect it to work without a library.
2. **"React.lazy works with named exports"** — No. It only works with default exports. Wrap: `React.lazy(() => import('./Foo').then(m => ({ default: m.Foo })))`.
3. **"Suspense replaces loading states"** — For async components/data, yes. For button loading spinners within a form, use local state.

---

## Question 32: Memoization Strategy

### 🔹 What
A systematic approach to preventing unnecessary work:

1. **First: Colocate state** — Move state down so fewer components re-render.
2. **Second: Composition** — Use children pattern so static subtrees aren't re-rendered.
3. **Third: `React.memo`** — Wrap expensive children.
4. **Fourth: `useMemo`/`useCallback`** — Stabilize props passed to memoized children.
5. **Last: Profiler** — Measure, don't guess.

### 🔹 Why
Most "performance problems" are solved by restructuring (steps 1-2), not memoization. Memoization should be the last resort, not the first.

### 🔹 When
Don't optimize until you've measured. React DevTools Profiler shows:
- Which components re-rendered.
- How long each render took.
- Why they re-rendered (props changed, state changed, hooks changed).

### 🔹 Example

```jsx
// Strategy in action — a dashboard that was slow

// Step 1: Identified that typing in a search box re-rendered the entire page
// Step 2: Colocated search state into SearchBar (fix 90% of the problem)
// Step 3: Wrapped expensive DataGrid in React.memo
// Step 4: Used useMemo for the filteredData passed to DataGrid
// Step 5: Measured with Profiler — confirmed the fix

function Dashboard({ data }) {
  // Data processing memoized
  const processed = useMemo(() => expensiveTransform(data), [data]);

  return (
    <div>
      <SearchBar />  {/* Colocated — has its own state */}
      <DataGrid data={processed} />  {/* React.memo + stable data reference */}
      <Sidebar />  {/* Static — never re-renders because data is stable */}
    </div>
  );
}
```

### 🔹 Common Interview Traps

1. **"Start by adding React.memo everywhere"** — Wrong approach. Start by restructuring. Composition and state colocation solve most problems for free.
2. **"Measure before optimizing"** — Use React DevTools Profiler or `<Profiler>` component.

---

## Question 33: Profiling React Apps

### 🔹 What
Tools for measuring React performance:

1. **React DevTools Profiler** — Records component renders, shows timing, highlights unnecessary re-renders. The primary tool.
2. **`<Profiler>` component** — Programmatic profiling in code: `onRender` callback with timing data.
3. **Chrome Performance tab** — Lower-level: flame charts, JavaScript execution, layout thrashing.
4. **`why-did-you-render`** — Library that logs unnecessary re-renders with detailed reasons.

### 🔹 When
Profile when:
- UI feels janky (dropped frames).
- Lighthouse performance score is low.
- Components re-render too frequently (DevTools shows frequent flashes).

### 🔹 Example

```jsx
// Programmatic profiling
import { Profiler } from 'react';

function onRenderCallback(id, phase, actualDuration) {
  if (actualDuration > 16) { // Longer than one frame (60fps)
    console.warn(`Slow render: ${id} took ${actualDuration}ms (${phase})`);
  }
}

function App() {
  return (
    <Profiler id="Dashboard" onRender={onRenderCallback}>
      <Dashboard />
    </Profiler>
  );
}
```

### 🔹 Common Interview Traps

1. **"Development mode performance = production performance"** — Dev mode is 2-5x slower (StrictMode, extra checks). Always profile production builds.
2. **"Re-renders are always bad"** — Re-renders are normal. Only SLOW or UNNECESSARY re-renders are problems. A 0.1ms re-render that doesn't change the DOM is fine.

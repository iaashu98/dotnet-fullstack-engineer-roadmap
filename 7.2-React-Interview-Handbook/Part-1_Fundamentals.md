# Part 1 — Core Fundamentals

> **Rapid Fire React Interview Handbook — Fullstack Engineer (3-4 YOE)**

---

## Question 1: What Is React Really?

### 🔹 What
React is a **JavaScript library for building user interfaces** through composable components. The core mental model:

```
UI = f(state)
```

Your UI is a **function of your state**. When state changes, React re-calls your function and figures out what changed in the output (the DOM). Think of React as a **rendering engine** — you describe WHAT the UI should look like, React figures out HOW to make the DOM match.

React is NOT a framework. It doesn't handle routing, HTTP, or state management out of the box. It solves one problem exceptionally well: **efficiently mapping data to DOM**.

### 🔹 Why
Before React, developers manually manipulated the DOM (`document.getElementById(...).innerHTML = ...`). This was:
- Error-prone (forgetting to update a UI element when state changes).
- Hard to reason about (imperative: "step 1, step 2, step 3" vs declarative: "here's what it should look like").
- Impossible to scale (jQuery spaghetti in a 1000-component app).

React's declarative model means you never touch the DOM directly. You declare: "given this state, here's my UI." React handles the rest.

### 🔹 When
**Use React for:** SPAs, dashboards, data-intensive UIs, anything with complex interactive state.

**Don't use React for:** Static marketing pages (overkill — use plain HTML/CSS or a static site generator). Simple forms without interactivity.

### 🔹 How
1. You write components (functions that return JSX).
2. React calls your function and gets a **React element tree** (plain JS objects describing the UI).
3. React compares the new tree with the previous tree (**reconciliation/diffing**).
4. React calculates the minimum set of DOM operations needed.
5. React applies those operations to the real DOM (**commit phase**).

This two-phase process (render → commit) is the foundation of React's architecture. The render phase is pure (no side effects), the commit phase touches the real DOM.

### 🔹 Example

```jsx
// React at its core — a function from state to UI
function OrderDashboard() {
  const [orders, setOrders] = useState([]);
  const [filter, setFilter] = useState('all');

  // UI = f(state) — when orders or filter change, this re-runs
  const filtered = orders.filter(o =>
    filter === 'all' ? true : o.status === filter
  );

  return (
    <div>
      <FilterBar value={filter} onChange={setFilter} />
      <OrderList orders={filtered} />
      <OrderCount count={filtered.length} />
    </div>
  );
}
// You never manually update OrderCount when filter changes.
// React handles it because UI = f(state).
```

### 🔹 Common Interview Traps

1. **"React is a framework"** — No. It's a library. Frameworks (Angular, Next.js) provide routing, DI, etc. React only handles rendering.
2. **"React uses the real DOM"** — No. React maintains a virtual DOM (React element tree). It diffs against the previous tree and only applies minimal changes to the real DOM.
3. **"React re-renders the entire page"** — No. It re-renders the component tree from the point of state change downward, then applies only the changed DOM nodes.
4. **"React is slow because of the virtual DOM"** — The virtual DOM is a trade-off: you give up some raw performance for a declarative programming model. For most apps, it's more than fast enough. The bottleneck is almost never React itself.

---

## Question 2: Virtual DOM

### 🔹 What
The Virtual DOM is a **lightweight JavaScript representation** of the real DOM. It's a tree of plain objects:

```js
// JSX: <div className="card"><h2>Title</h2></div>
// becomes this JS object (React element):
{
  type: 'div',
  props: {
    className: 'card',
    children: {
      type: 'h2',
      props: { children: 'Title' }
    }
  }
}
```

When state changes, React creates a **new** Virtual DOM tree, **diffs** it against the previous one, and patches only the differences into the real DOM.

### 🔹 Why
Direct DOM manipulation is expensive. Every DOM change can trigger layout recalculation, style computation, and repainting. If you update 100 elements individually, that's potentially 100 reflows.

The Virtual DOM lets React **batch** changes. It collects all updates, diffs the trees in memory (fast — it's just JS objects), and applies the minimal set of real DOM mutations in one go.

### 🔹 When
You never interact with the Virtual DOM directly. It's an internal implementation detail. Understanding it matters for:
- Performance debugging (why did React update this DOM node?).
- Understanding why `key` props matter (diffing algorithm).
- Understanding why mutating state doesn't trigger re-renders (React compares old vs new tree).

### 🔹 How
1. **Render phase**: React calls your component function → gets a new Virtual DOM tree.
2. **Diffing** (reconciliation): React compares new tree with old tree, node by node.
   - Same type (`<div>` → `<div>`)? Keep the DOM node, update changed attributes.
   - Different type (`<div>` → `<span>`)? Destroy the old DOM node, create a new one.
   - Lists? Use `key` prop to match old and new items efficiently.
3. **Commit phase**: React applies the collected DOM mutations in a single batch.

Important: The Virtual DOM is NOT faster than hand-optimized DOM manipulation. It's faster than **naive** DOM manipulation. Its real value is the declarative programming model.

### 🔹 Example

```jsx
// When count changes from 5 to 6:
// Old Virtual DOM:
{ type: 'span', props: { children: 'Count: 5' } }
// New Virtual DOM:
{ type: 'span', props: { children: 'Count: 6' } }

// React diffs: type is same ('span'), only children text changed
// Real DOM operation: textNode.nodeValue = 'Count: 6'
// That's it — one DOM operation instead of re-rendering the whole page
```

### 🔹 Common Interview Traps

1. **"Virtual DOM is always faster than real DOM"** — Wrong. It's an abstraction layer that adds overhead. For trivial updates, direct DOM manipulation is faster. The VDOM wins in complex UIs where manually tracking changes would be error-prone.
2. **"React creates a full copy of the DOM"** — No. The Virtual DOM is a tree of lightweight JS objects, not DOM nodes. They're cheap to create and diff.
3. **"Other frameworks don't use VDOM"** — Correct. Svelte compiles to direct DOM updates (no diffing). SolidJS uses fine-grained reactivity. Vue 3 uses VDOM with compiler optimizations.

---

## Question 3: Reconciliation

### 🔹 What
Reconciliation is React's **diffing algorithm** — the process of comparing two Virtual DOM trees to determine the minimum set of changes needed to update the real DOM.

React uses two heuristics to make this O(n) instead of O(n³):
1. **Different types = full rebuild**: If `<div>` becomes `<section>`, React destroys the entire subtree and rebuilds.
2. **Keys identify list items**: In lists, React uses `key` to match old and new elements, avoiding unnecessary unmount/remount.

### 🔹 Why
A naive tree diff algorithm is O(n³) — completely impractical for UI (1000 elements → 1 billion comparisons). React's heuristic-based approach makes it O(n) by sacrificing theoretical optimality for practical speed.

### 🔹 When
Reconciliation happens on every re-render. Understanding it is critical for:
- Avoiding unnecessary re-renders (stable references, memoization).
- Using `key` correctly in lists.
- Understanding why component type changes cause state loss.

### 🔹 How
React walks both trees top-down:

**Same element type** → Keep the DOM node, update props.
```jsx
// Old: <div className="old" />
// New: <div className="new" />
// React: just updates className, keeps the DOM node
```

**Different element type** → Destroy old subtree, build new.
```jsx
// Old: <div><Counter /></div>
// New: <section><Counter /></section>
// React: destroys <div> and <Counter> (loses Counter state!), builds new <section> + <Counter>
```

**Lists without keys** → React compares by index. Inserting at the beginning shifts everything.
```jsx
// Old: [A, B, C]  (index 0, 1, 2)
// New: [X, A, B, C]  (index 0, 1, 2, 3)
// Without keys: React thinks index 0 changed A→X, index 1 changed B→A, etc.
// With keys: React knows X is new, A/B/C just shifted.
```

### 🔹 Example

```jsx
// BAD: Type change destroys state
function App() {
  const [isAdmin, setIsAdmin] = useState(false);

  return isAdmin
    ? <AdminInput />  // Component type A
    : <UserInput />;   // Component type B
  // Switching between these DESTROYS all internal state
  // because React sees a different component type
}

// FIX: Use the same component with a prop
function App() {
  const [isAdmin, setIsAdmin] = useState(false);
  return <InputField type={isAdmin ? 'admin' : 'user'} />;
  // Same component type = state preserved
}

// Or use key to FORCE state reset
function App() {
  const [userId, setUserId] = useState(1);
  return <UserProfile key={userId} userId={userId} />;
  // When userId changes, key changes → React destroys old and creates new
  // Fresh state guaranteed
}
```

### 🔹 Common Interview Traps

1. **"React compares the entire tree"** — No. It compares level by level (breadth-first). It doesn't try to move nodes across tree levels.
2. **"Changing component position preserves state"** — Only if the component type AND position in the tree haven't changed. A `<Counter />` at position 0 and position 1 are different instances.
3. **"key={Math.random()} is fine"** — Terrible. A new key every render forces React to destroy and rebuild the component on every single render.
4. **"key is only for lists"** — No. You can use `key` on any component to force a remount (fresh state). Useful for resetting forms.

---

## Question 4: Fiber Architecture (Conceptual)

### 🔹 What
Fiber is React's **internal reconciliation engine** (introduced in React 16). It replaced the old "stack" reconciler with a system that can:
- **Pause** rendering work.
- **Resume** it later.
- **Prioritize** urgent updates (user input) over less urgent ones (data fetching results).
- **Abort** work that's no longer relevant.

Think of Fiber as React's **scheduler + work unit system**. Instead of processing the entire component tree in one synchronous pass (blocking the main thread), Fiber breaks work into small units ("fibers") and processes them incrementally.

### 🔹 Why
Before Fiber, React's reconciliation was synchronous. A large component tree update (say, re-rendering a 10,000-row table) would block the main thread for hundreds of milliseconds — causing dropped frames, unresponsive input, and janky UI.

Fiber enables **interruptible rendering**: React can pause in the middle of rendering a component tree, handle a user click (higher priority), then come back and finish the rendering.

### 🔹 When
You rarely interact with Fiber directly. But understanding it matters for:
- **React 18 concurrent features** (`startTransition`, `useDeferredValue`).
- Why `StrictMode` re-renders components twice (to detect side effects in the render phase).
- Why you can't have side effects in the render phase (React might discard the work).
- Understanding why React can batch state updates.

### 🔹 How
Each component instance is represented by a **Fiber node** — a JS object with:
- `type`: The component function/class.
- `stateNode`: The DOM node (for host components).
- `child`, `sibling`, `return`: Tree pointers (linked list, not a tree array).
- `memoizedState`: The hooks chain (linked list of hooks).
- `pendingProps`, `memoizedProps`: Old and new props.

React processes Fiber nodes one at a time. After each unit of work, it checks: "Is there urgent work (user input)?" If yes, it pauses the current work and handles the urgent task.

**Two phases:**
- **Render phase** (interruptible): React walks the Fiber tree, calling component functions, diffing. No DOM changes. Pure computation. CAN be paused/aborted.
- **Commit phase** (synchronous): React applies all DOM changes in one batch. CANNOT be interrupted. Must be fast.

### 🔹 Example

```jsx
// React 18 — explicit priority with startTransition
function SearchPage() {
  const [query, setQuery] = useState('');
  const [results, setResults] = useState([]);

  function handleChange(e) {
    const value = e.target.value;
    setQuery(value);  // HIGH PRIORITY — update input immediately

    startTransition(() => {
      // LOW PRIORITY — React can defer this
      setResults(filterHugeDataset(value));
    });
  }

  return (
    <>
      <input value={query} onChange={handleChange} />
      {/* Results render is interruptible — won't block typing */}
      <ResultsList results={results} />
    </>
  );
}
```

### 🔹 Common Interview Traps

1. **"Fiber means React is multithreaded"** — No. React is single-threaded. Fiber enables cooperative scheduling on the same thread (time-slicing), not parallelism.
2. **"Fiber is the Virtual DOM"** — No. Fiber is the reconciliation engine. The Virtual DOM (React element tree) is the data structure that Fiber processes.
3. **"Concurrent rendering is on by default"** — Not exactly. React 18 enables the concurrent engine, but you opt into concurrent features explicitly using `startTransition`, `useDeferredValue`, `Suspense`.
4. **"Why does StrictMode render twice?"** — To help detect impure render functions. Since Fiber can discard and redo render work, side effects in render would cause bugs. Double-rendering exposes this.

---

## Question 5: SPA vs MPA

### 🔹 What
**SPA (Single Page Application)** — The browser loads one HTML page. JavaScript handles all navigation by updating the DOM without full page reloads. React apps are typically SPAs.

**MPA (Multi Page Application)** — Each navigation triggers a full HTTP request → server responds with a new HTML page → browser loads it entirely. Traditional server-rendered apps (Rails, Django, ASP.NET MVC).

**Hybrid** — Frameworks like Next.js blur the line: server-render the initial page (MPA behavior), then hydrate into a SPA for subsequent navigation.

### 🔹 Why
SPAs provide a fluid, app-like experience — no page flashes, instant navigation, rich interactivity. But they come with trade-offs:
- Larger initial bundle (user downloads the entire JS app upfront).
- SEO challenges (content is rendered client-side, not in initial HTML).
- First paint is slower (wait for JS to download, parse, and execute).

### 🔹 When
**SPA for:** Dashboards, admin panels, internal tools, any app where users stay for extended sessions and interactivity matters.

**MPA for:** Content-heavy sites (blogs, documentation), SEO-critical pages, where first load speed is paramount.

**Hybrid (Next.js) for:** The best of both. SSR/SSG for initial load + SEO, then SPA behavior for navigation.

### 🔹 How
In a React SPA:
1. Browser requests `index.html` — gets a minimal HTML shell (`<div id="root"></div>`).
2. Browser downloads `bundle.js` (your React app).
3. React renders the component tree into `#root` (client-side rendering).
4. Navigation uses `react-router` — pushes history state, renders new components, no server round trip.

### 🔹 Example

```html
<!-- SPA: The one and only HTML page -->
<!DOCTYPE html>
<html>
<body>
  <div id="root"></div>
  <script src="/bundle.js"></script>
  <!-- Everything is rendered by JavaScript -->
</body>
</html>
```

```jsx
// React Router handles "navigation" — no actual page loads
function App() {
  return (
    <BrowserRouter>
      <Routes>
        <Route path="/" element={<Dashboard />} />
        <Route path="/orders" element={<OrderList />} />
        <Route path="/orders/:id" element={<OrderDetail />} />
      </Routes>
    </BrowserRouter>
  );
}
```

### 🔹 Common Interview Traps

1. **"SPAs are always better"** — No. For content-heavy, SEO-critical sites, SSR/SSG (Next.js, Astro) is better.
2. **"SPAs can't do SEO"** — Historically true. Modern solutions: SSR (Next.js), pre-rendering (react-snap), or meta frameworks that handle it.
3. **"Back button doesn't work in SPAs"** — It does, if routing is implemented correctly with `history.pushState` (React Router handles this).

---

## Question 6: JSX Transformation

### 🔹 What
JSX is **syntactic sugar** for `React.createElement()` calls. It's NOT HTML — it's JavaScript expressions that look like HTML. Babel/SWC transforms JSX at build time:

```jsx
// You write:
<Button color="primary" onClick={handleClick}>Save</Button>

// Babel transforms to (classic):
React.createElement(Button, { color: "primary", onClick: handleClick }, "Save")

// Or (modern JSX transform, React 17+):
import { jsx } from 'react/jsx-runtime';
jsx(Button, { color: "primary", onClick: handleClick, children: "Save" })
```

### 🔹 Why
Writing `React.createElement` everywhere is verbose and unreadable. JSX gives you the visual structure of HTML with the power of JavaScript expressions.

### 🔹 When
**Always use JSX.** There's no practical reason to use `React.createElement` directly in application code.

The modern JSX transform (React 17+) means you no longer need `import React from 'react'` at the top of every file. The compiler adds the import automatically.

### 🔹 How
Key transformations:
- `className` → because `class` is a reserved word in JS.
- `htmlFor` → because `for` is reserved.
- `onClick` → camelCase event handlers (maps to React's synthetic event system).
- `style={{ color: 'red' }}` → object, not string.
- `{expression}` → any JS expression (no statements — no `if`, no `for`, use ternary/map).

### 🔹 Example

```jsx
// JSX is expressions — you can use them anywhere
const greeting = isLoggedIn ? <Dashboard /> : <LoginPage />;

// Array mapping — the most common list rendering pattern
function OrderList({ orders }) {
  return (
    <ul>
      {orders.map(order => (
        <li key={order.id}>
          Order #{order.id} — {order.status}
        </li>
      ))}
    </ul>
  );
}

// Conditional rendering patterns
function StatusBadge({ status }) {
  return (
    <span className={`badge badge-${status}`}>
      {status === 'active' && '🟢'}
      {status === 'pending' && '🟡'}
      {status === 'error' && '🔴'}
      {status}
    </span>
  );
}
```

### 🔹 Common Interview Traps

1. **"JSX is HTML"** — No. It's JavaScript. `className` not `class`, `htmlFor` not `for`, camelCase attributes.
2. **"You need `import React from 'react'` in every file"** — Not since React 17's new JSX transform. The compiler adds it automatically.
3. **"Can you use `if` inside JSX?"** — No. JSX only accepts expressions. Use ternary (`? :`), logical AND (`&&`), or extract to a variable before the return.
4. **"What does JSX return?"** — React elements (plain JS objects), not DOM nodes. React elements are cheap to create.
5. **Falsy value trap**: `{count && <List />}` — if `count` is `0`, React renders `0` on screen (falsy but renderable). Use `{count > 0 && <List />}`.

---

## Question 7: Component Lifecycle (Functional Components)

### 🔹 What
Functional components don't have lifecycle methods (those belong to class components). Instead, they have **phases** controlled by hooks:

| Phase | Hook Equivalent | When |
|-------|----------------|------|
| Mount | `useEffect(() => { ... }, [])` | Component added to DOM |
| Update | `useEffect(() => { ... }, [dep])` | Dependency changes |
| Unmount | `useEffect(() => { return cleanup }, [])` | Component removed from DOM |
| Every render | Code inside the function body | Every re-render |

The mental model: your component function runs on every render. `useEffect` runs after the render is committed to the DOM. Cleanup runs before the next effect or on unmount.

### 🔹 Why
Class lifecycle methods (`componentDidMount`, `componentDidUpdate`, `componentWillUnmount`) forced you to split related logic across methods. Data fetching setup in `componentDidMount`, cleanup in `componentWillUnmount`, refetch on prop change in `componentDidUpdate`.

Hooks let you group related logic together in one `useEffect`:

```jsx
// All subscription logic in one place
useEffect(() => {
  const sub = subscribe(channelId);
  return () => sub.unsubscribe(); // cleanup
}, [channelId]); // re-subscribe when channel changes
```

### 🔹 When
**Mount effects (empty deps `[]`)**: API calls, event listeners, timers — one-time setup.

**Dependency effects `[dep]`**: Re-fetch when a query param changes, re-subscribe when a connection changes.

**No deps (every render)**: Rarely useful. Maybe logging or syncing with a non-React system.

### 🔹 How
1. React calls your function component → gets JSX.
2. React updates the DOM (commit phase).
3. React runs your `useEffect` callbacks (after paint, asynchronously).
4. Before running the next effect, React runs the previous effect's cleanup.
5. On unmount, React runs all cleanup functions.

**Critical**: `useEffect` runs AFTER the browser paints. If you need to measure/mutate DOM before the browser paints (flash prevention), use `useLayoutEffect`.

### 🔹 Example

```jsx
function UserProfile({ userId }) {
  const [user, setUser] = useState(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    let cancelled = false;     // cleanup flag for race conditions
    setLoading(true);

    fetchUser(userId)
      .then(data => {
        if (!cancelled) {       // only update if this effect is still active
          setUser(data);
          setLoading(false);
        }
      });

    return () => { cancelled = true; };  // cleanup: ignore stale responses
  }, [userId]);  // re-fetch when userId changes

  if (loading) return <Spinner />;
  return <div>{user.name}</div>;
}
```

### 🔹 Common Interview Traps

1. **"useEffect runs before render"** — No. It runs AFTER the render is committed to the DOM (asynchronous, after paint).
2. **"Empty dependency array = componentDidMount"** — Roughly equivalent but not identical. `useEffect` runs after paint; `componentDidMount` runs synchronously before paint.
3. **"Cleanup only runs on unmount"** — Wrong. Cleanup runs before EVERY re-execution of the effect, AND on unmount. If deps change, cleanup of the old effect runs first.
4. **"useEffect runs synchronously"** — No. It's deferred until after the browser paints. Use `useLayoutEffect` for synchronous post-DOM-update logic.

---

## Question 8: Controlled vs Uncontrolled Components

### 🔹 What
**Controlled component** — React state is the single source of truth for the input value. The input displays whatever React tells it to. Every keystroke triggers `onChange → setState → re-render → input displays new value`.

**Uncontrolled component** — The DOM is the source of truth. React doesn't track the value. You read it when needed using a `ref`.

```jsx
// Controlled — React owns the value
function Controlled() {
  const [name, setName] = useState('');
  return <input value={name} onChange={e => setName(e.target.value)} />;
}

// Uncontrolled — DOM owns the value
function Uncontrolled() {
  const inputRef = useRef(null);
  const handleSubmit = () => console.log(inputRef.current.value);
  return <input ref={inputRef} defaultValue="" />;
}
```

### 🔹 Why
Controlled components give you full power over the input:
- Validate on every keystroke.
- Format input (uppercase, phone number mask).
- Conditionally enable/disable submit.
- Keep form state in sync with app state.

Uncontrolled components are simpler but give up control:
- No real-time validation.
- Can't programmatically transform input.
- You read the value imperatively when you need it.

### 🔹 When
**Use controlled for:** Most forms. Especially when you need validation, conditional logic, or form state synced with app state.

**Use uncontrolled for:** File inputs (`<input type="file" />` — you can't set its value programmatically), integration with non-React libraries, or simple forms where you only need the value on submit.

### 🔹 How
Controlled inputs: `value` + `onChange` → every keystroke: React updates state → triggers re-render → input shows new value.

Uncontrolled inputs: `defaultValue` (initial value) + `ref` → DOM manages the value. React only reads it via `ref.current.value` when needed.

### 🔹 Example

```jsx
// Controlled form with real-time validation
function SignupForm() {
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');

  const isValid = email.includes('@') && password.length >= 8;

  return (
    <form onSubmit={handleSubmit}>
      <input
        type="email"
        value={email}
        onChange={e => setEmail(e.target.value)}
        className={email && !email.includes('@') ? 'error' : ''}
      />
      <input
        type="password"
        value={password}
        onChange={e => setPassword(e.target.value)}
      />
      <button disabled={!isValid}>Sign Up</button>
      {/* Button is disabled until both fields are valid — only possible with controlled */}
    </form>
  );
}
```

### 🔹 Common Interview Traps

1. **"Setting `value` without `onChange` makes it read-only"** — Yes. React logs a warning. You must provide both for a controlled input.
2. **"Switching between controlled and uncontrolled"** — Going from `value={undefined}` to `value="text"` (or vice versa) triggers a React warning. Don't dynamically switch.
3. **"File inputs can be controlled"** — No. `<input type="file" />` is always uncontrolled. You can't set its value programmatically (browser security).
4. **"defaultValue vs value"** — `defaultValue` sets the initial value (uncontrolled). `value` controls the current value (controlled). Don't use both.

---

## Question 9: Props vs State

### 🔹 What
**Props** (properties) — Data passed DOWN from parent to child. Read-only. The child CANNOT modify its props. Think of props as function arguments.

**State** — Data managed WITHIN a component. Mutable (via `setState`). When state changes, the component re-renders. Think of state as local variables that persist across renders.

```jsx
// Props: passed in from parent (read-only)
function OrderCard({ order, onCancel }) {
  // State: managed locally (mutable)
  const [expanded, setExpanded] = useState(false);

  return (
    <div>
      <h3>{order.id}</h3>  {/* order is a prop — can't change it */}
      {expanded && <OrderDetails order={order} />}
      <button onClick={() => setExpanded(!expanded)}>
        {expanded ? 'Collapse' : 'Expand'}
      </button>
      <button onClick={() => onCancel(order.id)}>Cancel</button>
    </div>
  );
}
```

### 🔹 Why
This separation enforces React's one-way data flow:
- Parent controls WHAT to render (via props).
- Child controls HOW to render (via internal state).
- Data flows down (props), events flow up (callbacks passed as props).

### 🔹 When
**State for:** UI state (expanded/collapsed, selected tab, form inputs), data that the component fetches and manages.

**Props for:** Configuration, data from parent, callback functions for events.

**Rule of thumb:** If the data is owned by a parent and passed down, it's a prop. If the data originates in this component and is used only here, it's state.

### 🔹 How
Props are part of the component's input. When props change, React re-renders the component. State is stored in the Fiber node's `memoizedState` linked list. When you call `setState`, React marks the fiber as needing work and schedules a re-render.

### 🔹 Example

```jsx
// Parent manages data (state), passes to children (props)
function Dashboard() {
  const [orders, setOrders] = useState([]);
  const [selectedId, setSelectedId] = useState(null);

  return (
    <div>
      {/* orders and onSelect are PROPS for OrderList */}
      <OrderList orders={orders} onSelect={setSelectedId} />
      {/* selectedOrder and onClose are PROPS for DetailPanel */}
      {selectedId && (
        <DetailPanel
          order={orders.find(o => o.id === selectedId)}
          onClose={() => setSelectedId(null)}
        />
      )}
    </div>
  );
}
```

### 🔹 Common Interview Traps

1. **"Can you modify props?"** — No. Props are immutable within the child. To "change" a prop, the parent must update its state and pass new props.
2. **"State changes are synchronous"** — In React 18, state updates are batched. `setState` doesn't immediately update the state — the update is scheduled.
3. **"Derived state should be in state"** — Anti-pattern. If you can compute a value from props or existing state, compute it during render, don't duplicate it in state (data out of sync risk).

---

## Question 10: Lifting State Up

### 🔹 What
When two sibling components need to share state, you **move the state up** to their closest common ancestor. The parent holds the state and passes it down as props + update callbacks.

### 🔹 Why
React's data flow is one-directional (parent → child). Siblings can't communicate directly. The only way for Sidebar and MainContent to share data is through their mutual parent.

### 🔹 When
**Lift state when:** Two or more components need the same piece of data, or one component's action should affect another component.

**Don't lift too far:** If only one component uses a piece of state, keep it local. Lifting state to the root for everything is over-engineering (use Context or state management for truly global state).

### 🔹 How
1. Identify the shared state.
2. Find the nearest common ancestor.
3. Move the `useState` to that ancestor.
4. Pass state down as props.
5. Pass updater functions as props.

### 🔹 Example

```jsx
// Before: each component has its own filter state — out of sync!
// After: lifted to parent

function ProductPage() {
  // State lifted to common parent
  const [filters, setFilters] = useState({ category: '', priceRange: [0, 1000] });
  const [products, setProducts] = useState([]);

  const filtered = useMemo(
    () => products.filter(p => matchesFilters(p, filters)),
    [products, filters]
  );

  return (
    <div className="layout">
      {/* Sidebar reads AND updates filters */}
      <FilterSidebar filters={filters} onChange={setFilters} />
      {/* ProductGrid reads filters (through filtered data) */}
      <ProductGrid products={filtered} />
      {/* ResultCount also reads filtered data */}
      <ResultCount count={filtered.length} />
    </div>
  );
}
```

### 🔹 Common Interview Traps

1. **"Lifting state causes unnecessary re-renders"** — Every state change in the parent re-renders ALL children. Optimize with `React.memo`, or use Context/state managers for surgical updates.
2. **"Prop drilling is fine"** — For 1-2 levels, yes. Beyond that, use Context or composition (slot pattern).
3. **"Why not just use global state for everything?"** — Global state makes components tightly coupled, harder to test, and harder to reuse. Colocate state as close to where it's used as possible.

---

## Question 11: One-Way Data Flow

### 🔹 What
In React, data flows in a single direction: **parent → child** via props. There's no two-way binding (like Angular's `ngModel`). If a child needs to update the parent, it calls a callback function that the parent passed down as a prop.

```
Parent (state) → Child (props)
Child (event) → Parent (callback)
```

### 🔹 Why
One-way data flow makes apps predictable. You can always trace where data came from: follow the props up. With two-way binding, any component can change any model, creating spaghetti data flows that are impossible to debug.

### 🔹 When
**Always.** This isn't optional — it's React's architecture. The question in interviews is whether you understand it deeply enough to explain why React chose this model.

### 🔹 Example

```jsx
// Data DOWN (props), events UP (callbacks)
function TodoApp() {
  const [todos, setTodos] = useState([]);

  const addTodo = (text) => setTodos(prev => [...prev, { id: Date.now(), text, done: false }]);
  const toggleTodo = (id) => setTodos(prev =>
    prev.map(t => t.id === id ? { ...t, done: !t.done } : t)
  );

  return (
    <>
      <AddTodoForm onAdd={addTodo} />        {/* event UP via callback */}
      <TodoList todos={todos} onToggle={toggleTodo} /> {/* data DOWN via props */}
    </>
  );
}

function AddTodoForm({ onAdd }) {
  const [text, setText] = useState('');
  return (
    <form onSubmit={e => { e.preventDefault(); onAdd(text); setText(''); }}>
      <input value={text} onChange={e => setText(e.target.value)} />
      <button>Add</button>
    </form>
  );
}
```

### 🔹 Common Interview Traps

1. **"React has two-way binding"** — No. A controlled input (value + onChange) LOOKS like two-way binding, but it's actually: parent → child (value), child → parent (onChange callback).
2. **"How do children update parents?"** — Through callback functions passed as props. Never by mutating props.

---

## Question 12: Keys in Lists (Deep)

### 🔹 What
`key` is a special prop that tells React's reconciliation algorithm **which items in a list correspond to which items across renders**. It's React's way of identifying elements to minimize DOM mutations.

Without keys (or with index keys), React falls back to comparing by position — which breaks when items are reordered, inserted, or deleted.

### 🔹 Why
Without proper keys, React:
- Can't efficiently reorder DOM nodes (destroys and rebuilds instead).
- Mixes up component state (input values, expanded states get attached to the wrong items).
- Causes subtle bugs that only appear with dynamic lists.

### 🔹 When
**Always use stable, unique IDs as keys.** Database IDs (`order.id`), UUIDs — anything that uniquely identifies the item across renders.

**Never use array index as key** when:
- Items can be reordered (drag-and-drop).
- Items can be inserted/deleted (CRUD lists).
- Items have internal state (inputs, expanded states).

**Index is acceptable ONLY when:**
- The list is static (never changes).
- Items are never reordered.
- Items have no state.

### 🔹 How
During reconciliation, React uses keys to match old and new list items:

```
Old: [key="a", key="b", key="c"]
New: [key="c", key="a", key="b"]

React: "a moved from 0→1, b moved from 1→2, c moved from 2→0"
DOM: reorder existing nodes (fast) instead of recreating
```

Without keys (using index):
```
Old: [index=0:"a", index=1:"b", index=2:"c"]
New: [index=0:"c", index=1:"a", index=2:"b"]

React: "index 0 changed a→c, index 1 changed b→a, index 2 changed c→b"
DOM: update textContent of all three nodes (wrong — state mixup if nodes have internal state)
```

### 🔹 Example

```jsx
// ❌ Bug: index key with stateful items
function TodoList({ todos }) {
  return todos.map((todo, index) => (
    <TodoItem key={index} todo={todo} /> // index shifts when items are deleted
    // Deleting item 0 makes item 1 get index 0 — its state stays, but it now shows different data
  ));
}

// ✅ Correct: stable unique key
function TodoList({ todos }) {
  return todos.map(todo => (
    <TodoItem key={todo.id} todo={todo} />
    // Even if items reorder, React correctly associates each TodoItem with its state
  ));
}

// Using key to FORCE remount (reset state)
function ChatRoom({ roomId }) {
  return <MessageList key={roomId} roomId={roomId} />;
  // When roomId changes, key changes → MessageList unmounts and remounts with fresh state
  // No stale messages from the previous room
}
```

### 🔹 Common Interview Traps

1. **"Index keys are fine for simple lists"** — Only for truly static lists. If items can be added/removed/reordered, index keys cause bugs.
2. **"Keys must be globally unique"** — No. Keys only need to be unique among siblings in the same list.
3. **"Can you use key on non-list elements?"** — Yes. Changing a `key` forces React to destroy and recreate the component (fresh state).
4. **"What happens without a key?"** — React uses index by default and logs a warning. Works for static lists but breaks for dynamic ones.
5. **"Math.random() as key"** — Forces a full remount on every render. Terrible performance and state loss.

---

## Question 13: Synthetic Events

### 🔹 What
React wraps native browser events in **SyntheticEvent** objects — cross-browser wrappers that provide a consistent API regardless of the browser. When you handle `onClick`, you're not getting the native DOM event — you're getting React's SyntheticEvent.

```jsx
<button onClick={(e) => {
  e.preventDefault();     // Works — SyntheticEvent method
  e.stopPropagation();    // Works — SyntheticEvent method
  e.nativeEvent;           // Access the underlying native DOM event
}}>Click</button>
```

### 🔹 Why
Browser events are inconsistent. IE handled events differently from Chrome differently from Firefox. SyntheticEvents normalize this. They also enable React's performance optimizations (event pooling in older versions, event delegation).

### 🔹 When
You work with SyntheticEvents whenever you handle any event in React (`onClick`, `onChange`, `onSubmit`, `onKeyDown`, etc.). Most of the time, you don't need to think about it — SyntheticEvent has the same API as native events.

### 🔹 How
React uses **event delegation** (see next question). It doesn't attach event listeners to individual DOM nodes. Instead, it attaches one listener per event type to the root element. When an event fires, React:
1. Determines which React component is the target.
2. Creates a SyntheticEvent wrapper.
3. Dispatches it through the React tree (not the DOM tree).

Since React 17, events are delegated to the **root DOM container** (not `document`). This improved compatibility with multiple React roots on the same page.

### 🔹 Example

```jsx
function SearchBar({ onSearch }) {
  const [value, setValue] = useState('');

  const handleSubmit = (e) => {
    e.preventDefault();  // SyntheticEvent — prevents form submission
    onSearch(value);
  };

  const handleKeyDown = (e) => {
    if (e.key === 'Escape') {  // SyntheticEvent — consistent key property
      setValue('');
    }
  };

  return (
    <form onSubmit={handleSubmit}>
      <input
        value={value}
        onChange={e => setValue(e.target.value)}
        onKeyDown={handleKeyDown}
      />
    </form>
  );
}
```

### 🔹 Common Interview Traps

1. **"Event pooling still exists"** — Removed in React 17. You can now access event properties asynchronously without calling `e.persist()`.
2. **"React events bubble the same as native events"** — React has its own bubbling through the component tree, which might differ from DOM bubbling (especially with Portals).
3. **"e.stopPropagation() stops native propagation"** — It stops React's synthetic propagation. The native event may still propagate. Use `e.nativeEvent.stopImmediatePropagation()` for native.
4. **"onChange in React = onChange in HTML"** — React's `onChange` fires on every keystroke (like `input` event). HTML's `change` event fires on blur.

---

## Question 14: Event Delegation in React

### 🔹 What
React doesn't attach event listeners to individual DOM elements. Instead, it uses **event delegation** — attaching a single listener (per event type) to the root container. When a user clicks a button, the event bubbles up to the root, and React figures out which component handler to call.

### 🔹 Why
1. **Performance**: 1000 buttons = 1 click listener (not 1000). Less memory, faster setup.
2. **Dynamic elements**: New components added to the DOM automatically "inherit" event handling without attaching new listeners.
3. **Cleanup**: When components unmount, no individual listeners need to be removed.

### 🔹 When
This is automatic — you don't control it. But understanding it matters when:
- Mixing React with non-React code (jQuery plugins, vanilla JS).
- Using `document.addEventListener` alongside React (can interfere with event order).
- Debugging event propagation issues.

### 🔹 How
React 17+ attaches listeners to the **root container** (`<div id="root">`), not `document`. This was a breaking change from React 16 that fixed issues when multiple React apps coexist on a page.

```
DOM:
<div id="root">          ← React attaches ONE click listener here
  <div>
    <button>Click</button>   ← No listener here!
  </div>
</div>

User clicks button → native event bubbles up → root listener catches it →
React determines the target → dispatches SyntheticEvent through React tree
```

### 🔹 Example

```jsx
// Understanding delegation in debugging
function App() {
  // This works even for dynamically added items because
  // React delegates to root — not to individual <li> elements
  const [items, setItems] = useState([]);

  return (
    <ul>
      {items.map(item => (
        <li key={item.id} onClick={() => selectItem(item.id)}>
          {item.name}
        </li>
      ))}
    </ul>
    // Even with 10,000 <li> elements, there's only ONE click listener
  );
}

// Gotcha: mixing React and native event listeners
function DropdownMenu() {
  const [open, setOpen] = useState(false);

  useEffect(() => {
    // This native listener fires before React's delegated handler
    const handleClickOutside = (e) => {
      setOpen(false);
    };
    document.addEventListener('click', handleClickOutside);
    return () => document.removeEventListener('click', handleClickOutside);
  }, []);

  return (
    <div onClick={(e) => {
      e.stopPropagation(); // Stops React propagation, but the native listener on document already fired!
      setOpen(!open);
    }}>
      <button>Toggle</button>
      {open && <Menu />}
    </div>
  );
}
```

### 🔹 Common Interview Traps

1. **"React attaches listeners to document"** — Only in React 16. React 17+ attaches to the root container.
2. **"Each element has its own listener"** — No. Event delegation means one listener per event type at the root.
3. **"stopPropagation prevents all bubbling"** — It stops React's synthetic bubbling. Native listeners attached via `addEventListener()` on ancestor elements may still fire.
4. **"Can I use `addEventListener` in React?"** — Yes, but only for events React doesn't support natively (e.g., `scroll` on specific elements, `resize`). Always clean up in `useEffect` return.

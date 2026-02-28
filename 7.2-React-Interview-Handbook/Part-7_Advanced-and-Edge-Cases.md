# Part 7 — Advanced & Edge Cases

> **Rapid Fire React Interview Handbook — Fullstack Engineer (3-4 YOE)**

---

## Question 55: Portals

### 🔹 What
Portals render a component's output into a DOM node that exists **outside** the parent component's DOM hierarchy. The component's React tree position stays the same (context, event bubbling work normally), but its DOM output appears elsewhere.

```jsx
import { createPortal } from 'react-dom';

function Modal({ children, isOpen }) {
  if (!isOpen) return null;
  return createPortal(
    <div className="modal-overlay">{children}</div>,
    document.getElementById('modal-root') // Renders here in the DOM
  );
}
```

### 🔹 Why
Some UI elements (modals, tooltips, dropdowns) need to escape their parent's:
- **`overflow: hidden`** — a modal inside a scrollable container would be clipped.
- **`z-index` stacking context** — a tooltip inside a `z-index: 1` parent can never appear above a `z-index: 2` sibling.
- **CSS positioning issues** — absolute positioning relative to the wrong parent.

### 🔹 When
Use portals for modals, tooltips, toasts, floating menus — anything that should visually "break out" of its parent DOM hierarchy.

### 🔹 How
Despite rendering to a different DOM node, a portal:
- Still participates in the React tree (context flows through).
- Events still bubble through the React tree (not the DOM tree). A click inside a portal can be caught by React event handlers on ancestors.

### 🔹 Example

```jsx
// Modal component using portal
function Modal({ isOpen, onClose, title, children }) {
  useEffect(() => {
    if (isOpen) {
      document.body.style.overflow = 'hidden'; // Prevent background scroll
    }
    return () => { document.body.style.overflow = ''; };
  }, [isOpen]);

  if (!isOpen) return null;

  return createPortal(
    <div className="modal-backdrop" onClick={onClose}>
      <div className="modal-content" onClick={e => e.stopPropagation()}>
        <header>
          <h2>{title}</h2>
          <button onClick={onClose}>×</button>
        </header>
        <div className="modal-body">{children}</div>
      </div>
    </div>,
    document.getElementById('portal-root')
  );
}

// HTML: <body><div id="root"></div><div id="portal-root"></div></body>
```

### 🔹 Common Interview Traps

1. **"Portals break context"** — No. Context flows through the React tree, not the DOM tree. A portal can access context from its React parent.
2. **"Events don't bubble from portals"** — React events DO bubble through the React tree. A click inside a portal bubbles to React ancestors. Native events bubble through the DOM tree (which is different).
3. **"Portals are for modals only"** — Also for tooltips, dropdown menus, toast notifications, and any floating UI.

---

## Question 56: Error Boundaries

### 🔹 What
Error boundaries catch JavaScript errors during rendering, in lifecycle methods, and in constructors of the whole tree below them. They prevent the entire app from crashing and show a fallback UI instead.

**Important: There's NO hook equivalent.** Error boundaries must be class components (as of React 18). Libraries like `react-error-boundary` provide a simpler API.

### 🔹 Why
Without error boundaries, a single error in any component crashes the ENTIRE app (white screen). Error boundaries provide graceful degradation — the broken component shows a fallback while the rest of the app continues working.

### 🔹 When
Place error boundaries at:
- **Route level** — each page has its own boundary.
- **Feature boundaries** — a broken widget doesn't take down the entire dashboard.
- **Data-dependent components** — components that render external data that might be malformed.

### 🔹 How
Error boundaries catch errors during:
- ✅ Rendering (component function body or return).
- ✅ Lifecycle methods and `useEffect` (errors thrown synchronously in class lifecycle).
- ❌ Event handlers (use try-catch).
- ❌ Async code (promises, setTimeout — use try-catch).
- ❌ Server-side rendering.

### 🔹 Example

```jsx
// Using react-error-boundary (recommended)
import { ErrorBoundary } from 'react-error-boundary';

function ErrorFallback({ error, resetErrorBoundary }) {
  return (
    <div className="error-panel">
      <h2>Something went wrong</h2>
      <pre>{error.message}</pre>
      <button onClick={resetErrorBoundary}>Try Again</button>
    </div>
  );
}

function App() {
  return (
    <ErrorBoundary FallbackComponent={ErrorFallback} onReset={() => window.location.reload()}>
      <Routes>
        <Route path="/" element={<Dashboard />} />
        <Route path="/orders" element={
          <ErrorBoundary FallbackComponent={ErrorFallback}>
            <OrderList />
          </ErrorBoundary>
        } />
      </Routes>
    </ErrorBoundary>
  );
}

// Class-based (manual implementation)
class ErrorBoundary extends React.Component {
  state = { hasError: false, error: null };

  static getDerivedStateFromError(error) {
    return { hasError: true, error };
  }

  componentDidCatch(error, errorInfo) {
    logErrorToService(error, errorInfo); // Send to Sentry/DataDog
  }

  render() {
    if (this.state.hasError) return <ErrorFallback error={this.state.error} />;
    return this.props.children;
  }
}
```

### 🔹 Common Interview Traps

1. **"Error boundaries catch async errors"** — No. They only catch errors during rendering. Use try-catch for event handlers and async code.
2. **"There's a useErrorBoundary hook"** — Not a React built-in. `react-error-boundary` library provides `useErrorBoundary()` which allows you to trigger the boundary from event handlers.
3. **"One error boundary at the top is enough"** — Too coarse. A single error crashes the entire fallback. Use granular boundaries at feature/route level.

---

## Question 57: Context Performance Issues

### 🔹 What
When a context value changes, EVERY component that calls `useContext(ThatContext)` re-renders — regardless of which part of the value they use. `React.memo` does NOT protect against context changes.

### 🔹 Why
Context has no selector mechanism. You can't subscribe to a subset of the context value.

### 🔹 Example

```jsx
// ❌ Problem: changing theme re-renders components that only use user
const AppContext = createContext({ user: null, theme: 'light', locale: 'en' });

function UserName() {
  const { user } = useContext(AppContext);
  // Re-renders when theme OR locale changes — even though it only uses user!
  return <span>{user?.name}</span>;
}

// ✅ Fix 1: Split contexts by update frequency
const UserContext = createContext(null);
const ThemeContext = createContext('light');
const LocaleContext = createContext('en');

// ✅ Fix 2: Use a state manager with selectors (Zustand)
const useStore = create(set => ({
  user: null,
  theme: 'light',
  setTheme: (theme) => set({ theme }),
}));

function UserName() {
  const name = useStore(state => state.user?.name);
  // Only re-renders when user.name changes — surgical precision
}

// ✅ Fix 3: Memoize the value to prevent unnecessary re-renders
function AppProvider({ children }) {
  const [user, setUser] = useState(null);
  const [theme, setTheme] = useState('light');

  const value = useMemo(() => ({ user, theme, setUser, setTheme }), [user, theme]);

  return <AppContext.Provider value={value}>{children}</AppContext.Provider>;
}
```

### 🔹 Common Interview Traps

1. **"React.memo protects against context changes"** — No. Context re-renders bypass memo.
2. **"Context is a state manager"** — No. It's a dependency injection/transport mechanism. Pair it with `useState`/`useReducer` for state, or use Zustand/Jotai for fine-grained subscriptions.

---

## Question 58: Compound Components Pattern

### 🔹 What
A component design pattern where a parent component provides context to its child components, enabling them to communicate without explicit props. The parent and children form a cohesive API.

### 🔹 Why
Compound components give the consumer full control over composition and layout while the parent manages shared state. Think of `<select>` + `<option>` — the select manages the value, options render the choices.

### 🔹 Example

```tsx
// Compound component: Tabs
const TabsContext = createContext<{
  activeTab: string;
  setActiveTab: (tab: string) => void;
} | null>(null);

function Tabs({ children, defaultTab }: { children: React.ReactNode; defaultTab: string }) {
  const [activeTab, setActiveTab] = useState(defaultTab);
  return (
    <TabsContext.Provider value={{ activeTab, setActiveTab }}>
      <div className="tabs">{children}</div>
    </TabsContext.Provider>
  );
}

function TabList({ children }: { children: React.ReactNode }) {
  return <div className="tab-list" role="tablist">{children}</div>;
}

function Tab({ value, children }: { value: string; children: React.ReactNode }) {
  const { activeTab, setActiveTab } = useContext(TabsContext)!;
  return (
    <button
      className={`tab ${activeTab === value ? 'active' : ''}`}
      onClick={() => setActiveTab(value)}
    >{children}</button>
  );
}

function TabPanel({ value, children }: { value: string; children: React.ReactNode }) {
  const { activeTab } = useContext(TabsContext)!;
  return activeTab === value ? <div className="tab-panel">{children}</div> : null;
}

// Usage — clean, declarative API
<Tabs defaultTab="orders">
  <TabList>
    <Tab value="orders">Orders</Tab>
    <Tab value="analytics">Analytics</Tab>
    <Tab value="settings">Settings</Tab>
  </TabList>
  <TabPanel value="orders"><OrderList /></TabPanel>
  <TabPanel value="analytics"><AnalyticsDashboard /></TabPanel>
  <TabPanel value="settings"><SettingsForm /></TabPanel>
</Tabs>
```

### 🔹 Common Interview Traps

1. **"Compound components require Context"** — Context is the most common approach, but you can also use `React.Children.map` + `React.cloneElement` (less flexible, not recommended).
2. **"This is over-engineering"** — For a simple component, yes. For reusable library components (tabs, accordions, menus), it provides the most flexible API.

---

## Question 59: ForwardRef & useImperativeHandle

### 🔹 What
**`forwardRef`** — Lets a parent component pass a `ref` to a child component's internal DOM element. Without forwardRef, refs can't pass through component boundaries.

**`useImperativeHandle`** — Customizes what the parent gets through the ref. Instead of exposing the full DOM element, expose specific methods.

### 🔹 Why
Reusable input components, focus management, animation APIs — parents sometimes need to interact with the child's DOM or methods.

### 🔹 Example

```tsx
// ForwardRef — expose the input DOM element
const SearchInput = forwardRef<HTMLInputElement, SearchInputProps>(
  function SearchInput({ onSearch, ...props }, ref) {
    return (
      <div className="search-wrapper">
        <input ref={ref} {...props} />
        <button onClick={() => onSearch()}>Search</button>
      </div>
    );
  }
);

// Parent can now focus the input
function SearchPage() {
  const inputRef = useRef<HTMLInputElement>(null);
  useEffect(() => { inputRef.current?.focus(); }, []);
  return <SearchInput ref={inputRef} onSearch={handleSearch} />;
}

// useImperativeHandle — expose custom API
const DataGrid = forwardRef<DataGridHandle, DataGridProps>(
  function DataGrid({ data, columns }, ref) {
    const [selectedRows, setSelectedRows] = useState<Set<string>>(new Set());

    useImperativeHandle(ref, () => ({
      selectAll: () => setSelectedRows(new Set(data.map(d => d.id))),
      clearSelection: () => setSelectedRows(new Set()),
      getSelectedRows: () => [...selectedRows],
      scrollToRow: (id: string) => { /* scroll logic */ },
    }), [data, selectedRows]);

    return <table>...</table>;
  }
);

interface DataGridHandle {
  selectAll: () => void;
  clearSelection: () => void;
  getSelectedRows: () => string[];
  scrollToRow: (id: string) => void;
}
```

### 🔹 Common Interview Traps

1. **"forwardRef is always needed for refs"** — Only when passing refs THROUGH a component to a child DOM element. Direct `<div ref={myRef}>` works without forwardRef.
2. **"useImperativeHandle is common"** — It's rare. Most components don't need imperative APIs. Prefer declarative (props) over imperative (refs).
3. **React 19**: `forwardRef` is no longer needed — `ref` is passed as a regular prop.

---

## Question 60: SSR vs CSR (High Level)

### 🔹 What
**CSR (Client-Side Rendering)** — Browser downloads empty HTML + JS bundle → JS renders the UI in the browser. Standard React SPA.

**SSR (Server-Side Rendering)** — Server renders HTML on each request → sends pre-rendered HTML → browser downloads JS → React "hydrates" (attaches event listeners to existing DOM).

**SSG (Static Site Generation)** — Pages are pre-rendered at build time → served as static HTML. Best for content that doesn't change per request.

### 🔹 Why
| Factor | CSR | SSR | SSG |
|--------|-----|-----|-----|
| Initial load | Slow (blank page + JS) | Fast (HTML ready) | Fastest (static file) |
| SEO | Poor (search engines see empty div) | Great (full HTML) | Great |
| Dynamic content | ✅ | ✅ | ❌ (need rebuild) |
| Server cost | None | High (render per request) | Low (CDN) |

### 🔹 When
**CSR:** Internal dashboards, admin panels (no SEO needed, users wait for initial load).
**SSR:** E-commerce product pages, social media (SEO + dynamic data per user).
**SSG:** Blogs, documentation, marketing pages (content changes infrequently).

### 🔹 How — Hydration
Hydration is the process where React takes server-rendered HTML and "activates" it:
1. Server sends pre-rendered HTML → user sees content immediately.
2. Browser downloads React JS bundle.
3. React compares its Virtual DOM with the existing DOM (instead of creating new DOM).
4. React attaches event listeners to existing DOM nodes.
5. The page is now fully interactive.

### 🔹 Common Interview Traps

1. **"Hydration replaces the existing DOM"** — No. It reuses it. If there's a mismatch between server HTML and client render, React logs a warning and may discard the server HTML.
2. **"SSR eliminates the need for client-side JS"** — No. You still need JS for interactivity. SSR only provides the initial HTML.
3. **"Use Next.js for everything"** — Overkill for internal tools with no SEO needs. Plain React (Vite) is simpler.

---

## Question 61: Memory Leaks in React

### 🔹 What
Common sources of memory leaks in React SPAs:
1. **Uncleared timers** (`setInterval` without cleanup).
2. **Unremoved event listeners** (`addEventListener` without removeEventListener).
3. **Uncancelled subscriptions** (WebSocket, EventSource without close).
4. **Stale closures holding references** to large objects.
5. **State updates on unmounted components** (async callback tries to setState after unmount).

### 🔹 How

```jsx
// ❌ Leak: timer not cleared
useEffect(() => {
  setInterval(() => fetchData(), 5000);
  // No cleanup — interval runs forever even after component unmounts
}, []);

// ✅ Fix: cleanup
useEffect(() => {
  const id = setInterval(() => fetchData(), 5000);
  return () => clearInterval(id);
}, []);

// ❌ Leak: event listener not removed
useEffect(() => {
  window.addEventListener('resize', handleResize);
  // No cleanup!
}, []);

// ✅ Fix
useEffect(() => {
  window.addEventListener('resize', handleResize);
  return () => window.removeEventListener('resize', handleResize);
}, []);

// ❌ Leak: state update after unmount
useEffect(() => {
  fetch('/api/data')
    .then(res => res.json())
    .then(data => setData(data)); // If component unmounted, React warns (pre-18)
}, []);

// ✅ Fix: AbortController
useEffect(() => {
  const controller = new AbortController();
  fetch('/api/data', { signal: controller.signal })
    .then(res => res.json())
    .then(data => setData(data))
    .catch(err => { if (err.name !== 'AbortError') console.error(err); });
  return () => controller.abort();
}, []);
```

### 🔹 Common Interview Traps

1. **"React 18 removed the unmounted setState warning"** — Yes, because React doesn't consider it a leak if the state update is ignored. But the async operation still runs — cancel it for performance.
2. **"Memory leaks in SPAs are rare"** — They're extremely common. SPAs stay open for hours. Even small leaks accumulate.
3. **Detecting leaks**: Chrome DevTools → Performance Monitor → JS Heap Size. If it grows steadily without plateauing, you have a leak.

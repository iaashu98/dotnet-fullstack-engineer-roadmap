# Part 8 — Real-World Interview Scenarios

> **Rapid Fire React Interview Handbook — Fullstack Engineer (3-4 YOE)**
> These are situational questions that test your ability to architect, debug, and optimize React applications in production.

---

## Question 62: How to Design a Scalable Dashboard

### 🔹 What
Design a dashboard with: header, sidebar navigation, multiple widget panels (charts, tables, metrics), filters, and real-time updates.

### 🔹 How

**Architecture:**
```
<DashboardLayout>
├── <Header />                         (static — rarely re-renders)
├── <Sidebar />                        (navigation — active route state)
└── <MainContent>
    ├── <FilterBar />                  (filter state colocated here)
    ├── <MetricsRow>                   (4-6 metric cards)
    │   ├── <MetricCard />             (React.memo — only re-renders when metric changes)
    │   └── ...
    ├── <ChartPanel />                 (React.lazy — heavy charting library)
    └── <DataTable />                  (virtualized — react-virtuoso for 1000+ rows)
</DashboardLayout>
```

**Key decisions:**
1. **State management**: React Query for server data (auto-refetch, caching). Local useState for UI state (selected filters, expanded panels).
2. **Code splitting**: Lazy load heavy components (charts, rich editors) per route.
3. **Re-render isolation**: Each widget manages its own data fetch via React Query. Filter changes don't re-render all widgets — only those subscribed to the filtered data.
4. **Layout**: CSS Grid for responsive widget layout. Sidebar collapses on mobile.

```tsx
// Each widget independently fetches its data
function RevenueChart({ dateRange }: { dateRange: DateRange }) {
  const { data, isLoading } = useQuery(
    ['revenue', dateRange],
    () => fetchRevenue(dateRange),
    { staleTime: 5 * 60 * 1000 } // 5 min cache
  );

  if (isLoading) return <ChartSkeleton />;
  return <LineChart data={data} />;
}
```

### 🔹 Common Interview Traps

1. **"One API call for all widgets"** — Tight coupling. If one widget's data shape changes, the single endpoint changes too. Independent fetches = independent lifecycle.
2. **"Redux for everything"** — Overkill. React Query handles server state. Local state handles UI. Redux is only needed for complex cross-cutting client-side state.
3. **"Don't forget loading skeletons"** — Skeletons are better than spinners for dashboards. They prevent layout shift and feel faster.

---

## Question 63: How to Avoid Re-render Storm

### 🔹 What
A "re-render storm" is when a single state change causes dozens or hundreds of components to re-render unnecessarily, causing visible jank.

### 🔹 How — Systematic Diagnosis

**Step 1: Identify** — React DevTools Profiler → Record → Interact → See which components re-rendered and why.

**Step 2: Common causes and fixes:**

| Cause | Fix |
|-------|-----|
| State too high in the tree | Move state down (colocate) |
| Object/array props recreated every render | `useMemo` / `useCallback` |
| Context value is a new object each render | `useMemo` the context value |
| All consumers re-render on context change | Split contexts or use Zustand |
| Unrelated state in same component | Split into smaller components |
| Inline object/function props on memoized child | Stabilize references |

**Step 3: Apply the optimization waterfall:**
1. Colocate state → free, no code complexity.
2. Composition (`children` pattern) → small refactor.
3. `React.memo` on heavy children → moderate effort.
4. `useMemo`/`useCallback` for props → last resort.

### 🔹 Example

```tsx
// BEFORE: Re-render storm — typing in search re-renders the entire page
function App() {
  const [search, setSearch] = useState('');
  const [user, setUser] = useState(null);
  const [notifications, setNotifications] = useState([]);

  return (
    <div>
      <input value={search} onChange={e => setSearch(e.target.value)} />
      <UserProfile user={user} />
      <NotificationList notifications={notifications} />
      <HeavyDataGrid />
      {/* ALL of these re-render on every keystroke */}
    </div>
  );
}

// AFTER: Colocate search state
function SearchInput() {
  const [search, setSearch] = useState('');
  return <input value={search} onChange={e => setSearch(e.target.value)} />;
}

function App() {
  const [user, setUser] = useState(null);
  const [notifications, setNotifications] = useState([]);

  return (
    <div>
      <SearchInput /> {/* Only this re-renders on keystroke */}
      <UserProfile user={user} />
      <NotificationList notifications={notifications} />
      <HeavyDataGrid />
    </div>
  );
}
```

### 🔹 Common Interview Traps

1. **"Just wrap everything in React.memo"** — Doesn't work if props are new references every render. Colocate state first.
2. **"Re-renders are always bad"** — A 0.1ms re-render that produces the same DOM is negligible. Focus on SLOW re-renders, not all re-renders.

---

## Question 64: How to Structure a Large React App

### 🔹 What
Architecture for a 50+ screen app with multiple teams.

### 🔹 How

```
src/
├── app/                      (app-level: routes, providers, global error boundary)
│   ├── App.tsx
│   ├── routes.tsx
│   └── providers.tsx
├── features/                 (feature modules — each is self-contained)
│   ├── orders/
│   │   ├── components/       (UI components for this feature)
│   │   ├── hooks/            (useOrders, useOrderFilters)
│   │   ├── api/              (ordersApi.ts — React Query hooks)
│   │   ├── types/            (Order, OrderStatus)
│   │   ├── utils/            (formatOrderDate, calculateTotal)
│   │   └── index.ts          (public API — only this is imported from outside)
│   ├── auth/
│   ├── settings/
│   └── analytics/
├── shared/                   (cross-feature reusable code)
│   ├── components/           (Button, Modal, DataTable, Spinner)
│   ├── hooks/                (useDebounce, useLocalStorage, useMediaQuery)
│   ├── utils/                (formatCurrency, cn)
│   ├── types/                (ApiResponse, PaginatedResult)
│   └── constants/
├── lib/                      (third-party wrappers: axios instance, React Query config)
└── styles/                   (global styles, theme, design tokens)
```

**Rules:**
- Features never import directly from other features. Cross-feature communication goes through shared state or events.
- `index.ts` barrel exports define the feature's public API.
- Shared components receive data through props — no business logic inside.

### 🔹 Common Interview Traps

1. **"One components folder for everything"** — Doesn't scale beyond 30 components. Feature-based grouping is essential.
2. **"Barrel exports everywhere"** — Can hurt tree-shaking and create circular dependencies. Use them at feature boundaries only.

---

## Question 65: Fixing Infinite Re-render Issue

### 🔹 What
Component re-renders infinitely, causing the browser tab to freeze.

### 🔹 How — Debug Checklist

```tsx
// CAUSE 1: setState in render body (no useEffect)
function Bad() {
  const [count, setCount] = useState(0);
  setCount(count + 1); // ❌ Called during render → triggers re-render → infinite loop
  return <div>{count}</div>;
}

// CAUSE 2: useEffect with missing/wrong deps creating a setState cycle
function Bad() {
  const [data, setData] = useState([]);
  useEffect(() => {
    setData([...data, 'new']); // 'data' changes → effect runs again → infinite loop
  }, [data]); // ❌ data is both read and written
}
// FIX: Use functional update
useEffect(() => {
  setData(prev => [...prev, 'new']);
}, []); // ✅

// CAUSE 3: Object/array as useEffect dependency
function Bad({ config }) {
  useEffect(() => {
    fetchData(config);
  }, [config]); // If config is { page: 1 } created inline, it's new every render
}
// FIX: Destructure to primitives
const { page, sort } = config;
useEffect(() => { fetchData({ page, sort }); }, [page, sort]);

// CAUSE 4: Event handler calling setState unconditionally
<input onChange={e => { setQuery(e.target.value); setResults(search(e.target.value)); }} />
// If search() returns a new array reference every time, and results is a dep elsewhere...
```

### 🔹 Common Interview Traps

1. **"Just add an if-guard"** — Band-aid. Find the root cause (usually a dependency/reference issue).
2. **"How to detect?"** — React DevTools → Components → highlight updates. If a component flashes continuously, it's looping. Console.log in the function body — if it prints infinitely, you have a loop.

---

## Question 66: Handling 1000-Row Table Efficiently

### 🔹 What
Rendering 1000+ rows causes performance issues: slow initial render, sluggish scrolling, high memory usage.

### 🔹 How

**Solution: Virtualization** — Only render rows visible in the viewport (typically 20-30 rows). As the user scrolls, swap out off-screen rows for on-screen ones.

```tsx
// Using react-virtuoso (modern, feature-rich)
import { Virtuoso } from 'react-virtuoso';

function LargeTable({ data }: { data: Order[] }) {
  return (
    <Virtuoso
      data={data}
      itemContent={(index, order) => (
        <tr key={order.id}>
          <td>{order.id}</td>
          <td>{order.customer}</td>
          <td>{order.total}</td>
          <td>{order.status}</td>
        </tr>
      )}
      style={{ height: '600px' }}
    />
  );
}

// Using react-window (lighter, simpler)
import { FixedSizeList } from 'react-window';

function VirtualizedList({ items }: { items: Item[] }) {
  return (
    <FixedSizeList
      height={600}
      width="100%"
      itemCount={items.length}
      itemSize={50}
    >
      {({ index, style }) => (
        <div style={style}>
          {items[index].name}
        </div>
      )}
    </FixedSizeList>
  );
}
```

**Additional optimizations:**
- `React.memo` on row components.
- Stable `key` props (item IDs, not indices).
- Avoid expensive computations per row (memoize formatted values).
- Debounce column sorting/filtering.

### 🔹 Common Interview Traps

1. **"Pagination is always the solution"** — Users sometimes need to see, sort, and filter all data at once. Virtualization handles this without loading indicators.
2. **"Just render all rows"** — 1000 DOM nodes might be fine. 10,000 will be visibly slow. 100,000 will crash the tab.
3. **"CSS display:none hides rows"** — The DOM nodes still exist, consuming memory and slowing queries. Virtualization removes DOM nodes entirely.

---

## Question 67: Designing a Reusable Modal System

### 🔹 What
A production modal system needs: backdrop, close-on-escape, close-on-backdrop-click, focus trapping, scroll locking, animation, and stacking.

### 🔹 How

```tsx
// Modal hook — centralized modal state
function useModal() {
  const [isOpen, setIsOpen] = useState(false);
  const open = useCallback(() => setIsOpen(true), []);
  const close = useCallback(() => setIsOpen(false), []);
  return { isOpen, open, close };
}

// Reusable Modal component
function Modal({ isOpen, onClose, title, children, size = 'md' }: ModalProps) {
  // Close on Escape
  useEffect(() => {
    if (!isOpen) return;
    const handleEsc = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose(); };
    document.addEventListener('keydown', handleEsc);
    return () => document.removeEventListener('keydown', handleEsc);
  }, [isOpen, onClose]);

  // Lock body scroll
  useEffect(() => {
    if (isOpen) document.body.style.overflow = 'hidden';
    return () => { document.body.style.overflow = ''; };
  }, [isOpen]);

  if (!isOpen) return null;

  return createPortal(
    <div className="modal-backdrop" onClick={onClose}>
      <div
        className={`modal-content modal-${size}`}
        onClick={e => e.stopPropagation()}
        role="dialog"
        aria-modal="true"
        aria-labelledby="modal-title"
      >
        <header className="modal-header">
          <h2 id="modal-title">{title}</h2>
          <button onClick={onClose} aria-label="Close">×</button>
        </header>
        <div className="modal-body">{children}</div>
      </div>
    </div>,
    document.getElementById('portal-root')!
  );
}

// Usage
function OrderPage() {
  const deleteModal = useModal();
  const [orderToDelete, setOrderToDelete] = useState<Order | null>(null);

  return (
    <>
      <OrderTable
        onDelete={(order) => { setOrderToDelete(order); deleteModal.open(); }}
      />
      <Modal isOpen={deleteModal.isOpen} onClose={deleteModal.close} title="Confirm Delete">
        <p>Delete order #{orderToDelete?.id}?</p>
        <button onClick={() => { deleteOrder(orderToDelete!.id); deleteModal.close(); }}>
          Confirm
        </button>
      </Modal>
    </>
  );
}
```

### 🔹 Common Interview Traps

1. **"Portals aren't needed for modals"** — They are. Without portals, modals inside scrollable/overflow-hidden containers get clipped.
2. **"Don't forget accessibility"** — `role="dialog"`, `aria-modal`, focus trapping, Escape key handling. Screen readers need these.

---

## Question 68: Handling Auth Token Refresh

### 🔹 What
API returns 401 → refresh the access token using the refresh token → retry the original request — all transparently to the user.

### 🔹 How

```tsx
// Axios interceptor approach
const api = axios.create({ baseURL: '/api' });
let isRefreshing = false;
let failedQueue: Array<{ resolve: Function; reject: Function }> = [];

api.interceptors.response.use(
  response => response,
  async error => {
    const originalRequest = error.config;

    if (error.response?.status === 401 && !originalRequest._retry) {
      if (isRefreshing) {
        // Queue the request — wait for token refresh
        return new Promise((resolve, reject) => {
          failedQueue.push({ resolve, reject });
        }).then(token => {
          originalRequest.headers.Authorization = `Bearer ${token}`;
          return api(originalRequest);
        });
      }

      originalRequest._retry = true;
      isRefreshing = true;

      try {
        const { data } = await axios.post('/api/auth/refresh', {
          refreshToken: getRefreshToken(),
        });
        setAccessToken(data.accessToken);
        api.defaults.headers.common.Authorization = `Bearer ${data.accessToken}`;

        // Resolve all queued requests
        failedQueue.forEach(({ resolve }) => resolve(data.accessToken));
        failedQueue = [];

        return api(originalRequest);
      } catch (refreshError) {
        failedQueue.forEach(({ reject }) => reject(refreshError));
        failedQueue = [];
        logout(); // Redirect to login
        return Promise.reject(refreshError);
      } finally {
        isRefreshing = false;
      }
    }

    return Promise.reject(error);
  }
);
```

### 🔹 Common Interview Traps

1. **"Just redirect to login on 401"** — Terrible UX. Users lose their work. Silently refresh and retry.
2. **"Multiple concurrent 401s"** — Without the queue pattern, each 401 triggers a separate refresh call. The queue ensures only one refresh happens.
3. **"Store tokens in localStorage"** — Vulnerable to XSS. Consider httpOnly cookies for refresh tokens.

---

## Question 69: Debounced Search — Complete Implementation

### 🔹 What
Production-ready search with: debouncing, loading state, error handling, race condition prevention, empty state, and URL sync.

### 🔹 How

```tsx
function SearchPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const initialQuery = searchParams.get('q') || '';

  const [query, setQuery] = useState(initialQuery);
  const debouncedQuery = useDebounce(query, 400);

  const { data: results, isLoading, error } = useQuery(
    ['search', debouncedQuery],
    () => searchApi(debouncedQuery),
    {
      enabled: debouncedQuery.length >= 2,  // Don't search for 1-char queries
      staleTime: 30_000,                     // Cache results for 30s
      keepPreviousData: true,                // Show previous results while loading new
    }
  );

  // Sync debounced query to URL
  useEffect(() => {
    if (debouncedQuery) {
      setSearchParams({ q: debouncedQuery }, { replace: true });
    } else {
      setSearchParams({}, { replace: true });
    }
  }, [debouncedQuery, setSearchParams]);

  return (
    <div>
      <input
        value={query}
        onChange={e => setQuery(e.target.value)}
        placeholder="Search products (min 2 characters)..."
        autoFocus
      />

      {query.length > 0 && query.length < 2 && (
        <p className="hint">Type at least 2 characters</p>
      )}

      {isLoading && <Spinner className="search-loading" />}

      {error && <ErrorBanner message="Search failed. Try again." />}

      {results?.length === 0 && debouncedQuery && !isLoading && (
        <EmptyState message={`No results for "${debouncedQuery}"`} />
      )}

      {results && results.length > 0 && (
        <ResultsList results={results} highlight={debouncedQuery} />
      )}
    </div>
  );
}
```

### 🔹 Common Interview Traps

1. **"Don't forget the minimum query length"** — Searching for "a" returns too many results and wastes API resources.
2. **"keepPreviousData"** — React Query feature that shows the previous results while new ones are loading (smooth UX, no flash of empty state).
3. **"URL sync"** — Users expect to share search URLs. Always reflect the search query in the URL.

---

## Question 70: Improving Lighthouse Performance Score

### 🔹 What
Systematic approach to improving Lighthouse performance score for a React SPA.

### 🔹 How

| Metric | Target | Fix |
|--------|--------|-----|
| **LCP (Largest Contentful Paint)** | < 2.5s | Code split, preload critical assets, SSR/SSG for above-fold content |
| **FID (First Input Delay)** | < 100ms | Break long tasks, use `startTransition`, minimize main thread blocking |
| **CLS (Cumulative Layout Shift)** | < 0.1 | Set explicit dimensions for images/ads, skeleton loading, reserve space |
| **TTI (Time to Interactive)** | < 3.8s | Reduce bundle size, tree-shake, lazy load below-fold components |

**Bundle optimization:**
```bash
# Analyze bundle
npx vite-bundle-visualizer

# Common findings:
# - moment.js → switch to day.js (70KB → 2KB)
# - lodash (full) → import individual functions
# - Unused dependencies → remove
# - Large charting library → lazy load
```

**Code-level optimizations:**
```tsx
// Lazy load heavy components
const Chart = React.lazy(() => import('./components/Chart'));
const RichEditor = React.lazy(() => import('./components/RichEditor'));

// Preload critical images
<link rel="preload" href="/hero-image.webp" as="image" />

// Use CSS containment for complex layouts
.widget { contain: content; }

// Defer non-critical analytics
useEffect(() => {
  const timer = setTimeout(() => loadAnalytics(), 3000);
  return () => clearTimeout(timer);
}, []);
```

### 🔹 Common Interview Traps

1. **"Lighthouse dev score = production score"** — Dev mode is 2-5x slower. Always run Lighthouse on a production build.
2. **"Just code split everything"** — Over-splitting creates too many HTTP requests. Split at route boundaries and heavy component boundaries.
3. **"Images don't matter"** — Unoptimized images are the #1 cause of low LCP. Use WebP/AVIF, lazy load below-fold images, set explicit dimensions.

---

## Question 71: Migrating from Redux to Modern Patterns

### 🔹 What
Gradually replace Redux with modern alternatives without a big-bang rewrite.

### 🔹 How

**Step 1: Identify state categories:**
- Server state (API data) → React Query / SWR
- UI state (modals, tabs, filters) → Local useState
- Client state shared across components → Zustand / Jotai
- Only truly complex, cross-cutting state → Keep in Redux (or replace)

**Step 2: Migrate server state first (biggest win):**
```tsx
// BEFORE: Redux
dispatch(fetchOrders());
const orders = useSelector(selectOrders);
const isLoading = useSelector(selectOrdersLoading);

// AFTER: React Query
const { data: orders, isLoading } = useQuery(['orders'], fetchOrders);
// Automatic caching, refetching, stale-while-revalidate, and more
```

**Step 3: Replace client state:**
```tsx
// BEFORE: Redux slice for sidebar state
const isSidebarOpen = useSelector(selectSidebarOpen);
dispatch(toggleSidebar());

// AFTER: Zustand — minimal, no boilerplate
const useStore = create(set => ({
  sidebarOpen: false,
  toggleSidebar: () => set(s => ({ sidebarOpen: !s.sidebarOpen })),
}));
const isSidebarOpen = useStore(s => s.sidebarOpen);
```

### 🔹 Common Interview Traps

1. **"Redux is dead"** — No. Redux Toolkit is excellent for complex client-side state. But most apps over-used Redux for server state, which React Query handles much better.
2. **"Migrate everything at once"** — Risky. Migrate incrementally: one feature at a time. Old Redux and new React Query can coexist.
3. **"Zustand is just a simpler Redux"** — Conceptually similar but fundamentally different. Zustand uses subscriptions with selectors for surgical re-renders. Redux re-renders all `useSelector` consumers when the store changes (without Reselect).

---

## Question 72: React in Microfrontend Architecture (High Level)

### 🔹 What
Microfrontends split a large frontend into independently deployable applications, each owned by a different team. Each microfrontend can use its own framework, deploy independently, and communicate through contracts.

### 🔹 How

**Approaches:**
1. **Module Federation (Webpack 5)** — Runtime composition. Apps load remote modules dynamically. Most popular for React microfrontends.
2. **Single-SPA** — Orchestrates multiple framework apps on one page.
3. **iframe** — Complete isolation but poor UX (no shared state, double scrollbars).
4. **Build-time composition** — NPM packages. Simple but requires coordinated deploys.

**Key challenges:**
- Shared state: Use events (CustomEvent) or a shared state library. Don't share React context across microfrontends.
- Styling isolation: CSS Modules, Shadow DOM, or naming conventions (BEM with team prefix).
- Shared dependencies: Module Federation can share React, preventing multiple copies.
- Routing: One app owns routing, others register their routes.

### 🔹 Common Interview Traps

1. **"Microfrontends are always the answer for large teams"** — Significant complexity cost. Only justified when teams need independent deployment cycles AND separate technology choices.
2. **"Just use a monorepo"** — A monorepo with code splitting gives many benefits of microfrontends without the runtime complexity. Consider it first.
3. **"You need microfrontends for 5 developers"** — Overkill. Microfrontends make sense for 30+ developers across multiple teams. For smaller teams, a well-structured monolith is simpler and faster.

# Part 5 — Forms & API Integration

> **Rapid Fire React Interview Handbook — Fullstack Engineer (3-4 YOE)**

---

## Question 40: Handling Forms in React

### 🔹 What
React forms are controlled by state. Every input maps to state, every change event updates state, and the form reads state for its values. This is the **controlled component pattern**.

### 🔹 Why
Controlled forms let you:
- Validate on every keystroke.
- Conditionally disable buttons based on form validity.
- Transform input values (mask, format).
- Submit with the exact data you have in state — no DOM reading needed.

### 🔹 When
**Controlled (most forms):** Login, signup, checkout, settings — anywhere you need real-time validation or conditional UI.

**Uncontrolled (`useRef` / FormData):** File inputs, third-party integrations, simple forms where on-submit validation is enough.

**Form libraries (complex forms):** React Hook Form or Formik for deeply nested forms, dynamic field arrays, complex validation schemas.

### 🔹 Example

```tsx
// Simple controlled form
function LoginForm({ onLogin }: { onLogin: (email: string, password: string) => void }) {
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});

  const validate = () => {
    const newErrors: Record<string, string> = {};
    if (!email.includes('@')) newErrors.email = 'Invalid email';
    if (password.length < 8) newErrors.password = 'Min 8 characters';
    setErrors(newErrors);
    return Object.keys(newErrors).length === 0;
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    if (validate()) onLogin(email, password);
  };

  return (
    <form onSubmit={handleSubmit}>
      <label>
        Email
        <input value={email} onChange={e => setEmail(e.target.value)} />
        {errors.email && <span className="error">{errors.email}</span>}
      </label>
      <label>
        Password
        <input type="password" value={password} onChange={e => setPassword(e.target.value)} />
        {errors.password && <span className="error">{errors.password}</span>}
      </label>
      <button disabled={!email || !password}>Log In</button>
    </form>
  );
}

// Modern approach using FormData (uncontrolled, less state)
function SimpleForm() {
  const handleSubmit = (e: React.FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const formData = new FormData(e.currentTarget);
    const data = Object.fromEntries(formData);
    submitToApi(data);
  };

  return (
    <form onSubmit={handleSubmit}>
      <input name="email" type="email" required />
      <input name="password" type="password" required />
      <button>Submit</button>
    </form>
  );
}
```

### 🔹 Common Interview Traps

1. **"e.preventDefault() isn't needed in React"** — Wrong. Without it, the browser submits the form and reloads the page.
2. **"One state per form, not per field"** — For complex forms, use a single object state or `useReducer` to avoid many `useState` calls.
3. **"React Hook Form is always better"** — For simple forms (login, search), plain useState is simpler and sufficient. RHF shines with complex, deeply nested forms with dynamic fields.

---

## Question 41: Debounced Search

### 🔹 What
Debouncing delays a function call until a period of inactivity. For search, it means: wait until the user stops typing for 300ms, then fire the API call. Without debouncing, every keystroke fires an API call.

### 🔹 Why
Typing "react hooks" = 11 keystrokes = 11 API calls without debouncing. Debouncing reduces it to 1-2 calls. Saves bandwidth, reduces server load, prevents UI flickering.

### 🔹 Example

```tsx
// Custom useDebounce hook
function useDebounce<T>(value: T, delay = 300): T {
  const [debounced, setDebounced] = useState(value);

  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), delay);
    return () => clearTimeout(timer);
  }, [value, delay]);

  return debounced;
}

// Usage in search
function SearchBar() {
  const [query, setQuery] = useState('');
  const debouncedQuery = useDebounce(query, 500);
  const [results, setResults] = useState([]);
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    if (!debouncedQuery) { setResults([]); return; }

    const controller = new AbortController();
    setLoading(true);

    fetch(`/api/search?q=${encodeURIComponent(debouncedQuery)}`, {
      signal: controller.signal,
    })
      .then(res => res.json())
      .then(data => { setResults(data); setLoading(false); })
      .catch(err => {
        if (err.name !== 'AbortError') setLoading(false);
      });

    return () => controller.abort();
  }, [debouncedQuery]);

  return (
    <div>
      <input
        value={query}
        onChange={e => setQuery(e.target.value)}
        placeholder="Search products..."
      />
      {loading && <Spinner />}
      <ResultsList results={results} />
    </div>
  );
}
```

### 🔹 Common Interview Traps

1. **"Debounce vs throttle"** — Debounce waits for inactivity. Throttle fires at most once per interval. For search: debounce. For scroll/resize handlers: throttle.
2. **"Debounce the API call, not the state"** — Debounce the QUERY value, not the input update. The input should remain responsive (instant `setQuery`). Only the API call waits.
3. **"Race conditions"** — Without AbortController, a slow response from query "re" could arrive after a fast response from "react", overwriting correct results with stale ones.

---

## Question 42: Loading States & Error Handling

### 🔹 What
Every async operation has three states: loading, success, error. Your UI must handle all three.

### 🔹 Why
Users see broken UIs, empty pages, or stale data when loading/error states aren't handled. A professional app shows:
- Loading indicator during data fetch.
- Error message with retry option on failure.
- Empty state for zero results.

### 🔹 Example

```tsx
// State machine approach — cleanest
type AsyncState<T> =
  | { status: 'idle' }
  | { status: 'loading' }
  | { status: 'success'; data: T }
  | { status: 'error'; error: string };

function useAsync<T>(asyncFn: () => Promise<T>, deps: any[] = []) {
  const [state, setState] = useState<AsyncState<T>>({ status: 'idle' });

  useEffect(() => {
    const controller = new AbortController();
    setState({ status: 'loading' });

    asyncFn()
      .then(data => {
        if (!controller.signal.aborted) setState({ status: 'success', data });
      })
      .catch(err => {
        if (!controller.signal.aborted) setState({ status: 'error', error: err.message });
      });

    return () => controller.abort();
  }, deps);

  return state;
}

// Usage
function OrderPage({ orderId }: { orderId: string }) {
  const state = useAsync(() => fetchOrder(orderId), [orderId]);

  switch (state.status) {
    case 'idle':
    case 'loading':
      return <Skeleton />;
    case 'error':
      return <ErrorBanner message={state.error} onRetry={() => window.location.reload()} />;
    case 'success':
      return <OrderDetail order={state.data} />;
  }
}
```

### 🔹 Common Interview Traps

1. **"Boolean flags for loading/error"** — `{ isLoading, isError, data }` allows impossible states (loading AND error simultaneously). Use a discriminated union (status: 'loading' | 'error' | 'success').
2. **"Showing old data during refetch"** — Sometimes desirable (show stale data with loading indicator). React Query handles this with `isFetching` + `data`.

---

## Question 43: AbortController & Race Conditions

### 🔹 What
**AbortController** cancels in-flight fetch requests. Essential for preventing race conditions where a slower response from an old request overwrites the result of a newer request.

**Race condition example:**
1. User types "re" → fetch starts for "re".
2. User types "react" → fetch starts for "react".
3. "react" response arrives first → shows correct results.
4. "re" response arrives SECOND (slow server) → overwrites correct results with stale data.

### 🔹 Why
Without AbortController:
- Wasted bandwidth (abandoned requests still complete).
- Stale data (old responses overwrite new).
- Memory leaks (state updates on unmounted components).

### 🔹 Example

```tsx
// AbortController in useEffect
useEffect(() => {
  const controller = new AbortController();

  fetch(`/api/users/${userId}`, { signal: controller.signal })
    .then(res => res.json())
    .then(data => setUser(data))
    .catch(err => {
      if (err.name !== 'AbortError') {
        setError(err.message);
      }
      // AbortError is expected — user navigated away or deps changed
    });

  return () => controller.abort();
}, [userId]);

// Without AbortController — boolean flag approach (less robust)
useEffect(() => {
  let cancelled = false;

  fetchUser(userId).then(data => {
    if (!cancelled) setUser(data); // Only update if still valid
  });

  return () => { cancelled = true; };
}, [userId]);
```

### 🔹 Common Interview Traps

1. **"AbortError means something went wrong"** — No. It's expected when aborting. Always check `err.name !== 'AbortError'` before treating it as an error.
2. **"Abort prevents the server from doing work"** — Abort cancels the client-side fetch. The server may still process the request. It prevents the response from being consumed.

---

## Question 44: Optimistic UI Updates

### 🔹 What
Update the UI immediately (before the server responds), then reconcile if the server call fails. The UI feels instant instead of waiting 200-500ms for the server.

### 🔹 When
Use for actions where:
- Success is highly likely (like/unlike, add to cart, toggle).
- The action can be easily reversed on failure.
- Instant feedback improves UX.

### 🔹 Example

```tsx
function TodoItem({ todo, onToggle }: { todo: Todo; onToggle: (id: string) => Promise<void> }) {
  const [optimisticDone, setOptimisticDone] = useState(todo.done);
  const [isPending, setIsPending] = useState(false);

  const handleToggle = async () => {
    const previousValue = optimisticDone;
    setOptimisticDone(!optimisticDone);  // Optimistic update — instant
    setIsPending(true);

    try {
      await onToggle(todo.id);           // Server call
    } catch {
      setOptimisticDone(previousValue);  // Rollback on failure
      toast.error('Failed to update. Please try again.');
    } finally {
      setIsPending(false);
    }
  };

  return (
    <li style={{ opacity: isPending ? 0.7 : 1 }}>
      <input type="checkbox" checked={optimisticDone} onChange={handleToggle} />
      {todo.text}
    </li>
  );
}
```

### 🔹 Common Interview Traps

1. **"Optimistic updates for everything"** — Only for high-confidence actions. Don't optimistically update a payment or order placement.
2. **"What if the rollback confuses users?"** — Show a toast or error message so they understand the revert.

---

## Question 45: Infinite Scrolling Pattern

### 🔹 What
Load more data as the user scrolls to the bottom of a list. Uses `IntersectionObserver` to detect when a sentinel element enters the viewport.

### 🔹 Example

```tsx
function useInfiniteScroll(loadMore: () => void, hasMore: boolean) {
  const sentinelRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!hasMore) return;

    const observer = new IntersectionObserver(
      ([entry]) => { if (entry.isIntersecting) loadMore(); },
      { threshold: 0.1 }
    );

    const sentinel = sentinelRef.current;
    if (sentinel) observer.observe(sentinel);

    return () => { if (sentinel) observer.unobserve(sentinel); };
  }, [loadMore, hasMore]);

  return sentinelRef;
}

// Usage
function OrderFeed() {
  const [orders, setOrders] = useState<Order[]>([]);
  const [page, setPage] = useState(1);
  const [hasMore, setHasMore] = useState(true);
  const [loading, setLoading] = useState(false);

  const loadMore = useCallback(async () => {
    if (loading) return;
    setLoading(true);
    const newOrders = await fetchOrders(page);
    setOrders(prev => [...prev, ...newOrders]);
    setPage(p => p + 1);
    setHasMore(newOrders.length === 20); // Assuming page size of 20
    setLoading(false);
  }, [page, loading]);

  const sentinelRef = useInfiniteScroll(loadMore, hasMore);

  return (
    <div>
      {orders.map(o => <OrderCard key={o.id} order={o} />)}
      {loading && <Spinner />}
      <div ref={sentinelRef} /> {/* Invisible sentinel element */}
    </div>
  );
}
```

### 🔹 Common Interview Traps

1. **"Why IntersectionObserver over scroll events?"** — `IntersectionObserver` is async, non-blocking, and more performant. Scroll events fire on every pixel, need throttling, and run on the main thread.
2. **"Duplicate items when loading"** — Guard with a `loading` flag. Or deduplicate: `setOrders(prev => [...new Map([...prev, ...newOrders].map(o => [o.id, o])).values()])`.
3. **"Virtualization for very long lists"** — For 10,000+ items, infinite scroll alone isn't enough. Use windowing (react-window, react-virtuoso) to only render visible items.

---

## Question 46: Pagination Pattern

### 🔹 What
Load data in fixed-size pages with next/previous controls. Unlike infinite scroll, the user explicitly navigates between pages.

### 🔹 Example

```tsx
function usePagination<T>(fetchFn: (page: number) => Promise<{ items: T[]; total: number }>) {
  const [page, setPage] = useState(1);
  const [data, setData] = useState<T[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(true);
  const pageSize = 20;

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);

    fetchFn(page)
      .then(result => {
        if (!controller.signal.aborted) {
          setData(result.items);
          setTotal(result.total);
          setLoading(false);
        }
      });

    return () => controller.abort();
  }, [page, fetchFn]);

  const totalPages = Math.ceil(total / pageSize);

  return {
    data, loading, page, totalPages,
    goToPage: setPage,
    nextPage: () => setPage(p => Math.min(p + 1, totalPages)),
    prevPage: () => setPage(p => Math.max(p - 1, 1)),
  };
}

// Sync page with URL for bookmarkability
function OrderListPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const page = parseInt(searchParams.get('page') || '1', 10);

  const { data, loading, totalPages } = usePagination(
    useCallback((p: number) => fetchOrders(p), [])
  );

  const goToPage = (p: number) => setSearchParams({ page: p.toString() });

  return (
    <div>
      {loading ? <Skeleton /> : <OrderTable orders={data} />}
      <Pagination current={page} total={totalPages} onChange={goToPage} />
    </div>
  );
}
```

### 🔹 Common Interview Traps

1. **"Pagination vs infinite scroll"** — Pagination for data tables (users expect to navigate to specific pages). Infinite scroll for feeds (social media, news).
2. **"Keep page in URL"** — Always sync page state with URL params (`useSearchParams`). Users expect to bookmark page 3 and share the link.

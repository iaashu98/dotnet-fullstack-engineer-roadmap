# React Interview Handbook — Part 5

# 5. API Handling & Async Flows

> **What interviewers are actually testing:** Can you handle the messy reality of network requests — loading states, errors, race conditions, cancellation, retries? Do you know how to structure API calls in a React app without scattering `fetch` calls everywhere?

---

## 5.1 Axios in React — Setup and Patterns

### Centralized Axios Instance

Never scatter raw `axios.get()` calls across components. Create a configured instance:

```jsx
// api/client.js
import axios from 'axios';

const apiClient = axios.create({
  baseURL: process.env.REACT_APP_API_URL || 'https://api.example.com',
  timeout: 10000,
  headers: {
    'Content-Type': 'application/json',
  },
});

// Request interceptor — attach auth token
apiClient.interceptors.request.use(
  (config) => {
    const token = localStorage.getItem('accessToken');
    if (token) {
      config.headers.Authorization = `Bearer ${token}`;
    }
    return config;
  },
  (error) => Promise.reject(error)
);

// Response interceptor — handle 401, transform errors
apiClient.interceptors.response.use(
  (response) => response,
  (error) => {
    if (error.response?.status === 401) {
      // Token expired — redirect to login or refresh token
      localStorage.removeItem('accessToken');
      window.location.href = '/login';
    }

    // Normalize error shape
    const message = error.response?.data?.message
      || error.message
      || 'Something went wrong';

    return Promise.reject(new Error(message));
  }
);

export default apiClient;
```

### Service Layer Pattern

```jsx
// api/services/userService.js
import apiClient from '../client';

export const userService = {
  getAll: (params) => apiClient.get('/users', { params }),
  getById: (id) => apiClient.get(`/users/${id}`),
  create: (data) => apiClient.post('/users', data),
  update: (id, data) => apiClient.put(`/users/${id}`, data),
  delete: (id) => apiClient.delete(`/users/${id}`),
  search: (query, page = 1) => apiClient.get('/users/search', {
    params: { q: query, page, limit: 20 },
  }),
};

// Usage in components or hooks
const { data } = await userService.getAll({ role: 'admin', page: 1 });
```

**Why this structure matters in interviews:** It shows you think about **separation of concerns**. Components don't know about endpoint URLs. The API layer is testable and swappable. Interceptors handle cross-cutting concerns (auth, error normalization) in one place.

---

## 5.2 Data Fetching Patterns

### Pattern 1: Custom Hook with Loading/Error States

```jsx
const useUsers = (filters) => {
  const [users, setUsers] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setError(null);

    userService.getAll(filters)
      .then(response => {
        if (!cancelled) {
          setUsers(response.data);
          setLoading(false);
        }
      })
      .catch(err => {
        if (!cancelled) {
          setError(err.message);
          setLoading(false);
        }
      });

    return () => { cancelled = true; };
  }, [filters]);

  return { users, loading, error };
};
```

### Pattern 2: With AbortController (Better)

```jsx
const useUsers = (filters) => {
  const [state, dispatch] = useReducer(fetchReducer, {
    data: [],
    status: 'idle',
    error: null,
  });

  useEffect(() => {
    const controller = new AbortController();
    dispatch({ type: 'FETCH_START' });

    userService.getAll({ ...filters, signal: controller.signal })
      .then(response => {
        dispatch({ type: 'FETCH_SUCCESS', payload: response.data });
      })
      .catch(err => {
        if (!axios.isCancel(err)) {
          dispatch({ type: 'FETCH_ERROR', payload: err.message });
        }
      });

    return () => controller.abort();
  }, [filters]);

  return state;
};
```

### Pattern 3: Generic Reusable Fetch Hook

```jsx
const useFetch = (fetchFn, deps = []) => {
  const [state, dispatch] = useReducer(fetchReducer, {
    data: null,
    status: 'idle',
    error: null,
  });

  const stableRef = useRef(fetchFn);
  stableRef.current = fetchFn;

  useEffect(() => {
    const controller = new AbortController();
    dispatch({ type: 'FETCH_START' });

    stableRef.current(controller.signal)
      .then(response => {
        dispatch({ type: 'FETCH_SUCCESS', payload: response.data });
      })
      .catch(err => {
        if (!axios.isCancel(err)) {
          dispatch({ type: 'FETCH_ERROR', payload: err.message });
        }
      });

    return () => controller.abort();
  }, deps);

  return state;
};

// Usage
const UserProfile = ({ userId }) => {
  const { data: user, status, error } = useFetch(
    (signal) => userService.getById(userId, { signal }),
    [userId]
  );

  if (status === 'loading') return <Skeleton />;
  if (status === 'error') return <ErrorBanner message={error} />;
  if (!user) return null;
  return <ProfileCard user={user} />;
};
```

---

## 5.3 Race Conditions — The Silent Bug

### The Problem

```jsx
// User clicks "User A" → request starts
// User clicks "User B" → request starts (User A request still in flight)
// User A response arrives AFTER User B response
// UI shows User A's data, but the selected user is User B
```

This is a **race condition** — the last response wins, not the last request.

### Solution 1: Boolean Flag (Simple)

```jsx
useEffect(() => {
  let isStale = false;

  userService.getById(userId).then(response => {
    if (!isStale) setUser(response.data);
  });

  return () => { isStale = true; };
}, [userId]);
```

### Solution 2: AbortController (Better — actually cancels the request)

```jsx
useEffect(() => {
  const controller = new AbortController();

  userService.getById(userId, { signal: controller.signal })
    .then(response => setUser(response.data))
    .catch(err => {
      if (!axios.isCancel(err)) setError(err.message);
    });

  return () => controller.abort();
}, [userId]);
```

### Solution 3: Request ID (Most Robust)

```jsx
const useLatestRequest = (fetchFn, deps) => {
  const [data, setData] = useState(null);
  const requestIdRef = useRef(0);

  useEffect(() => {
    const currentRequestId = ++requestIdRef.current;

    fetchFn().then(response => {
      // Only update if this is still the latest request
      if (currentRequestId === requestIdRef.current) {
        setData(response.data);
      }
    });
  }, deps);

  return data;
};
```

**Interview tip:** When asked "How do you handle race conditions in React?", mention all three approaches: boolean flag (simplest), AbortController (actually cancels the HTTP request, saving bandwidth), and request ID (works when you can't abort). Then say which you prefer: "In production, I use AbortController because it actually cancels the in-flight request — the boolean flag still lets the request complete and wastes bandwidth."

---

## 5.4 Error Handling Patterns

### Error Boundaries (for Render Errors)

Error boundaries catch errors **during rendering**, not in event handlers or async code.

```jsx
// ErrorBoundary.jsx — still requires a class component (no hook equivalent)
import { Component } from 'react';

class ErrorBoundary extends Component {
  constructor(props) {
    super(props);
    this.state = { hasError: false, error: null };
  }

  static getDerivedStateFromError(error) {
    return { hasError: true, error };
  }

  componentDidCatch(error, errorInfo) {
    // Log to error tracking service
    console.error('Error caught by boundary:', error, errorInfo);
    // In production: Sentry.captureException(error, { extra: errorInfo });
  }

  render() {
    if (this.state.hasError) {
      return this.props.fallback || (
        <div className="error-fallback">
          <h2>Something went wrong</h2>
          <button onClick={() => this.setState({ hasError: false })}>
            Try again
          </button>
        </div>
      );
    }
    return this.props.children;
  }
}
```

```jsx
// Usage — wrap around sections of your app, not the entire app
const Dashboard = () => {
  return (
    <div>
      <ErrorBoundary fallback={<p>Chart failed to load</p>}>
        <RevenueChart />
      </ErrorBoundary>
      <ErrorBoundary fallback={<p>Table failed to load</p>}>
        <UserActivityTable />
      </ErrorBoundary>
    </div>
  );
};
// If RevenueChart throws, only the chart shows the fallback.
// UserActivityTable still works.
```

**Interview note:** Error boundaries are the one place where you still need a class component (React doesn't have a hook-based equivalent yet). But you write it once and use it everywhere. Wrap it as a utility component.

### API Error Handling in Event Handlers

Error boundaries don't catch errors in event handlers. Handle those explicitly:

```jsx
const CreateUserForm = () => {
  const [error, setError] = useState(null);
  const [submitting, setSubmitting] = useState(false);

  const handleSubmit = async (formData) => {
    setSubmitting(true);
    setError(null);

    try {
      await userService.create(formData);
      toast.success('User created successfully');
    } catch (err) {
      // err.message is already normalized by our interceptor
      setError(err.message);

      // Don't show generic messages for known error codes
      if (err.message.includes('duplicate')) {
        setError('A user with this email already exists.');
      }
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <form onSubmit={handleSubmit}>
      {error && <div className="error-banner">{error}</div>}
      {/* form fields */}
      <button disabled={submitting}>
        {submitting ? 'Creating...' : 'Create User'}
      </button>
    </form>
  );
};
```

### Retry Pattern

```jsx
const useRetry = (fetchFn, deps, { maxRetries = 3, delay = 1000 } = {}) => {
  const [state, dispatch] = useReducer(fetchReducer, {
    data: null,
    status: 'idle',
    error: null,
  });
  const [retryCount, setRetryCount] = useState(0);

  useEffect(() => {
    const controller = new AbortController();
    dispatch({ type: 'FETCH_START' });

    const attempt = async (retriesLeft) => {
      try {
        const response = await fetchFn(controller.signal);
        dispatch({ type: 'FETCH_SUCCESS', payload: response.data });
      } catch (err) {
        if (axios.isCancel(err)) return;
        if (retriesLeft > 0) {
          await new Promise(r => setTimeout(r, delay));
          return attempt(retriesLeft - 1);
        }
        dispatch({ type: 'FETCH_ERROR', payload: err.message });
      }
    };

    attempt(maxRetries);
    return () => controller.abort();
  }, [...deps, retryCount]);

  const retry = () => setRetryCount(c => c + 1);

  return { ...state, retry };
};
```

---

## 5.5 Loading States — Which Pattern for Which Scenario

### Individual Loading State

```jsx
// Simple — one request per component
const UserProfile = ({ userId }) => {
  const { data, status } = useFetch(
    (signal) => userService.getById(userId, { signal }),
    [userId]
  );

  if (status === 'loading') return <ProfileSkeleton />;
  return <ProfileCard user={data} />;
};
```

### Parallel Loading with Independent States

```jsx
// Dashboard with multiple independent data sources
const Dashboard = () => {
  const { data: metrics, status: metricsStatus } = useFetch(
    (signal) => dashboardService.getMetrics({ signal }), []
  );
  const { data: recentOrders, status: ordersStatus } = useFetch(
    (signal) => orderService.getRecent({ signal }), []
  );
  const { data: alerts, status: alertsStatus } = useFetch(
    (signal) => alertService.getActive({ signal }), []
  );

  return (
    <div className="dashboard">
      {metricsStatus === 'loading' ? <MetricsSkeleton /> : <MetricsGrid data={metrics} />}
      {ordersStatus === 'loading' ? <TableSkeleton /> : <OrdersTable orders={recentOrders} />}
      {alertsStatus === 'loading' ? <AlertsSkeleton /> : <AlertsList alerts={alerts} />}
    </div>
  );
};
```

**Why individual loading states?** Each section loads independently. The user sees the dashboard populate progressively. This is better UX than a single full-page spinner.

### Skeleton Screens vs Spinners

```jsx
// ❌ Generic spinner — tells user nothing about what's coming
if (loading) return <Spinner />;

// ✅ Skeleton screen — shows the structure of what's loading
if (loading) return (
  <div className="user-card skeleton">
    <div className="skeleton-avatar" />
    <div className="skeleton-line" style={{ width: '60%' }} />
    <div className="skeleton-line" style={{ width: '40%' }} />
  </div>
);
```

**Performance insight:** Skeleton screens reduce perceived loading time because users see the layout immediately. Spinners create a "waiting" mental state. For critical paths (initial page load, dashboard), always use skeletons.

---

## 5.6 Optimistic Updates

Update the UI immediately, then reconcile with the server:

```jsx
const TodoList = () => {
  const [todos, setTodos] = useState([]);

  const handleToggle = async (todoId) => {
    // Optimistic update — instant UI feedback
    setTodos(prev =>
      prev.map(todo =>
        todo.id === todoId ? { ...todo, completed: !todo.completed } : todo
      )
    );

    try {
      await todoService.toggle(todoId);
    } catch (err) {
      // Rollback on failure
      setTodos(prev =>
        prev.map(todo =>
          todo.id === todoId ? { ...todo, completed: !todo.completed } : todo
        )
      );
      toast.error('Failed to update todo');
    }
  };

  const handleDelete = async (todoId) => {
    // Save for rollback
    const previousTodos = todos;

    // Optimistic removal
    setTodos(prev => prev.filter(t => t.id !== todoId));

    try {
      await todoService.delete(todoId);
    } catch (err) {
      // Rollback entire list
      setTodos(previousTodos);
      toast.error('Failed to delete todo');
    }
  };

  return (
    <ul>
      {todos.map(todo => (
        <li key={todo.id}>
          <input
            type="checkbox"
            checked={todo.completed}
            onChange={() => handleToggle(todo.id)}
          />
          <span>{todo.text}</span>
          <button onClick={() => handleDelete(todo.id)}>×</button>
        </li>
      ))}
    </ul>
  );
};
```

**When to use optimistic updates:**
- Low-risk actions (toggle, like, mark as read)
- Fast perceived performance is critical
- Failure is rare and rollback is simple

**When NOT to use:**
- Financial transactions
- Actions that affect other users
- Complex state where rollback is difficult

---

## Follow-Up Interview Questions

1. **"How do you cancel in-flight requests when a component unmounts?"**
   Use `AbortController`. Create one in the `useEffect`, pass its `signal` to the fetch/axios call, and call `controller.abort()` in the cleanup. With Axios, use `axios.isCancel(err)` to distinguish cancellation from real errors.

2. **"How would you implement a global error handler for API calls?"**
   Axios interceptors on the response. Catch specific status codes (401 → redirect to login, 403 → show permission denied, 500 → show generic error toast). Normalize error messages into a consistent shape. Let component-level handlers override for specific cases.

3. **"What's the difference between error boundaries and try-catch in event handlers?"**
   Error boundaries catch errors during rendering (in the component tree, like a thrown error in JSX). They can't catch errors in event handlers, async code, or server-side rendering. For API errors in event handlers, you use try-catch. Both are needed in a production app.

---

*Previous: [← Part 4 — State Management Architecture](./04-State-Management-Architecture.md)* | *Next: [Part 6 — Performance & Optimization →](./06-Performance-and-Optimization.md)*

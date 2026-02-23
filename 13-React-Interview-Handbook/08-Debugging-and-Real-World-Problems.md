# React Interview Handbook — Part 8

# 8. Debugging & Real-World Problems

> **What interviewers are actually testing:** Can you identify and fix real bugs — not textbook errors? Do you know what causes memory leaks, stale closures, and infinite loops *in production*? Can you debug systematically, not randomly?

---

## 8.1 Stale Closures — The #1 React Bug Pattern

Every function created during a render captures ("closes over") the variables from that render's scope. When the function executes later (in a timeout, interval, or event callback), it uses those captured values — which may be outdated.

### Stale Closure in setTimeout

```jsx
const Counter = () => {
  const [count, setCount] = useState(0);

  const handleDelayedLog = () => {
    setTimeout(() => {
      // ❌ Logs the value at the time the button was clicked, not the current value
      alert(`Count is: ${count}`);
    }, 3000);
  };

  return (
    <div>
      <p>Count: {count}</p>
      <button onClick={() => setCount(c => c + 1)}>Increment</button>
      <button onClick={handleDelayedLog}>Alert in 3s</button>
    </div>
  );
};
// Click increment 5 times, then click alert → shows 0 (or whatever count was when you clicked alert)
```

**Fix: Use a ref to track the latest value**

```jsx
const Counter = () => {
  const [count, setCount] = useState(0);
  const countRef = useRef(count);
  countRef.current = count;

  const handleDelayedLog = () => {
    setTimeout(() => {
      alert(`Count is: ${countRef.current}`); // ✅ Always latest
    }, 3000);
  };

  return (
    <div>
      <p>Count: {count}</p>
      <button onClick={() => setCount(c => c + 1)}>Increment</button>
      <button onClick={handleDelayedLog}>Alert in 3s</button>
    </div>
  );
};
```

### Stale Closure in Event Listeners

```jsx
// ❌ The resize handler always sees the initial `threshold`
const ResponsiveComponent = ({ threshold }) => {
  useEffect(() => {
    const handleResize = () => {
      if (window.innerWidth < threshold) {
        // threshold is captured from the first render
        console.log('Below threshold');
      }
    };

    window.addEventListener('resize', handleResize);
    return () => window.removeEventListener('resize', handleResize);
  }, []); // ← Empty deps means this never re-runs with new threshold
};

// ✅ Fix: Include threshold in deps
useEffect(() => {
  const handleResize = () => {
    if (window.innerWidth < threshold) {
      console.log('Below threshold');
    }
  };

  window.addEventListener('resize', handleResize);
  return () => window.removeEventListener('resize', handleResize);
}, [threshold]); // Re-attaches listener when threshold changes
```

---

## 8.2 Memory Leaks in React

### Leak 1: Uncleared Timers

```jsx
// ❌ Timer keeps firing after unmount
useEffect(() => {
  setInterval(() => {
    fetchNotifications().then(data => setNotifications(data));
  }, 30000);
}, []);

// ✅ Clear the interval
useEffect(() => {
  const id = setInterval(() => {
    fetchNotifications().then(data => setNotifications(data));
  }, 30000);
  return () => clearInterval(id);
}, []);
```

### Leak 2: Unremoved Event Listeners

```jsx
// ❌ Global listener accumulates on every mount
useEffect(() => {
  document.addEventListener('keydown', handleKeyDown);
}, []);

// ✅ Remove on cleanup
useEffect(() => {
  document.addEventListener('keydown', handleKeyDown);
  return () => document.removeEventListener('keydown', handleKeyDown);
}, []);
```

### Leak 3: Unclosed WebSocket Connections

```jsx
// ❌ New connection on every roomId change, old ones stay open
useEffect(() => {
  const ws = new WebSocket(`wss://chat.app/rooms/${roomId}`);
  ws.onmessage = (e) => addMessage(JSON.parse(e.data));
}, [roomId]);

// ✅ Close previous connection before opening new one
useEffect(() => {
  const ws = new WebSocket(`wss://chat.app/rooms/${roomId}`);
  ws.onmessage = (e) => addMessage(JSON.parse(e.data));
  return () => ws.close();
}, [roomId]);
```

### Leak 4: Setting State After Unmount

```jsx
// ❌ API response arrives after navigation — sets state on unmounted component
useEffect(() => {
  fetchData().then(data => setData(data)); // Component might be gone
}, []);

// ✅ Abort the request
useEffect(() => {
  const controller = new AbortController();
  fetchData({ signal: controller.signal })
    .then(data => setData(data))
    .catch(err => {
      if (err.name !== 'AbortError') setError(err.message);
    });
  return () => controller.abort();
}, []);
```

---

## 8.3 Infinite Loops — Detecting and Preventing

### Infinite Loop 1: Object/Array in useEffect Dependencies

```jsx
// ❌ Infinite loop: `filters` is a new object every render
const UserList = () => {
  const filters = { role: 'admin', active: true }; // New reference each render

  useEffect(() => {
    fetchUsers(filters).then(data => setUsers(data));
  }, [filters]); // Object.is comparison fails → effect re-runs → sets state → re-render → new filters...
};

// ✅ Fix: Move inside effect
useEffect(() => {
  const filters = { role: 'admin', active: true };
  fetchUsers(filters).then(data => setUsers(data));
}, []);

// ✅ Or memoize
const filters = useMemo(() => ({ role: 'admin', active: true }), []);
```

### Infinite Loop 2: setState in useEffect Without Dependencies

```jsx
// ❌ Infinite: effect runs → sets state → triggers re-render → effect runs again
useEffect(() => {
  setCount(count + 1);
}); // No dependency array = runs after EVERY render

// ✅ Fix: Add dependency array
useEffect(() => {
  setCount(c => c + 1);
}, []); // Runs once
```

### Infinite Loop 3: Missing Dependency but Object is Recreated

```jsx
// ❌ This is subtle — the linter doesn't catch it but it loops
const DataTable = ({ query }) => {
  const [data, setData] = useState([]);
  const config = { page: 1, limit: 20, query }; // New object every render

  useEffect(() => {
    fetchData(config).then(setData);
  }, [config]); // config is a new object → always triggers
};

// ✅ Fix: depend on primitives, not objects
useEffect(() => {
  fetchData({ page: 1, limit: 20, query }).then(setData);
}, [query]);
```

---

## 8.4 Debugging Toolkit

### React DevTools

| Feature | What to Use It For |
|---|---|
| **Component tree** | Inspect props, state, hooks of any component |
| **Highlight updates** | Toggle "Highlight updates when components render" to visualize unnecessary re-renders |
| **Profiler** | Record and analyze render performance |
| **Component name** | Search for a component by name to inspect it |

### Console Debugging Patterns

```jsx
// Debugging why a component re-renders
const UserCard = ({ user, onEdit }) => {
  // Log on every render with the render count
  const renderCount = useRef(0);
  renderCount.current += 1;
  console.log(`UserCard render #${renderCount.current}`, { user, onEdit });

  return <div>{user.name}</div>;
};
```

### Why Did This Render? (Hook)

```jsx
const useWhyDidYouUpdate = (name, props) => {
  const previousProps = useRef(props);

  useEffect(() => {
    const allKeys = Object.keys({ ...previousProps.current, ...props });
    const changedProps = {};

    allKeys.forEach(key => {
      if (previousProps.current[key] !== props[key]) {
        changedProps[key] = {
          from: previousProps.current[key],
          to: props[key],
        };
      }
    });

    if (Object.keys(changedProps).length > 0) {
      console.log(`[${name}] Changed props:`, changedProps);
    }

    previousProps.current = props;
  });
};

// Usage
const UserCard = (props) => {
  useWhyDidYouUpdate('UserCard', props);
  return <div>{props.user.name}</div>;
};
// Console: [UserCard] Changed props: { onEdit: { from: fn, to: fn } }
// → The onEdit function reference changed. Parent is creating a new function each render.
```

### Network Debugging

| Symptom | Likely Cause |
|---|---|
| Same API call fires twice on mount | StrictMode double-invoking effects (dev only) |
| Same API call fires infinitely | Object/array in useEffect deps creating a new reference each render |
| API call fires but UI doesn't update | Race condition — stale response overwrites fresh one |
| Data shows briefly then disappears | Effect cleanup is aborting the request before it resolves |

---

## 8.5 Production Debugging Patterns

### Defensive Rendering

```jsx
// ❌ Crashes if user is null or name is missing
const UserBadge = ({ user }) => {
  return <span>{user.name.toUpperCase()}</span>;
};

// ✅ Defensive — render nothing or fallback gracefully
const UserBadge = ({ user }) => {
  if (!user?.name) return null;
  return <span>{user.name.toUpperCase()}</span>;
};
```

### Safe Array Operations

```jsx
// ❌ Crashes if data.items is undefined
const ItemList = ({ data }) => {
  return data.items.map(item => <Item key={item.id} item={item} />);
};

// ✅ Default to empty array
const ItemList = ({ data }) => {
  return (data?.items ?? []).map(item => <Item key={item.id} item={item} />);
};
```

### Error Tracking Integration

```jsx
// ErrorBoundary with Sentry/LogRocket
componentDidCatch(error, errorInfo) {
  // Send to error tracking
  Sentry.withScope(scope => {
    scope.setExtras(errorInfo);
    Sentry.captureException(error);
  });
}

// For non-rendering errors (API, event handlers)
const handleSubmit = async () => {
  try {
    await submitOrder(cart);
  } catch (error) {
    Sentry.captureException(error, {
      extra: { cartSize: cart.items.length, total: cart.total },
    });
    setError('Failed to submit order. Please try again.');
  }
};
```

---

## 8.6 Avoiding Common Async Pitfalls

### Pitfall: Multiple Rapid Clicks Submitting Multiple Times

```jsx
// ❌ User clicks "Submit" 3 times fast → 3 API calls
const handleSubmit = async () => {
  await createOrder(formData);
};

// ✅ Disable during submission
const [submitting, setSubmitting] = useState(false);

const handleSubmit = async () => {
  if (submitting) return;
  setSubmitting(true);
  try {
    await createOrder(formData);
  } finally {
    setSubmitting(false);
  }
};

return <button onClick={handleSubmit} disabled={submitting}>Submit</button>;
```

### Pitfall: useEffect Dependency on Non-Primitive That Can't Be Memoized

```jsx
// ❌ Parent passes a new filter object every render
<ChildComponent filters={{ status: 'active' }} />

// Inside ChildComponent:
useEffect(() => {
  loadData(filters);
}, [filters]); // Infinite loop potential

// ✅ Fix in parent: memoize the object
const filters = useMemo(() => ({ status: 'active' }), []);
<ChildComponent filters={filters} />

// ✅ Alternative fix in child: serialize and compare
const filtersKey = JSON.stringify(filters);
useEffect(() => {
  loadData(filters);
}, [filtersKey]); // String comparison is stable
```

---

## Follow-Up Interview Questions

1. **"How do you debug a component that re-renders too often?"**
   (1) Open React DevTools, enable "Highlight updates when components render." (2) Use the Profiler to record and identify which components are rendering and why. (3) Use a `useWhyDidYouUpdate` hook to log which props changed. (4) Check if parent is passing unstable function/object references. (5) Apply targeted `React.memo` or composition patterns.

2. **"How do you prevent memory leaks in a React SPA?"**
   (1) Always return cleanup functions in `useEffect` that clear timers, listeners, and subscriptions. (2) Use `AbortController` for fetch requests. (3) Close WebSocket connections in cleanup. (4) Be cautious with global state subscriptions — unsubscribe on unmount. (5) Profile with Chrome DevTools Memory tab for heap snapshots.

3. **"What's the difference between a stale closure and a race condition?"**
   A stale closure is when a function captures an old value from a previous render — it always sees outdated data. A race condition is when two async operations complete in an unpredictable order — the wrong one might "win." Both cause incorrect data on screen, but the root cause and fix differ. Stale closures: use refs or functional updates. Race conditions: use AbortController or request IDs.

---

*Previous: [← Part 7 — Forms & Complex UI](./07-Forms-and-Complex-UI.md)* | *Next: [Part 9 — Common Interview Traps →](./09-Common-Interview-Traps.md)*

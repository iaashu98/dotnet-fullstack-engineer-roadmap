# React Interview Handbook — Part 3

# 3. Hooks in Production

> **What interviewers are actually testing:** Can you use hooks beyond the tutorial level? Do you understand their execution model, closure behavior, and pitfalls? Can you reason about *when* a hook runs, *what* it captures, and *why* things break?

---

## 3.1 useState — Beyond the Basics

### Lazy Initialization

`useState` accepts a function for expensive initial values. This function runs **only once** — on the initial render.

```jsx
// ❌ Expensive computation runs on EVERY render
const [data, setData] = useState(expensiveComputation(rawData));

// ✅ Expensive computation runs only once
const [data, setData] = useState(() => expensiveComputation(rawData));
```

**When to use lazy initialization:**
- Parsing large JSON from localStorage
- Computing initial state from heavy transformations
- Reading from a data structure that's expensive to clone

### Functional Updates

When your new state depends on the previous state, always use the functional form:

```jsx
// ❌ Race condition with closures
const handleMultipleIncrements = () => {
  setCount(count + 1); // uses stale `count`
  setCount(count + 1); // same stale `count` — result: only +1
  setCount(count + 1);
};

// ✅ Correct — each update gets the latest pending state
const handleMultipleIncrements = () => {
  setCount(prev => prev + 1);
  setCount(prev => prev + 1);
  setCount(prev => prev + 1);
  // Result: +3
};
```

**Interview insight:** "Why does the first version only increment by 1?" → Because all three calls capture the same `count` value from the current render's closure. They all compute `0 + 1 = 1`, `0 + 1 = 1`, `0 + 1 = 1`. The functional form receives the **pending** state from the previous update in the batch.

### State Updates Are Not Immediate

```jsx
const handleClick = () => {
  setCount(prev => prev + 1);
  console.log(count); // Still the OLD value — state hasn't re-rendered yet
};
```

State reflects the value **at the time of the current render**. If you need the new value for logic in an event handler, compute it separately:

```jsx
const handleClick = () => {
  const newCount = count + 1;
  setCount(newCount);
  
  if (newCount >= 10) {
    showWarning('Approaching limit');
  }
};
```

---

## 3.2 useEffect — The Most Misunderstood Hook

### Mental Model: Synchronization, Not Lifecycle

Stop thinking of `useEffect` as `componentDidMount` / `componentDidUpdate`. Think of it as:

> "Synchronize an external system with React state."

```jsx
// This effect keeps the document title in sync with the count
useEffect(() => {
  document.title = `${count} notifications`;
}, [count]);

// This effect keeps a WebSocket connection in sync with the selected room
useEffect(() => {
  const ws = new WebSocket(`wss://chat.app/rooms/${roomId}`);
  ws.onmessage = (e) => setMessages(prev => [...prev, JSON.parse(e.data)]);

  return () => ws.close(); // Cleanup: disconnect when roomId changes or unmount
}, [roomId]);
```

### The Dependency Array — Rules and Gotchas

| Dependency Array | Behavior |
|---|---|
| Not provided | Runs after **every** render |
| `[]` (empty) | Runs once after mount, cleanup on unmount |
| `[a, b]` | Runs when `a` or `b` change (by `Object.is`) |

**The trap: object/function references in dependencies**

```jsx
// ❌ Effect runs on EVERY render because `options` is a new object each time
const Dashboard = ({ userId }) => {
  const options = { includeArchived: false };

  useEffect(() => {
    fetchDashboard(userId, options);
  }, [userId, options]); // `options` is a new reference every render
};

// ✅ Fix 1: Move the object inside the effect
useEffect(() => {
  const options = { includeArchived: false };
  fetchDashboard(userId, options);
}, [userId]);

// ✅ Fix 2: useMemo if it depends on props/state
const options = useMemo(() => ({ includeArchived }), [includeArchived]);
useEffect(() => {
  fetchDashboard(userId, options);
}, [userId, options]);
```

### Cleanup Is Not Just for Unmount

Cleanup runs **before the effect runs again** with new dependencies, AND on unmount:

```jsx
useEffect(() => {
  const interval = setInterval(() => {
    console.log(`Polling for user ${userId}`);
  }, 5000);

  return () => {
    clearInterval(interval); // Runs when userId changes OR component unmounts
  };
}, [userId]);
```

**Timeline:**
1. Mount with userId = 1 → starts interval for user 1
2. userId changes to 2 → cleanup clears interval for user 1 → starts interval for user 2
3. Unmount → cleanup clears interval for user 2

### Common 3-Year `useEffect` Mistakes

**Mistake 1: Async function directly in useEffect**

```jsx
// ❌ useEffect cannot return a Promise (async returns a Promise)
useEffect(async () => {
  const data = await fetchData();
  setData(data);
}, []);

// ✅ Define async function inside and call it
useEffect(() => {
  const loadData = async () => {
    const data = await fetchData();
    setData(data);
  };
  loadData();
}, []);
```

**Mistake 2: Missing cleanup for subscriptions**

```jsx
// ❌ Memory leak — event listener never removed
useEffect(() => {
  window.addEventListener('resize', handleResize);
}, []);

// ✅ Clean up
useEffect(() => {
  window.addEventListener('resize', handleResize);
  return () => window.removeEventListener('resize', handleResize);
}, []);
```

**Mistake 3: Race condition in data fetching**

```jsx
// ❌ If userId changes rapidly, responses arrive out of order
useEffect(() => {
  fetchUser(userId).then(data => setUser(data));
}, [userId]);

// ✅ Use a cleanup flag to ignore stale responses
useEffect(() => {
  let cancelled = false;

  fetchUser(userId).then(data => {
    if (!cancelled) {
      setUser(data);
    }
  });

  return () => { cancelled = true; };
}, [userId]);
```

**Mistake 4: Fetching data in useEffect without considering AbortController**

```jsx
// ✅ Production-grade: abort the request on cleanup
useEffect(() => {
  const controller = new AbortController();

  const loadUser = async () => {
    try {
      const response = await fetch(`/api/users/${userId}`, {
        signal: controller.signal
      });
      const data = await response.json();
      setUser(data);
    } catch (err) {
      if (err.name !== 'AbortError') {
        setError(err.message);
      }
    }
  };

  loadUser();
  return () => controller.abort();
}, [userId]);
```

---

## 3.3 useMemo and useCallback — When They Actually Matter

### useMemo: Memoize a Computed Value

```jsx
const AdminPanel = ({ users, searchTerm }) => {
  // ✅ Only recomputes when users or searchTerm changes
  const filteredUsers = useMemo(() => {
    return users.filter(u =>
      u.name.toLowerCase().includes(searchTerm.toLowerCase())
    );
  }, [users, searchTerm]);

  return <UserTable users={filteredUsers} />;
};
```

### useCallback: Memoize a Function Reference

```jsx
const AdminPanel = ({ users }) => {
  const [searchTerm, setSearchTerm] = useState('');

  // ✅ Stable function reference — doesn't break React.memo on SearchBar
  const handleSearch = useCallback((term) => {
    setSearchTerm(term);
  }, []);

  return (
    <div>
      <MemoizedSearchBar onSearch={handleSearch} />
      <UserList users={users} searchTerm={searchTerm} />
    </div>
  );
};

const MemoizedSearchBar = React.memo(({ onSearch }) => {
  console.log('SearchBar rendered');
  return <input onChange={(e) => onSearch(e.target.value)} />;
});
```

### When NOT to Use Them

**`useMemo` and `useCallback` are not free.** They:
- Consume memory (cache the value/function + the dependency array)
- Add complexity to read and maintain
- Run the comparison logic on every render

**Use them when:**
- The computation is genuinely expensive (filtering 10,000+ items, complex calculations)
- The value is passed to a `React.memo` child and you need referential stability
- The value is in a `useEffect` dependency array and an unstable reference would cause infinite loops

**Don't use them when:**
- The computation is trivial (simple math, concatenating 2 strings)
- The result isn't passed to a memoized child
- You're guessing that "it might help performance" without profiling

```jsx
// ❌ Pointless memoization — string concatenation is trivially fast
const fullName = useMemo(() => `${first} ${last}`, [first, last]);

// ✅ Just compute it
const fullName = `${first} ${last}`;
```

**Common 3-year mistake:** Wrapping every function in `useCallback` "just in case." This adds overhead without benefit unless the function is passed to a `React.memo` child or used in a dependency array.

---

## 3.4 useRef — The Escape Hatch

`useRef` gives you a mutable container that:
1. Persists across renders (unlike local variables)
2. Does NOT trigger re-renders when mutated (unlike state)

### Use Case 1: DOM Access

```jsx
const TextInput = () => {
  const inputRef = useRef(null);

  const handleFocus = () => {
    inputRef.current.focus();
  };

  return (
    <div>
      <input ref={inputRef} />
      <button onClick={handleFocus}>Focus Input</button>
    </div>
  );
};
```

### Use Case 2: Storing Previous Values

```jsx
const usePrevious = (value) => {
  const ref = useRef();
  useEffect(() => {
    ref.current = value;
  });
  return ref.current;
};

// Usage
const Counter = () => {
  const [count, setCount] = useState(0);
  const prevCount = usePrevious(count);

  return (
    <div>
      Current: {count}, Previous: {prevCount}
    </div>
  );
};
```

### Use Case 3: Avoiding Stale Closures in Intervals/Timeouts

```jsx
// ❌ Stale closure: callback always sees count = 0
const Timer = () => {
  const [count, setCount] = useState(0);

  useEffect(() => {
    const id = setInterval(() => {
      console.log(count); // Always 0 — captured from initial render
    }, 1000);
    return () => clearInterval(id);
  }, []); // Empty deps → effect never re-runs
};

// ✅ Fix: Use ref to always access the latest value
const Timer = () => {
  const [count, setCount] = useState(0);
  const countRef = useRef(count);
  countRef.current = count; // Always updated on each render

  useEffect(() => {
    const id = setInterval(() => {
      console.log(countRef.current); // Always current value
    }, 1000);
    return () => clearInterval(id);
  }, []);
};
```

### Use Case 4: Tracking Mounted State (to prevent setState on unmounted component)

```jsx
const useIsMounted = () => {
  const isMounted = useRef(false);

  useEffect(() => {
    isMounted.current = true;
    return () => { isMounted.current = false; };
  }, []);

  return isMounted;
};

// Usage
const DataFetcher = ({ url }) => {
  const [data, setData] = useState(null);
  const isMounted = useIsMounted();

  useEffect(() => {
    fetch(url)
      .then(res => res.json())
      .then(result => {
        if (isMounted.current) {
          setData(result);
        }
      });
  }, [url]);

  return data ? <pre>{JSON.stringify(data)}</pre> : <p>Loading...</p>;
};
```

**Interview insight:** `useRef` is React's "instance variable" for functional components. Any time you need to store something that persists across renders but shouldn't trigger a re-render, reach for `useRef`.

---

## 3.5 useReducer — When useState Isn't Enough

`useReducer` is `useState` for complex state transitions. Use it when:
- State has multiple sub-values that update together
- Next state depends on the previous state in complex ways
- You want predictable state transitions (like Redux, but local)

```jsx
const initialState = {
  status: 'idle',     // 'idle' | 'loading' | 'success' | 'error'
  data: null,
  error: null,
};

const dataReducer = (state, action) => {
  switch (action.type) {
    case 'FETCH_START':
      return { ...state, status: 'loading', error: null };
    case 'FETCH_SUCCESS':
      return { status: 'success', data: action.payload, error: null };
    case 'FETCH_ERROR':
      return { status: 'error', data: null, error: action.payload };
    case 'RESET':
      return initialState;
    default:
      throw new Error(`Unhandled action type: ${action.type}`);
  }
};

const UserProfile = ({ userId }) => {
  const [state, dispatch] = useReducer(dataReducer, initialState);

  useEffect(() => {
    dispatch({ type: 'FETCH_START' });

    fetchUser(userId)
      .then(data => dispatch({ type: 'FETCH_SUCCESS', payload: data }))
      .catch(err => dispatch({ type: 'FETCH_ERROR', payload: err.message }));
  }, [userId]);

  if (state.status === 'loading') return <Spinner />;
  if (state.status === 'error') return <ErrorMessage message={state.error} />;
  if (state.status === 'success') return <ProfileCard user={state.data} />;
  return null;
};
```

**Why this is better than multiple `useState` calls:**

```jsx
// ❌ Multiple related states that can get out of sync
const [isLoading, setIsLoading] = useState(false);
const [data, setData] = useState(null);
const [error, setError] = useState(null);

// Bug: You could have isLoading=true AND error set simultaneously
// if you forget to reset one

// ✅ useReducer makes impossible states impossible
// 'loading' state always has error: null
// 'error' state always has data: null
```

**Interview tip:** "I use `useReducer` when I have state transitions that are logically coupled. The reducer makes invalid states impossible and the action types serve as documentation for what can happen."

---

## 3.6 Custom Hooks — Extracting Reusable Logic

Custom hooks are your primary tool for code reuse in functional React. They're just functions that call other hooks.

### Pattern: Data Fetching Hook

```jsx
const useApi = (url) => {
  const [state, dispatch] = useReducer(dataReducer, initialState);

  useEffect(() => {
    if (!url) return;

    const controller = new AbortController();
    dispatch({ type: 'FETCH_START' });

    fetch(url, { signal: controller.signal })
      .then(res => {
        if (!res.ok) throw new Error(`HTTP ${res.status}`);
        return res.json();
      })
      .then(data => dispatch({ type: 'FETCH_SUCCESS', payload: data }))
      .catch(err => {
        if (err.name !== 'AbortError') {
          dispatch({ type: 'FETCH_ERROR', payload: err.message });
        }
      });

    return () => controller.abort();
  }, [url]);

  return state;
};

// Usage
const UserProfile = ({ userId }) => {
  const { status, data, error } = useApi(`/api/users/${userId}`);

  if (status === 'loading') return <Spinner />;
  if (status === 'error') return <Error message={error} />;
  return <ProfileCard user={data} />;
};
```

### Pattern: Debounced Value

```jsx
const useDebouncedValue = (value, delay = 300) => {
  const [debouncedValue, setDebouncedValue] = useState(value);

  useEffect(() => {
    const timer = setTimeout(() => setDebouncedValue(value), delay);
    return () => clearTimeout(timer);
  }, [value, delay]);

  return debouncedValue;
};

// Usage — search input that doesn't fire API calls on every keystroke
const SearchPage = () => {
  const [query, setQuery] = useState('');
  const debouncedQuery = useDebouncedValue(query, 500);
  const { data } = useApi(
    debouncedQuery ? `/api/search?q=${debouncedQuery}` : null
  );

  return (
    <div>
      <input value={query} onChange={e => setQuery(e.target.value)} />
      <SearchResults results={data} />
    </div>
  );
};
```

### Pattern: LocalStorage Persistence

```jsx
const useLocalStorage = (key, initialValue) => {
  const [storedValue, setStoredValue] = useState(() => {
    try {
      const item = window.localStorage.getItem(key);
      return item ? JSON.parse(item) : initialValue;
    } catch {
      return initialValue;
    }
  });

  const setValue = useCallback((value) => {
    setStoredValue(prev => {
      const valueToStore = typeof value === 'function' ? value(prev) : value;
      window.localStorage.setItem(key, JSON.stringify(valueToStore));
      return valueToStore;
    });
  }, [key]);

  return [storedValue, setValue];
};

// Usage
const Settings = () => {
  const [theme, setTheme] = useLocalStorage('theme', 'dark');
  return (
    <button onClick={() => setTheme(t => t === 'dark' ? 'light' : 'dark')}>
      Current: {theme}
    </button>
  );
};
```

### Rules for Custom Hooks

1. Name must start with `use` (enforced by the linter)
2. Can call other hooks (including other custom hooks)
3. Each component calling the hook gets its own isolated instance of the state
4. Top-level only — same rules as any hook (no conditions, no loops)

---

## 3.7 Hooks Dependency Gotchas — Stale Closures Deep Dive

The #1 source of bugs at the 3 YOE level:

```jsx
const Chat = () => {
  const [messages, setMessages] = useState([]);

  useEffect(() => {
    const ws = new WebSocket('wss://chat.app');

    ws.onmessage = (event) => {
      // ❌ BUG: `messages` is captured from the first render (empty array)
      setMessages([...messages, JSON.parse(event.data)]);
      // Every new message replaces all previous messages with just itself
    };

    return () => ws.close();
  }, []); // Empty deps — captures initial `messages`

  return (
    <ul>
      {messages.map((msg, i) => <li key={i}>{msg.text}</li>)}
    </ul>
  );
};
```

**Why it breaks:** The `useEffect` with `[]` runs once and captures `messages = []`. Every WebSocket message callback sees `messages` as the empty array from the first render.

**Fix 1: Functional update (best)**

```jsx
ws.onmessage = (event) => {
  setMessages(prev => [...prev, JSON.parse(event.data)]);
};
```

**Fix 2: Ref for latest value (when you need to read, not write)**

```jsx
const messagesRef = useRef(messages);
messagesRef.current = messages;

// Inside the callback:
console.log(messagesRef.current.length); // Always current
```

---

## Follow-Up Interview Questions

1. **"What is the difference between `useMemo` and `useCallback`?"**
   `useMemo` caches a computed *value*. `useCallback` caches a *function reference*. `useCallback(fn, deps)` is equivalent to `useMemo(() => fn, deps)`. The practical difference: `useMemo` for expensive computations, `useCallback` for stable function references passed to memoized children.

2. **"When would you use `useReducer` over `useState`?"**
   When state transitions are complex or coupled — e.g., a form with validation, a data fetching state machine, or any state with multiple sub-values that should change atomically. The reducer pattern makes impossible states explicit and serves as documentation for all possible transitions.

3. **"Can you have a memory leak with `useEffect`?"**
   Yes — any subscription, interval, event listener, or WebSocket connection opened in an effect that isn't cleaned up in the cleanup function will persist after the component unmounts, causing a memory leak. Also, setting state on an unmounted component (from a resolved promise) will trigger a React warning (though React 18 is more lenient about this).

---

*Previous: [← Part 2 — Rendering & Reconciliation](./02-Rendering-and-Reconciliation.md)* | *Next: [Part 4 — State Management Architecture →](./04-State-Management-Architecture.md)*

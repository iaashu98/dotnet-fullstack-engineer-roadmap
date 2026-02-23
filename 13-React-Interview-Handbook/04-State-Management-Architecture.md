# React Interview Handbook — Part 4

# 4. State Management Architecture

> **What interviewers are actually testing:** Can you make informed decisions about where state lives? Do you understand the trade-offs between local state, Context, and Redux? Can you articulate *why* you'd choose one over another — not just recite the differences?

---

## 4.1 The State Placement Decision Framework

Before reaching for any state management library, ask three questions:

1. **Who needs this data?** (one component, siblings, distant branches, entire app)
2. **How frequently does it change?** (rarely, on user action, continuously)
3. **What is the source?** (server data, UI state, derived/computed)

| Data Type | Scope | Best Tool |
|---|---|---|
| Form input value | Single component | `useState` |
| Modal open/close | Single component | `useState` |
| Selected tab | Parent + children | `useState` + props |
| Theme / Locale | App-wide, rarely changes | Context API |
| Auth state (current user) | App-wide, changes on login/logout | Context API or Redux |
| Shopping cart | App-wide, frequent updates | Redux or Zustand |
| Server data (user list, products) | App-wide, async, cached | React Query / SWR |
| Complex form with validation | Single form scope | `useReducer` |

**Common 3-year mistake:** Putting *everything* in Redux. Form inputs, UI toggles, modal visibility — none of these belong in a global store. They're local ephemeral state. Redux should hold **shared business state** that multiple unrelated components need.

---

## 4.2 Context API — The Right Way to Use It

### What Context Is

Context is a **dependency injection** mechanism. It lets you pass values through the tree without explicit prop drilling. It is NOT a state management library — it's a *transport* mechanism.

```jsx
// Creating context
const ThemeContext = React.createContext('light');

// Provider at the top
const App = () => {
  const [theme, setTheme] = useState('dark');

  return (
    <ThemeContext.Provider value={{ theme, setTheme }}>
      <Dashboard />
    </ThemeContext.Provider>
  );
};

// Consumer anywhere deep in the tree
const Sidebar = () => {
  const { theme, setTheme } = useContext(ThemeContext);

  return (
    <aside className={`sidebar sidebar--${theme}`}>
      <button onClick={() => setTheme(t => t === 'dark' ? 'light' : 'dark')}>
        Toggle Theme
      </button>
    </aside>
  );
};
```

### The Performance Problem with Context

**Every component that calls `useContext(SomeContext)` re-renders when the context value changes — there is no selector mechanism.**

```jsx
// ❌ BAD: Everything re-renders when ANY part of the context changes
const AppContext = React.createContext();

const AppProvider = ({ children }) => {
  const [user, setUser] = useState(null);
  const [theme, setTheme] = useState('dark');
  const [notifications, setNotifications] = useState([]);

  return (
    <AppContext.Provider value={{
      user, setUser,
      theme, setTheme,
      notifications, setNotifications,
    }}>
      {children}
    </AppContext.Provider>
  );
};

// When notifications update, EVERY consumer re-renders,
// even components that only use `theme`
```

### Fix: Split Contexts by Update Frequency

```jsx
// ✅ Separate contexts for data that updates at different rates
const AuthContext = React.createContext();
const ThemeContext = React.createContext();
const NotificationContext = React.createContext();

const App = () => {
  return (
    <AuthProvider>
      <ThemeProvider>
        <NotificationProvider>
          <Dashboard />
        </NotificationProvider>
      </ThemeProvider>
    </AuthProvider>
  );
};

// Now theme consumers don't re-render when notifications change
```

### Fix: Memoize the Context Value

```jsx
// ❌ New object on every render → all consumers re-render
const AuthProvider = ({ children }) => {
  const [user, setUser] = useState(null);
  return (
    <AuthContext.Provider value={{ user, setUser }}>
      {children}
    </AuthContext.Provider>
  );
};

// ✅ Memoized — consumers only re-render when user actually changes
const AuthProvider = ({ children }) => {
  const [user, setUser] = useState(null);
  const value = useMemo(() => ({ user, setUser }), [user]);
  return (
    <AuthContext.Provider value={value}>
      {children}
    </AuthContext.Provider>
  );
};
```

### Context vs Redux — When to Choose What

| Criteria | Context API | Redux |
|---|---|---|
| Boilerplate | Minimal | More (actions, reducers, store) |
| DevTools | None built-in | Redux DevTools (time travel, action log) |
| Middleware | None | Thunk, Saga, custom middleware |
| Selector-based re-renders | No (all consumers re-render) | Yes (`useSelector` only triggers when selected slice changes) |
| Best for | Theme, locale, auth, small shared state | Complex business logic, frequent updates, large shared state |
| Debugging | Manual `console.log` | Full action history, state diff, time travel |

**Interview answer:** "I use Context for data that changes infrequently and is needed by many components — like theme, locale, and auth. For complex state with frequent updates — like a shopping cart, real-time dashboards, or multi-step workflows — I use Redux because of selector-based re-renders and DevTools."

---

## 4.3 Redux Architecture — Thinking in Actions

### The Redux Mental Model

Redux is built on three principles:

1. **Single source of truth** — one store, one state tree
2. **State is read-only** — the only way to change state is to dispatch an action
3. **Changes are made with pure functions** — reducers take `(state, action) → newState`

```
User clicks "Add to Cart"
    → dispatch({ type: 'cart/addItem', payload: product })
    → Reducer computes new state
    → Store notifies subscribers
    → useSelector in CartIcon picks up new cart count
    → CartIcon re-renders with updated badge
```

### Modern Redux with Redux Toolkit

```jsx
// store/cartSlice.js
import { createSlice } from '@reduxjs/toolkit';

const cartSlice = createSlice({
  name: 'cart',
  initialState: {
    items: [],
    total: 0,
  },
  reducers: {
    addItem: (state, action) => {
      // RTK uses Immer — you CAN "mutate" here (it's actually immutable under the hood)
      const existing = state.items.find(i => i.id === action.payload.id);
      if (existing) {
        existing.quantity += 1;
      } else {
        state.items.push({ ...action.payload, quantity: 1 });
      }
      state.total = state.items.reduce(
        (sum, item) => sum + item.price * item.quantity, 0
      );
    },
    removeItem: (state, action) => {
      state.items = state.items.filter(i => i.id !== action.payload);
      state.total = state.items.reduce(
        (sum, item) => sum + item.price * item.quantity, 0
      );
    },
    clearCart: (state) => {
      state.items = [];
      state.total = 0;
    },
  },
});

export const { addItem, removeItem, clearCart } = cartSlice.actions;
export default cartSlice.reducer;
```

```jsx
// store/index.js
import { configureStore } from '@reduxjs/toolkit';
import cartReducer from './cartSlice';
import userReducer from './userSlice';

export const store = configureStore({
  reducer: {
    cart: cartReducer,
    user: userReducer,
  },
});
```

```jsx
// Components using Redux
import { useSelector, useDispatch } from 'react-redux';
import { addItem, removeItem } from '../store/cartSlice';

const ProductCard = ({ product }) => {
  const dispatch = useDispatch();

  return (
    <div className="product-card">
      <h3>{product.name}</h3>
      <p>${product.price}</p>
      <button onClick={() => dispatch(addItem(product))}>
        Add to Cart
      </button>
    </div>
  );
};

const CartSummary = () => {
  // Selector — only re-renders when these specific values change
  const itemCount = useSelector(state => state.cart.items.length);
  const total = useSelector(state => state.cart.total);

  return (
    <div className="cart-summary">
      <span>{itemCount} items</span>
      <span>${total.toFixed(2)}</span>
    </div>
  );
};
```

### Async Actions with createAsyncThunk

```jsx
// store/productsSlice.js
import { createAsyncThunk, createSlice } from '@reduxjs/toolkit';
import axios from 'axios';

export const fetchProducts = createAsyncThunk(
  'products/fetchAll',
  async (_, { rejectWithValue }) => {
    try {
      const response = await axios.get('/api/products');
      return response.data;
    } catch (err) {
      return rejectWithValue(err.response?.data?.message || 'Failed to fetch');
    }
  }
);

const productsSlice = createSlice({
  name: 'products',
  initialState: {
    items: [],
    status: 'idle', // 'idle' | 'loading' | 'succeeded' | 'failed'
    error: null,
  },
  reducers: {},
  extraReducers: (builder) => {
    builder
      .addCase(fetchProducts.pending, (state) => {
        state.status = 'loading';
        state.error = null;
      })
      .addCase(fetchProducts.fulfilled, (state, action) => {
        state.status = 'succeeded';
        state.items = action.payload;
      })
      .addCase(fetchProducts.rejected, (state, action) => {
        state.status = 'failed';
        state.error = action.payload;
      });
  },
});

export default productsSlice.reducer;
```

```jsx
// Using the async thunk
const ProductList = () => {
  const dispatch = useDispatch();
  const { items, status, error } = useSelector(state => state.products);

  useEffect(() => {
    if (status === 'idle') {
      dispatch(fetchProducts());
    }
  }, [status, dispatch]);

  if (status === 'loading') return <Spinner />;
  if (status === 'failed') return <ErrorBanner message={error} />;

  return (
    <div className="product-grid">
      {items.map(product => (
        <ProductCard key={product.id} product={product} />
      ))}
    </div>
  );
};
```

### Selector Best Practices

```jsx
// ❌ Creating a new array reference on every render
const CartItems = () => {
  const expensiveItems = useSelector(state =>
    state.cart.items.filter(i => i.price > 100) // New array every time
  );
  // This component re-renders on ANY cart change, even if the filtered result is the same
};

// ✅ Use createSelector for derived data (from reselect, included in RTK)
import { createSelector } from '@reduxjs/toolkit';

const selectCartItems = state => state.cart.items;
const selectExpensiveItems = createSelector(
  [selectCartItems],
  (items) => items.filter(i => i.price > 100) // Only recomputes when items change
);

const CartItems = () => {
  const expensiveItems = useSelector(selectExpensiveItems);
  // Only re-renders when the filtered result actually changes
};
```

### Redux DevTools — What to Actually Use Them For

In a real debugging session, Redux DevTools let you:

1. **Action Log** — see every dispatched action with its payload
2. **State Diff** — see exactly what changed in the state tree after each action
3. **Time Travel** — step backwards through actions to reproduce a bug
4. **Export/Import State** — share a bug reproduction with your team

**Interview insight:** "I use Redux DevTools not just for debugging, but for understanding data flow. When something isn't rendering correctly, I check the action log to see if the right actions were dispatched with the right payloads, then I check the state diff to see if the reducer computed the correct new state. If both are correct, the issue is in the selector or the component."

---

## 4.4 State Architecture in a Real Application

Here's how a production admin panel might organize state:

```
State Architecture for an Admin Dashboard
==========================================

Local State (useState/useReducer):
├── Modal open/close
├── Form input values
├── Selected tab
├── Tooltip visibility
├── Local loading spinners
└── Sorting/pagination for a single table

Context:
├── Theme (dark/light)
├── Locale (en/fr/de)
├── Current authenticated user
└── Feature flags

Redux:
├── Cart / Orders (shared business state)
├── Notifications (updated from WebSocket)
├── Global search results
└── Complex multi-step workflow state

React Query / SWR:
├── User list (cached, paginated)
├── Product catalog (cached, stale-while-revalidate)
├── Dashboard metrics (polled every 30s)
└── Any server state that needs caching/sync
```

**The golden rule:** Server state (data from APIs) belongs in a server-state library (React Query, SWR, RTK Query). Client state (UI state, business logic) belongs in useState/useReducer, Context, or Redux depending on scope.

---

## Follow-Up Interview Questions

1. **"Why not just put everything in Redux?"**
   Because not all state is shared. Local UI state (modal open/close, form inputs) doesn't need global visibility. Putting it in Redux adds ceremony (actions, reducers) without benefit, makes components harder to reuse, and pollutes the global store with transient data that no other component cares about.

2. **"What's the difference between Redux Toolkit and vanilla Redux?"**
   Redux Toolkit is the official recommended way to write Redux logic. It includes `createSlice` (generates actions + reducer), `configureStore` (sets up DevTools + middleware), `createAsyncThunk` (async action pattern), and uses Immer internally so you can write "mutating" reducer logic. Vanilla Redux required manual action creators, switch-case reducers, and explicit immutability.

3. **"Can you use Context and Redux together?"**
   Yes, and it's common. Use Context for infrequently-changing app-wide values (theme, locale) and Redux for complex frequently-changing shared state (cart, notifications). They serve different purposes and coexist cleanly.

---

*Previous: [← Part 3 — Hooks in Production](./03-Hooks-in-Production.md)* | *Next: [Part 5 — API Handling & Async Flows →](./05-API-Handling-and-Async-Flows.md)*

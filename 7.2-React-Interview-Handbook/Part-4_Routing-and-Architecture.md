# Part 4 — Routing & Application Structure

> **Rapid Fire React Interview Handbook — Fullstack Engineer (3-4 YOE)**

---

## Question 34: React Router Basics

### 🔹 What
React Router is the standard routing library for React SPAs. It maps URL paths to components, handles navigation without full page reloads, and manages browser history.

Core concepts:
- **`<BrowserRouter>`** — Wraps your app, uses the HTML5 History API (`pushState`, `popstate`).
- **`<Routes>`** — Container for route definitions. Matches the best route.
- **`<Route>`** — Maps a path to a component.

### 🔹 Why
SPAs load one HTML page. Without routing, all "pages" render at the same URL. React Router syncs the URL with the displayed component, enabling back/forward navigation, bookmarkable URLs, and deep linking.

### 🔹 When
Use React Router for any SPA with more than one "page." For Next.js apps, use its built-in file-system routing instead.

### 🔹 How
React Router v6 uses a ranking algorithm: it picks the route with the most specific match, not the first match. `/users/new` matches before `/users/:id` because static segments rank higher than dynamic.

### 🔹 Example

```jsx
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom';

function App() {
  return (
    <BrowserRouter>
      <Routes>
        <Route path="/" element={<Layout />}>
          <Route index element={<Dashboard />} />
          <Route path="orders" element={<OrderList />} />
          <Route path="orders/:orderId" element={<OrderDetail />} />
          <Route path="settings/*" element={<SettingsRoutes />} />
          <Route path="*" element={<NotFound />} />
        </Route>
      </Routes>
    </BrowserRouter>
  );
}
```

### 🔹 Common Interview Traps

1. **"BrowserRouter vs HashRouter"** — `BrowserRouter` uses clean URLs (`/orders/123`). `HashRouter` uses hash (`/#/orders/123`). Use `BrowserRouter` in production with proper server config (all routes → `index.html`).
2. **"Route order matters"** — In v6, no. React Router ranks by specificity. In v5, order mattered (first match wins).

---

## Question 35: useNavigate vs Link vs NavLink

### 🔹 What

| API | Type | Use Case |
|-----|------|----------|
| `<Link>` | Component | Declarative navigation (anchor tag replacement) |
| `<NavLink>` | Component | Like Link but with active styling |
| `useNavigate()` | Hook | Programmatic navigation (after form submit, auth redirect) |

### 🔹 When
**`<Link>`** — For any clickable navigation (menus, breadcrumbs, cards).
**`<NavLink>`** — For navigation menus where the active item needs highlighting.
**`useNavigate()`** — For code-driven navigation (redirect after login, redirect after create).

### 🔹 Example

```jsx
// Link — renders an <a> tag with client-side navigation
<Link to="/orders/123">View Order</Link>

// NavLink — adds active styling
<NavLink
  to="/dashboard"
  className={({ isActive }) => isActive ? 'nav-active' : 'nav-link'}
>
  Dashboard
</NavLink>

// useNavigate — programmatic
function CreateOrderForm() {
  const navigate = useNavigate();

  const handleSubmit = async (data) => {
    const order = await createOrder(data);
    navigate(`/orders/${order.id}`, { replace: true }); // replace: don't add to history
  };

  return <form onSubmit={handleSubmit}>...</form>;
}
```

### 🔹 Common Interview Traps

1. **"Use `<a href>` for navigation"** — No. `<a>` causes a full page reload. `<Link>` does client-side navigation (no reload).
2. **"navigate(-1) = browser back"** — Yes. `navigate(-1)` goes back, `navigate(1)` goes forward.
3. **"replace: true"** — Replaces the current history entry. Use after login redirects to prevent "back to login page" behavior.

---

## Question 36: Nested Routes

### 🔹 What
Routes inside routes. The parent route renders a layout, and child routes render inside it via `<Outlet>`.

### 🔹 Why
Real apps have shared layouts: a sidebar + content area, a settings page with tabs. Nested routes let you share UI across related pages without duplicating layout code.

### 🔹 Example

```jsx
// Route definition
<Route path="/settings" element={<SettingsLayout />}>
  <Route index element={<SettingsGeneral />} />
  <Route path="profile" element={<SettingsProfile />} />
  <Route path="security" element={<SettingsSecurity />} />
  <Route path="billing" element={<SettingsBilling />} />
</Route>

// SettingsLayout — shared layout with tab navigation
function SettingsLayout() {
  return (
    <div className="settings-page">
      <nav className="settings-tabs">
        <NavLink to="/settings">General</NavLink>
        <NavLink to="/settings/profile">Profile</NavLink>
        <NavLink to="/settings/security">Security</NavLink>
        <NavLink to="/settings/billing">Billing</NavLink>
      </nav>
      <main className="settings-content">
        <Outlet /> {/* Child route renders here */}
      </main>
    </div>
  );
}

// URL: /settings/security → SettingsLayout wraps SettingsSecurity
```

### 🔹 Common Interview Traps

1. **"`<Outlet>` is required for nested routes"** — Yes. Without it, child routes won't render.
2. **"index route"** — The `index` attribute marks the "default" child route (no extra path segment). `/settings` → renders `SettingsGeneral`.

---

## Question 37: Protected Routes

### 🔹 What
Routes that require authentication. If the user isn't logged in, redirect to the login page. This is a common pattern, not a React Router built-in feature.

### 🔹 How
Wrap protected routes in a component that checks auth state:

```jsx
function ProtectedRoute({ children }) {
  const { user, loading } = useAuth();

  if (loading) return <PageLoader />;
  if (!user) return <Navigate to="/login" replace />;

  return children;
}

// Usage
<Routes>
  <Route path="/login" element={<LoginPage />} />

  {/* Protected routes */}
  <Route element={<ProtectedRoute><Layout /></ProtectedRoute>}>
    <Route path="/" element={<Dashboard />} />
    <Route path="/orders" element={<OrderList />} />
    <Route path="/settings" element={<Settings />} />
  </Route>
</Routes>

// Role-based protection
function RequireRole({ role, children }) {
  const { user } = useAuth();
  if (!user) return <Navigate to="/login" replace />;
  if (user.role !== role) return <Navigate to="/unauthorized" replace />;
  return children;
}

<Route
  path="/admin"
  element={<RequireRole role="admin"><AdminPanel /></RequireRole>}
/>
```

### 🔹 Common Interview Traps

1. **"Protected routes are secure"** — Client-side route protection is UX, not security. API endpoints must have their own auth checks. A user can bypass client-side routing.
2. **"Don't flash the login page"** — Show a loader while checking auth state. Without the `loading` check, the user sees the login page for a moment before being redirected.

---

## Question 38: Folder Structure Best Practices

### 🔹 What
Two established approaches for large React apps:

**Feature-based (recommended for large apps):**
```
src/
├── features/
│   ├── orders/
│   │   ├── components/
│   │   │   ├── OrderList.tsx
│   │   │   ├── OrderCard.tsx
│   │   │   └── OrderFilters.tsx
│   │   ├── hooks/
│   │   │   └── useOrders.ts
│   │   ├── api/
│   │   │   └── ordersApi.ts
│   │   ├── types/
│   │   │   └── order.ts
│   │   └── index.ts          (public API of the feature)
│   ├── auth/
│   │   ├── components/
│   │   ├── hooks/
│   │   ├── context/
│   │   └── index.ts
│   └── settings/
├── shared/
│   ├── components/          (Button, Modal, Spinner)
│   ├── hooks/               (useDebounce, useLocalStorage)
│   ├── utils/               (formatDate, cn)
│   └── types/
├── pages/                    (route-level components)
├── App.tsx
└── main.tsx
```

**Type-based (simpler, fine for smaller apps):**
```
src/
├── components/
├── hooks/
├── pages/
├── services/
├── types/
├── utils/
└── App.tsx
```

### 🔹 Why
Feature-based: related code lives together. Changing the "orders" feature only touches `features/orders/`. Easy to find files, easy to refactor, easy to delete a feature.

Type-based: simple, no cognitive overhead. But as the app grows, `components/` has 100 files and finding related code requires jumping between directories.

### 🔹 Common Interview Traps

1. **"There's one correct structure"** — No. Use what makes sense for your team size and project complexity. Feature-based scales better.
2. **"Barrel files (`index.ts`) are always good"** — They can hurt tree-shaking and create circular dependencies. Use sparingly.

---

## Question 39: Smart vs Dumb Components

### 🔹 What
**Container (Smart) components** — Handle logic, data fetching, state management. Pass data to presentational components.

**Presentational (Dumb) components** — Receive data via props, render UI. No side effects, no data fetching.

With hooks, this distinction has evolved. Instead of "container components," we use **custom hooks** to extract logic:

```jsx
// OLD pattern: Container component
function OrderListContainer() {
  const [orders, setOrders] = useState([]);
  useEffect(() => { fetchOrders().then(setOrders); }, []);
  return <OrderList orders={orders} />;
}

// MODERN pattern: Custom hook
function useOrders() {
  const [orders, setOrders] = useState([]);
  useEffect(() => { fetchOrders().then(setOrders); }, []);
  return orders;
}

function OrderPage() {
  const orders = useOrders();
  return <OrderList orders={orders} />;
}
```

### 🔹 Why
Separation of concerns. Presentational components are:
- Easy to test (pure input → output).
- Easy to reuse (no embedded data fetching).
- Easy to style (just props and JSX).

### 🔹 Common Interview Traps

1. **"Container/Presentational is obsolete"** — The pattern evolved, not disappeared. Hooks replaced container components, but the principle (separate logic from presentation) is more important than ever.
2. **"Every component should fetch its own data"** — No. Colocate fetching at the appropriate level. Share data via props or hooks, not by having every component independently fetch.

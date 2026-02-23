# React Interview Handbook — Part 1

# 1. React Mental Model

> **What interviewers are actually testing:** Can you think in React? Do you understand *why* React works the way it does — not just *how* to use it? A 3 YOE engineer is expected to have internalized React's declarative paradigm, not just memorized API signatures.

---

## 1.1 React Is a Rendering Engine, Not a Framework

Most candidates say "React is a library for building UIs." That's correct but shallow. Here's the mental model that separates a 3 YOE engineer from a junior:

**React is a function that maps state to UI.**

```
UI = f(state)
```

Every time state changes, React calls your component function again, gets a new description of what the UI should look like (a React element tree), and figures out the minimum DOM mutations needed to make the real DOM match.

**Why this matters in interviews:**

When an interviewer asks "What happens when you call `setState`?", they don't want "it re-renders the component." They want:

1. State update is scheduled (not synchronous in most cases).
2. React batches updates (multiple `setState` calls in the same event handler → one render).
3. React calls your component function again with the new state.
4. React diffs the new element tree against the previous one (reconciliation).
5. React computes minimal DOM mutations.
6. React commits those mutations to the real DOM.

**Common 3-year mistake:** Treating `setState` as synchronous. Writing code like:

```jsx
const handleClick = () => {
  setCount(count + 1);
  console.log(count); // Still the OLD value
};
```

This is a **stale closure** — `count` captures the value from the current render, not the updated one. The fix:

```jsx
const handleClick = () => {
  setCount(prev => prev + 1);
  // If you need the new value, compute it separately
  const newCount = count + 1;
  console.log(newCount);
};
```

---

## 1.2 Components Are Just Functions (But With Rules)

A React component is a JavaScript function that:
- Accepts `props` (an object)
- Returns React elements (JSX → `React.createElement` calls)
- Gets called by React (you never call `<Dashboard />` as `Dashboard()` directly)

```jsx
// This is what you write:
const UserCard = ({ name, role }) => {
  return (
    <div className="card">
      <h2>{name}</h2>
      <span>{role}</span>
    </div>
  );
};

// This is what React sees after JSX compilation:
const UserCard = ({ name, role }) => {
  return React.createElement('div', { className: 'card' },
    React.createElement('h2', null, name),
    React.createElement('span', null, role)
  );
};
```

**Interview insight:** When someone asks "What is JSX?", don't just say "syntax sugar." Say:

> JSX is a syntax extension that compiles to `React.createElement()` calls. Each JSX element becomes a plain JavaScript object (a React element) that describes what should appear on screen. React uses these element objects — not the DOM — to build its virtual representation of the UI.

**The key constraint:** Components must be **pure** with respect to their render output. Given the same props and state, they must return the same JSX. Side effects go into `useEffect`, event handlers, or callbacks — never directly in the render body.

```jsx
// ❌ BAD — side effect in render body
const Dashboard = ({ userId }) => {
  fetch(`/api/user/${userId}`); // Fires on EVERY render
  return <div>Dashboard</div>;
};

// ✅ GOOD — side effect in useEffect
const Dashboard = ({ userId }) => {
  useEffect(() => {
    fetch(`/api/user/${userId}`);
  }, [userId]);
  return <div>Dashboard</div>;
};
```

---

## 1.3 One-Way Data Flow — Why It's a Design Decision, Not a Limitation

Data flows down through props. Events flow up through callbacks. This isn't a restriction — it's an architecture decision that makes bugs traceable.

```jsx
// Parent owns the state
const AdminPanel = () => {
  const [users, setUsers] = useState([]);
  const [searchTerm, setSearchTerm] = useState('');

  const filtered = users.filter(u =>
    u.name.toLowerCase().includes(searchTerm.toLowerCase())
  );

  return (
    <div>
      <SearchBar value={searchTerm} onChange={setSearchTerm} />
      <UserTable users={filtered} onDelete={(id) => {
        setUsers(prev => prev.filter(u => u.id !== id));
      }} />
    </div>
  );
};

// Child receives data + callbacks
const SearchBar = ({ value, onChange }) => {
  return (
    <input
      value={value}
      onChange={(e) => onChange(e.target.value)}
      placeholder="Search users..."
    />
  );
};

const UserTable = ({ users, onDelete }) => {
  return (
    <table>
      <tbody>
        {users.map(user => (
          <tr key={user.id}>
            <td>{user.name}</td>
            <td>
              <button onClick={() => onDelete(user.id)}>Delete</button>
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  );
};
```

**Interview angle:** When asked "When would you use Context or Redux instead of prop drilling?", the real answer is about **how many levels deep** and **how many consumers** need the data:

| Scenario | Use |
|---|---|
| Parent → immediate child | Props |
| Parent → 2-3 levels deep, few consumers | Props (drilling is fine here) |
| App-wide theme/locale/auth | Context API |
| Complex shared state with frequent updates | Redux or Zustand |
| Derived server state (caching, sync) | React Query / SWR |

**Common 3-year mistake:** Over-engineering state management. Reaching for Redux when `useState` + prop drilling through 2 components is perfectly fine. Or putting *everything* in Context when only one subtree needs it.

---

## 1.4 Component Identity and the `key` Prop

React identifies component instances by two things:
1. **Position in the tree** (which child slot it occupies)
2. **The `key` prop** (explicit identity override)

This is one of the most misunderstood concepts at the 3 YOE level.

```jsx
// Scenario: Toggling between two forms
const App = () => {
  const [isLogin, setIsLogin] = useState(true);

  return (
    <div>
      {isLogin ? <AuthForm mode="login" /> : <AuthForm mode="signup" />}
      <button onClick={() => setIsLogin(prev => !prev)}>Toggle</button>
    </div>
  );
};
```

**What most candidates get wrong:** They expect switching from login to signup to reset the form state. It doesn't — because React sees the same component type (`AuthForm`) in the same position. It **reuses** the instance and just updates the `mode` prop.

**The fix — use `key` to force a new instance:**

```jsx
{isLogin
  ? <AuthForm key="login" mode="login" />
  : <AuthForm key="signup" mode="signup" />
}
```

Now React treats them as different instances. When the key changes, React unmounts the old instance and mounts a new one, resetting all internal state.

**Another real-world example — resetting a form when editing a different entity:**

```jsx
// ❌ BUG: Form retains old values when switching users
const UserEditor = ({ selectedUserId }) => {
  return <EditForm userId={selectedUserId} />;
};

// ✅ FIX: Key forces remount and state reset
const UserEditor = ({ selectedUserId }) => {
  return <EditForm key={selectedUserId} userId={selectedUserId} />;
};
```

**Performance insight:** Using `key` to force remount is a sledgehammer. It destroys the entire subtree and recreates it. For most forms with a few inputs, this is fine. For a heavy form with lots of children, you might want to handle the reset manually inside the component using a `useEffect` that responds to the prop change.

---

## 1.5 React Elements vs Components vs Instances

This distinction comes up in senior-leaning interviews:

| Concept | What It Is | Example |
|---|---|---|
| **React Element** | A plain JS object describing what to render | `{ type: 'div', props: { children: 'Hello' } }` |
| **Component** | A function (or class) that returns elements | `const App = () => <div>Hello</div>` |
| **Instance** | The internal object React creates to track a component's state and lifecycle | You never interact with this directly in functional components |

```jsx
// This JSX:
<UserCard name="Ashutosh" />

// Becomes this React element (plain object):
{
  type: UserCard,        // Reference to the function
  props: { name: "Ashutosh" },
  key: null,
  ref: null
}

// React then calls UserCard({ name: "Ashutosh" }) to get child elements.
```

**Why this matters:** When you write `<UserCard />` in JSX, you're not calling the function. You're creating a *description* — a React element. React decides when and how to call that function. This is why you can't do:

```jsx
// ❌ This breaks hooks and state
const result = UserCard({ name: "Ashutosh" });
return <div>{result}</div>;

// ✅ This is correct
return <div><UserCard name="Ashutosh" /></div>;
```

Calling the component directly bypasses React's instance tracking, so hooks won't work correctly, and React can't manage the component's lifecycle.

---

## 1.6 Strict Mode — What It Actually Does

`React.StrictMode` in development mode intentionally:
1. **Double-invokes your component function** (to detect impure renders)
2. **Double-invokes effects** (to detect missing cleanup)
3. **Warns about deprecated APIs**

```jsx
// In development, this component will render TWICE
const App = () => {
  console.log('Rendering'); // You'll see this twice
  return <div>App</div>;
};

// Wrapped in StrictMode
root.render(
  <React.StrictMode>
    <App />
  </React.StrictMode>
);
```

**Common 3-year mistake:** Seeing double renders and thinking there's a bug. Then removing `StrictMode` to "fix" it. StrictMode is your friend — it exposes side effects in the render body that would cause bugs in production.

**What to tell the interviewer:** "StrictMode helps me catch impure renders and effects without cleanup. The double invocation only happens in development and helps surface issues like accidentally mutating state during render or missing cleanup in effects."

---

## 1.7 The Render Commit Model

React works in two phases:

### Render Phase (Pure)
- React calls your component functions
- Computes the new element tree
- Diffs against the previous tree
- This phase can be paused, aborted, or restarted (in concurrent mode)
- **No side effects allowed here**

### Commit Phase (Impure)
- React applies DOM mutations
- Runs `useLayoutEffect` synchronously
- Schedules `useEffect` to run asynchronously
- Calls refs

```
State Change → Render Phase → Commit Phase → Browser Paint → useEffect runs
                                    ↑
                              useLayoutEffect runs here
                              (before paint, synchronous)
```

**Interview question:** "What's the difference between `useEffect` and `useLayoutEffect`?"

**Strong answer:** "Both run after render, but `useLayoutEffect` runs synchronously after DOM mutations and before the browser paints. `useEffect` runs asynchronously after paint. Use `useLayoutEffect` when you need to measure DOM elements or prevent a visual flicker — like calculating tooltip position. For everything else, use `useEffect`."

```jsx
// useLayoutEffect — prevents flicker when measuring DOM
const Tooltip = ({ targetRef }) => {
  const [position, setPosition] = useState({ top: 0, left: 0 });

  useLayoutEffect(() => {
    if (targetRef.current) {
      const rect = targetRef.current.getBoundingClientRect();
      setPosition({ top: rect.bottom + 8, left: rect.left });
    }
  }, [targetRef]);

  return (
    <div style={{ position: 'absolute', top: position.top, left: position.left }}>
      Tooltip content
    </div>
  );
};
```

---

## Follow-Up Interview Questions

1. **"If React re-renders a parent, do all children re-render?"**
   Yes, by default. React re-renders the entire subtree. This is where `React.memo`, `useMemo`, and `useCallback` come in — but only optimize when profiling shows it's needed. Premature memoization adds complexity without measurable benefit.

2. **"Can you explain what happens under the hood when you call `useState`?"**
   React maintains a linked list (internally, a "fiber" data structure) of hooks for each component instance. On initial render, `useState` creates a new hook node with the initial value. On re-renders, React reads from the same node in order — which is why hooks can't be called conditionally or inside loops. The state persists between renders because it lives on the fiber, not inside your function.

3. **"Why can't you call hooks inside conditions or loops?"**
   Hooks rely on call order. React matches hook calls by their position in the sequence. If a condition skips a hook call, every subsequent hook reads from the wrong slot, corrupting state.

---

*Next: [Part 2 — Rendering & Reconciliation →](./02-Rendering-and-Reconciliation.md)*

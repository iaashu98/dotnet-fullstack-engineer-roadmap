# React Interview Handbook — Part 10

# 10. Rapid Fire Questions (with Strong Answers)

> **What interviewers are actually testing:** Speed of recall, conceptual clarity, and ability to articulate concisely under pressure. These questions come at the end of an interview round or during a screening call. Short, confident answers win.

---

## React Core

### Q: What is JSX?
**A:** JSX is syntactic sugar that compiles to `React.createElement()` calls. It lets you write HTML-like syntax in JavaScript. Each JSX element becomes a plain object describing the UI. Babel or SWC handles the compilation.

### Q: Why can't browsers read JSX directly?
**A:** JSX isn't valid JavaScript. It needs to be transpiled by Babel or SWC into `React.createElement()` calls — standard JS function calls — before the browser can execute it.

### Q: What are React Fragments?
**A:** `<React.Fragment>` (or `<>...</>`) lets you return multiple elements from a component without adding an extra DOM node. Useful when a wrapper `<div>` would break CSS layouts (flexbox, grid).

### Q: What is the difference between `state` and `props`?
**A:** Props are read-only data passed from parent to child. State is mutable data owned by the component itself. Props flow down; state changes trigger re-renders of the owning component and its subtree.

### Q: What does `React.createElement` return?
**A:** A plain JavaScript object — a React element — describing what to render. Something like `{ type: 'div', props: { children: 'Hello' }, key: null, ref: null }`. This is what React uses to build its virtual representation of the UI.

### Q: Why does React need a `key` prop in lists?
**A:** Keys help React identify which items changed, were added, or removed during reconciliation. Without stable keys, React diffs by index, which breaks when items reorder or when items have internal state (inputs, selections).

---

## Hooks

### Q: Can you use hooks inside conditions or loops?
**A:** No. Hooks rely on call order. React matches each hook call to its stored state by position. Conditional or looped hook calls shift the order and corrupt state. Always call hooks at the top level of the component.

### Q: What's the difference between `useState` and `useRef`?
**A:** `useState` stores a value that triggers re-renders when updated. `useRef` stores a mutable value that persists across renders but does NOT trigger re-renders. Use `useRef` for DOM access, previous values, timers, and any value you want to read without causing a render.

### Q: When does `useEffect` cleanup run?
**A:** Before the effect runs again with new dependencies, AND when the component unmounts. If deps are `[userId]` and userId changes from 1 to 2: cleanup for userId=1 runs, then effect for userId=2 runs.

### Q: What's the difference between `useMemo` and `useCallback`?
**A:** `useMemo` caches a computed **value**. `useCallback` caches a **function reference**. `useCallback(fn, deps)` is equivalent to `useMemo(() => fn, deps)`.

### Q: What is a custom hook?
**A:** A JavaScript function whose name starts with `use` and calls other hooks. It extracts reusable stateful logic. Each component using the hook gets its own isolated copy of the state.

### Q: Can a custom hook use other custom hooks?
**A:** Yes. Custom hooks are composable. `useAuth` can call `useFetch`, which calls `useState` and `useEffect`. The rules of hooks apply at every level.

---

## Rendering

### Q: Does a parent re-rendering always cause children to re-render?
**A:** Yes, by default. React re-renders the entire subtree. `React.memo` on the child can skip the re-render if props haven't changed. The composition pattern (children-as-props) is another way to avoid this.

### Q: What triggers a re-render?
**A:** Three things only: (1) Own state changes. (2) Parent re-renders. (3) Consumed context value changes. That's it.

### Q: What is reconciliation?
**A:** React's O(n) diffing algorithm. It compares old and new element trees. Different types → tear down and rebuild. Same type → update props and recurse into children. Lists use keys for matching. Output: minimal DOM operations.

### Q: What is the difference between `useEffect` and `useLayoutEffect`?
**A:** Both run after render, but `useEffect` runs asynchronously after browser paint. `useLayoutEffect` runs synchronously after DOM mutations, before paint. Use `useLayoutEffect` to measure DOM or prevent visual flicker.

---

## State Management

### Q: When would you use Redux over Context?
**A:** When state updates frequently and is consumed by many components. Context re-renders ALL consumers on any change. Redux with `useSelector` only re-renders when the selected slice changes. Redux also provides DevTools, middleware, and structured action patterns.

### Q: What is Redux middleware?
**A:** A function that intercepts every dispatched action before it reaches the reducer. Used for side effects: `redux-thunk` for async logic, `redux-logger` for logging actions. The chain: `dispatch → middleware → reducer → store update`.

### Q: What does `createAsyncThunk` do?
**A:** It generates three action types (`pending`, `fulfilled`, `rejected`) and returns a thunk function that dispatches them at the right time during an async operation. It standardizes the async action pattern in Redux Toolkit.

### Q: Can Redux state contain functions?
**A:** It shouldn't. Redux state should be serializable (JSON-safe) because DevTools, persistence, and time-travel debugging all depend on serialization. Functions, Promises, class instances — none of these belong in the store.

---

## Performance

### Q: What does `React.memo` do?
**A:** Wraps a component to skip re-rendering if its props haven't changed (shallow comparison). Only useful if the parent re-renders frequently but the child's props stay the same. Broken by unstable function/object references.

### Q: How do you optimize a list of 10,000 items?
**A:** Virtualization (react-window or react-virtualized). Only render visible rows. Combine with `React.memo` on each row, stable callbacks via `useCallback`, and debounced filtering/searching.

### Q: What is code splitting?
**A:** Breaking your JavaScript bundle into smaller chunks loaded on demand. In React: `React.lazy()` + `Suspense`. Typically applied at the route level so each page loads its own chunk.

### Q: What is debouncing vs throttling?
**A:** Debounce: execute after the user stops acting (search input — fire after 300ms of no typing). Throttle: execute at most once per interval (scroll handler — fire at most once every 200ms).

---

## Forms

### Q: Controlled vs uncontrolled component?
**A:** Controlled: React state drives the input value. Every keystroke updates state via `onChange`. Uncontrolled: the DOM owns the value. React reads it via `ref` when needed (usually on submit).

### Q: Why is `value` without `onChange` a problem?
**A:** React locks the input to the provided `value`. The user physically cannot type because every keystroke is overridden. React warns about this: "You provided a `value` prop without an `onChange` handler."

---

## Error Handling

### Q: What are Error Boundaries?
**A:** Class components that catch JavaScript errors during rendering, in lifecycle methods, and in constructors of the whole tree below them. They display a fallback UI instead of a blank page. They don't catch errors in event handlers, async code, or SSR.

### Q: Why can't you make an Error Boundary with hooks?
**A:** There's no hook equivalent of `componentDidCatch` or `getDerivedStateFromError`. Error boundaries require class component lifecycle methods. This is the one use case where class components are still required.

---

## Real-World / Production

### Q: How do you handle a memory leak in React?
**A:** Identify the source (timer, listener, subscription, or pending async operation that sets state after unmount). Fix by returning cleanup functions in `useEffect` — `clearInterval`, `removeEventListener`, `ws.close()`, `controller.abort()`.

### Q: What causes a stale closure?
**A:** When a function created during an earlier render captures old state/prop values. Common in `setTimeout`, `setInterval`, and `useEffect` callbacks with empty/missing dependency arrays. Fix: functional updates (`setPrev => prev + 1`), refs, or correct dependency arrays.

### Q: How do you avoid race conditions in data fetching?
**A:** AbortController — cancel the previous request when a new one starts. Or a boolean flag in the cleanup to ignore stale responses. Or a request ID counter to check if the response matches the latest request.

### Q: What is the composition pattern?
**A:** Passing components as `children` or props to a parent. Since the children are created by the grandparent, they don't re-render when the parent's state changes — their React element reference is stable. It's a zero-cost alternative to `React.memo`.

### Q: How would you debug a component rendering more than expected?
**A:** (1) React DevTools → Highlight Updates. (2) Profiler to see which renders are unnecessary. (3) `useWhyDidYouUpdate` custom hook to identify which prop changes. (4) Check for unstable function/object references passed as props. (5) Fix with `React.memo`, `useCallback`, or the composition pattern.

### Q: What is `startTransition`?
**A:** A React 18 API that marks a state update as low-priority. The UI stays responsive while React works on the transition in the background. If a higher-priority update comes in (like typing), React can interrupt the transition. Used for expensive re-renders like filtering large lists.

### Q: What is `Suspense`?
**A:** A component that lets you declaratively handle loading states. Wrap lazy-loaded components or data-fetching components in `<Suspense fallback={<Loading />}>`. When the child "suspends" (hasn't loaded yet), React shows the fallback. When ready, React replaces the fallback with the actual content.

### Q: What is `dangerouslySetInnerHTML` and when would you use it?
**A:** React's escape hatch to inject raw HTML into the DOM. Named "dangerously" because it bypasses React's XSS protections. Use only for trusted HTML — like content from a CMS that's already sanitized server-side. Always sanitize untrusted input with a library like DOMPurify first.

---

## Quick Comparison Tables

### `useEffect` vs `useLayoutEffect`

| Feature | `useEffect` | `useLayoutEffect` |
|---|---|---|
| Timing | After paint | Before paint |
| Blocking | Non-blocking | Blocks paint |
| Use case | API calls, subscriptions | DOM measurement, preventing flicker |

### Context vs Redux

| Feature | Context | Redux |
|---|---|---|
| Re-render scope | All consumers | Only selected-slice consumers |
| DevTools | None | Full action log + time travel |
| Middleware | None | Thunk, Saga, custom |
| Boilerplate | Minimal | More (but RTK reduces it) |
| Best for | Theme, locale, auth | Complex business state |

### `useMemo` vs `useCallback` vs `React.memo`

| Tool | Caches | Purpose |
|---|---|---|
| `useMemo` | A computed value | Skip expensive calculations |
| `useCallback` | A function reference | Stabilize callbacks for `React.memo` children |
| `React.memo` | A component render | Skip re-rendering if props unchanged |

### Controlled vs Uncontrolled

| Feature | Controlled | Uncontrolled |
|---|---|---|
| State owner | React | DOM |
| Value access | `state` variable | `ref.current.value` |
| Real-time validation | Yes | No |
| Performance (many fields) | Slower (re-render per keystroke) | Faster |
| File inputs | Not supported | Required |

---

*Previous: [← Part 9 — Common Interview Traps](./09-Common-Interview-Traps.md)* | *[Back to README →](./README.md)*

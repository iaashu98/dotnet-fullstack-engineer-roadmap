# Part 6 — TypeScript with React

> **Rapid Fire React Interview Handbook — Fullstack Engineer (3-4 YOE)**

---

## Question 47: Typing Props

### 🔹 What
Define the shape of props using TypeScript interfaces or type aliases. This is the foundation of type-safe React.

### 🔹 Why
Props are your component's API contract. TypeScript catches invalid props at compile time instead of runtime. You get autocomplete, refactoring support, and self-documenting component interfaces.

### 🔹 When
**Always type your props.** No exceptions.

### 🔹 Example

```tsx
// Interface for props
interface OrderCardProps {
  order: Order;
  onSelect: (id: string) => void;
  variant?: 'compact' | 'detailed';  // Optional prop with union type
  className?: string;
}

function OrderCard({ order, onSelect, variant = 'compact', className }: OrderCardProps) {
  return (
    <div className={`order-card ${variant} ${className ?? ''}`} onClick={() => onSelect(order.id)}>
      <h3>{order.id}</h3>
      {variant === 'detailed' && <p>{order.description}</p>}
    </div>
  );
}

// Children prop
interface LayoutProps {
  children: React.ReactNode;  // Anything renderable
  sidebar?: React.ReactNode;
}

// Extending HTML attributes
interface ButtonProps extends React.ButtonHTMLAttributes<HTMLButtonElement> {
  variant: 'primary' | 'secondary' | 'danger';
  loading?: boolean;
}

function Button({ variant, loading, children, ...rest }: ButtonProps) {
  return (
    <button className={`btn-${variant}`} disabled={loading} {...rest}>
      {loading ? <Spinner /> : children}
    </button>
  );
}
// Usage: <Button variant="primary" onClick={...} type="submit">Save</Button>
// All native button props are available via the spread
```

### 🔹 Common Interview Traps

1. **"Interface vs type for props"** — Both work. Interfaces are extendable (`extends`), types support unions. Convention: use interfaces for props, types for unions/intersections.
2. **"React.ReactNode vs React.ReactElement"** — `ReactNode` includes strings, numbers, null, arrays, elements. `ReactElement` is only JSX elements. Use `ReactNode` for `children`.
3. **"Optional vs default value"** — `variant?: 'a' | 'b'` means it can be undefined. Use destructuring default: `{ variant = 'a' }` to set a default.

---

## Question 48: Typing State

### 🔹 What
TypeScript infers state types from `useState` initial values. For complex types or when the initial value doesn't represent the full type, provide explicit generics.

### 🔹 Example

```tsx
// Inference works for simple types
const [count, setCount] = useState(0);              // number
const [name, setName] = useState('');                // string
const [active, setActive] = useState(false);         // boolean

// Explicit typing needed for complex/nullable types
const [user, setUser] = useState<User | null>(null);
const [orders, setOrders] = useState<Order[]>([]);

// Discriminated union for async state (strongly recommended)
type LoadState<T> =
  | { status: 'idle' }
  | { status: 'loading' }
  | { status: 'success'; data: T }
  | { status: 'error'; error: string };

const [state, setState] = useState<LoadState<Order>>({ status: 'idle' });

// TypeScript narrows the type inside switch/if
if (state.status === 'success') {
  console.log(state.data); // TypeScript knows 'data' exists here
}
```

### 🔹 Common Interview Traps

1. **"useState(null) infers null"** — Yes, and you can never set it to anything else. Use `useState<User | null>(null)`.
2. **"useState([]) infers never[]"** — Use `useState<Item[]>([])` for typed arrays.

---

## Question 49: Generics in Components

### 🔹 What
Generic components work with any data type while maintaining type safety. The type is specified by the consumer, not the component.

### 🔹 Why
Reusable components (tables, lists, select dropdowns, autocompletes) shouldn't be tied to a specific data type.

### 🔹 Example

```tsx
// Generic list component
interface ListProps<T> {
  items: T[];
  renderItem: (item: T) => React.ReactNode;
  keyExtractor: (item: T) => string;
  emptyMessage?: string;
}

function List<T>({ items, renderItem, keyExtractor, emptyMessage }: ListProps<T>) {
  if (items.length === 0) return <p>{emptyMessage ?? 'No items'}</p>;
  return (
    <ul>
      {items.map(item => (
        <li key={keyExtractor(item)}>{renderItem(item)}</li>
      ))}
    </ul>
  );
}

// Usage — TypeScript infers T from items
<List
  items={orders}          // T = Order
  renderItem={o => <span>{o.id}: {o.total}</span>}  // o is Order
  keyExtractor={o => o.id}
/>

// Generic select component
interface SelectProps<T> {
  options: T[];
  value: T | null;
  onChange: (value: T) => void;
  getLabel: (item: T) => string;
  getKey: (item: T) => string;
}

function Select<T>({ options, value, onChange, getLabel, getKey }: SelectProps<T>) {
  return (
    <select
      value={value ? getKey(value) : ''}
      onChange={e => {
        const selected = options.find(o => getKey(o) === e.target.value);
        if (selected) onChange(selected);
      }}
    >
      <option value="">Select...</option>
      {options.map(o => (
        <option key={getKey(o)} value={getKey(o)}>{getLabel(o)}</option>
      ))}
    </select>
  );
}
```

### 🔹 Common Interview Traps

1. **"Generic components with JSX — arrow function syntax"** — `<T,>` (trailing comma) is needed in `.tsx` files to disambiguate from JSX: `const List = <T,>(props: Props<T>) => ...`.
2. **"Can you constrain generics?"** — Yes: `function List<T extends { id: string }>` ensures items have an `id`.

---

## Question 50: React.FC vs Normal Function

### 🔹 What

```tsx
// React.FC (Function Component)
const OrderCard: React.FC<OrderCardProps> = ({ order, onSelect }) => { ... };

// Normal function (recommended)
function OrderCard({ order, onSelect }: OrderCardProps) { ... }
```

### 🔹 Why Normal Function Is Preferred
1. **`React.FC` implicitly includes `children`** (pre-React 18 types) — misleading if your component doesn't accept children.
2. **Harder to use with generics** — `React.FC<Props<T>>` is awkward. Normal functions support generics naturally.
3. **Return type is too broad** — `React.FC` returns `ReactElement | null`. Normal functions can be more precise.
4. **Hoisting** — Function declarations are hoisted, function expressions (const) are not.

### 🔹 When
**Use normal function declarations.** The React community has moved away from `React.FC`. Even the React team doesn't recommend it.

### 🔹 Common Interview Traps

1. **"React.FC is required"** — No. It's entirely optional and widely discouraged.
2. **"React.FC provides children typing"** — In React 18 types, `React.FC` no longer implicitly includes `children`. Explicitly type it in your props.

---

## Question 51: Typing useRef

### 🔹 What

```tsx
// DOM ref — null initial value
const inputRef = useRef<HTMLInputElement>(null);
// Type: React.RefObject<HTMLInputElement>
// .current is read-only (managed by React)

// Mutable ref — non-null initial value
const timerRef = useRef<number>(0);
// Type: React.MutableRefObject<number>
// .current is writable

// Common pattern: nullable mutable ref
const intervalRef = useRef<ReturnType<typeof setInterval> | null>(null);
```

### 🔹 Example

```tsx
function SearchInput() {
  const inputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    inputRef.current?.focus(); // Auto-focus on mount
  }, []);

  return <input ref={inputRef} placeholder="Search..." />;
}
```

### 🔹 Common Interview Traps

1. **"useRef(null) vs useRef(0)"** — `null` initial value = read-only `.current` (RefObject). Non-null = mutable `.current` (MutableRefObject).
2. **"What types for DOM elements?"** — `HTMLInputElement`, `HTMLDivElement`, `HTMLButtonElement`, etc. Check IDE autocomplete.

---

## Question 52: Typing Events

### 🔹 What

```tsx
// Inline — TypeScript infers the event type
<input onChange={e => setQuery(e.target.value)} />
// e is React.ChangeEvent<HTMLInputElement> — inferred!

// Extracted handler — must type explicitly
const handleChange = (e: React.ChangeEvent<HTMLInputElement>) => {
  setQuery(e.target.value);
};

const handleSubmit = (e: React.FormEvent<HTMLFormElement>) => {
  e.preventDefault();
};

const handleKeyDown = (e: React.KeyboardEvent<HTMLInputElement>) => {
  if (e.key === 'Enter') submit();
};

const handleClick = (e: React.MouseEvent<HTMLButtonElement>) => {
  e.stopPropagation();
};
```

### 🔹 Common Interview Traps

1. **"Use native Event type"** — No. Use React's synthetic types (`React.ChangeEvent`, `React.FormEvent`). They wrap native events with cross-browser consistency.
2. **"Can't remember event types"** — Write the inline handler first, hover over `e` to see the inferred type, then extract.

---

## Question 53: Discriminated Unions in UI State

### 🔹 What
Model mutually exclusive UI states as a **discriminated union** — a union of types where each variant has a literal `status` field. TypeScript narrows the type automatically based on the discriminant.

### 🔹 Why
Boolean flags create impossible states:
```tsx
// BAD — allows impossible combinations
interface State {
  isLoading: boolean;
  isError: boolean;
  data: User | null;
  error: string | null;
}
// Can isLoading AND isError be true simultaneously? What does that mean?
```

### 🔹 Example

```tsx
// GOOD — impossible states are unrepresentable
type UserState =
  | { status: 'idle' }
  | { status: 'loading' }
  | { status: 'success'; data: User }
  | { status: 'error'; error: string };

function UserProfile() {
  const [state, setState] = useState<UserState>({ status: 'idle' });

  // TypeScript knows exactly which fields exist in each branch
  switch (state.status) {
    case 'idle':
      return <p>Enter a user ID to search</p>;
    case 'loading':
      return <Spinner />;
    case 'success':
      return <div>{state.data.name}</div>;  // .data is guaranteed to exist
    case 'error':
      return <div className="error">{state.error}</div>; // .error is guaranteed
  }
}

// Modal state example
type ModalState =
  | { type: 'closed' }
  | { type: 'confirm'; title: string; onConfirm: () => void }
  | { type: 'form'; formData: FormData; onSubmit: (data: FormData) => void }
  | { type: 'alert'; message: string };
```

### 🔹 Common Interview Traps

1. **"Just use booleans"** — Leads to 2^n possible combinations, most invalid. Discriminated unions make impossible states unrepresentable.
2. **"This is over-engineering"** — For a simple loading indicator, maybe. For complex UI flows (wizard, multi-step forms, modals), this is essential.

---

## Question 54: Common TypeScript Traps in React

### 🔹 What
Pitfalls specific to using TypeScript with React:

### 🔹 Example

```tsx
// TRAP 1: Using 'any' defeats the purpose
const handleClick = (e: any) => { ... }; // ❌ Loses all type safety
const handleClick = (e: React.MouseEvent<HTMLButtonElement>) => { ... }; // ✅

// TRAP 2: Inline objects in JSX create new references every render
<Child style={{ color: 'red' }} />  // New object every render → breaks memo
// FIX: Hoist or useMemo
const style = useMemo(() => ({ color: 'red' }), []);
<Child style={style} />

// TRAP 3: Type assertion vs type narrowing
const data = response as User; // ❌ Assertion — no runtime check, could crash
// ✅ Runtime validation
function isUser(data: unknown): data is User {
  return typeof data === 'object' && data !== null && 'name' in data;
}
if (isUser(data)) { /* safe to use data.name */ }

// TRAP 4: Forgetting to type custom hook return
function useAuth() {
  const [user, setUser] = useState<User | null>(null);
  const login = async (credentials: Credentials) => { ... };
  const logout = () => { ... };

  // ❌ Return as array — TypeScript can't distinguish types
  return [user, login, logout]; // (User | Function)[]

  // ✅ Return as object — each field has its own type
  return { user, login, logout };

  // ✅ Or use 'as const' for tuple return
  return [user, login, logout] as const;
}

// TRAP 5: Non-null assertion on refs
const ref = useRef<HTMLInputElement>(null);
ref.current!.focus(); // ❌ '!' suppresses null check — could crash
ref.current?.focus();  // ✅ Optional chaining — safe
```

### 🔹 Common Interview Traps

1. **"Type assertions are type-safe"** — No. `as User` tells TypeScript "trust me" without any runtime check. Use type guards for actual safety.
2. **"any is fine in event handlers"** — No. Use proper React event types. `any` disables the entire value of TypeScript.
3. **"Avoid generics, they're too complex"** — Generics are essential for reusable, type-safe components. Learn them, don't avoid them.

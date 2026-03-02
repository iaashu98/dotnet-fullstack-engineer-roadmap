# Part 3 — Signals & State (Angular 18/19 Focus)

> **Rapid Fire Angular Interview Handbook — Fullstack Developer (2-3 YOE)**
> Angular 18/19 · Standalone · Signals · Modern Control Flow

---

## Question 23: What Are Signals?

### 🔹 What
A **Signal** is a reactive primitive — a wrapper around a value that notifies Angular when the value changes. Think of it like a C# `INotifyPropertyChanged` but automatic and built into Angular's rendering engine.

```typescript
import { signal, computed, effect } from '@angular/core';

const count = signal(0);       // Create a signal with initial value 0
console.log(count());          // Read: call it like a function → 0
count.set(5);                  // Write: set a new value
count.update(v => v + 1);      // Write: update based on current value → 6
```

### 🔹 Why
Zone.js detects "something async happened" and checks EVERYTHING. Signals tell Angular "THIS value changed" so Angular updates ONLY the bindings that read that signal.

```
 Zone.js:   "Event happened" → check 200 components → find 3 changes → update
 Signals:   "count changed"  → update 3 bindings that read count → done
```

### 🔹 How — Signals Under the Hood

```
 signal(0)
   │
   ├── Stores the value (0)
   ├── Maintains a set of CONSUMERS (bindings that read this signal)
   │   ├── Template binding: {{ count() }}
   │   ├── Computed signal: total = computed(() => count() * price())
   │   └── Effect: effect(() => console.log(count()))
   │
   └── When set/update is called:
       ├── Update stored value
       ├── Mark all consumers as DIRTY
       └── Schedule Angular to re-check dirty bindings
```

### 🔹 Example

```typescript
@Component({
  selector: 'app-cart',
  standalone: true,
  template: `
    <h2>Shopping Cart</h2>
    @for (item of cartItems(); track item.id) {
      <div class="cart-item">
        <span>{{ item.name }}</span>
        <span>{{ item.price | currency }}</span>
        <button (click)="removeItem(item.id)">Remove</button>
      </div>
    } @empty {
      <p>Your cart is empty.</p>
    }
    <hr />
    <p><strong>Total: {{ total() | currency }}</strong></p>
    <p>Items: {{ itemCount() }}</p>
  `
})
export class CartComponent {
  cartItems = signal<CartItem[]>([]);

  // Derived state — automatically recalculates when cartItems changes
  total = computed(() =>
    this.cartItems().reduce((sum, item) => sum + item.price, 0)
  );

  itemCount = computed(() => this.cartItems().length);

  addItem(item: CartItem) {
    this.cartItems.update(items => [...items, item]);
  }

  removeItem(id: number) {
    this.cartItems.update(items => items.filter(i => i.id !== id));
  }
}
```

### 🔹 Common Interview Traps

1. **"Signals are just fancy variables"** — No. Signals track which bindings read them and notify Angular when they change. Assigning a regular property doesn't notify anything.
2. **"signal.set() triggers change detection for the whole tree"** — No. It only marks the specific bindings that read that signal as dirty. That's the performance benefit over Zone.js.

---

## Question 24: How Signals Differ from RxJS

### 🔹 What

| Aspect | Signal | RxJS Observable |
|--------|--------|----------------|
| **Nature** | Synchronous value container | Asynchronous event stream |
| **Current value** | Always has one (call `signal()`) | Not guaranteed (cold observables have none until subscribed) |
| **Reading** | `count()` — synchronous, immediate | `.subscribe()` — async callback |
| **Subscription** | No manual subscriptions. Angular reads signals in templates automatically. | Must subscribe (`.subscribe()`) and UNSUBSCRIBE |
| **Memory leaks** | None — no subscriptions | Yes — forgotten `.subscribe()` = memory leak |
| **Use case** | Synchronous state: properties, form values, UI state | Async events: HTTP, WebSocket, user input streams, complex async composition |
| **Template usage** | `{{ count() }}` | `{{ data$ \| async }}` |

### 🔹 When to Use Which

```
 Use Signals when:                   Use RxJS when:
 ├── UI state (isOpen, selectedId)   ├── HTTP calls (single request → response)
 ├── Form values                     ├── WebSocket streams
 ├── Computed/derived state          ├── Complex event composition
 ├── Component-local state           │   (debounce + switchMap + distinctUntilChanged)
 └── Shared state across components  ├── Time-based operations
                                     └── Coordinating multiple async sources
```

### 🔹 Common Interview Traps

1. **"Signals replace RxJS"** — No. Signals replace BehaviorSubject/ReplaySubject(1) for synchronous state. RxJS is still needed for async streams and complex operators.
2. **"Signals push values like observables"** — Signals are pull-based. Angular PULLS the value when it checks the template. RxJS is push-based — values are pushed to subscribers.

---

## Question 25: signal()

### 🔹 What
Creates a writable signal — a reactive container for a value.

### 🔹 How

```typescript
// Primitive values
const isLoading = signal(false);
const searchTerm = signal('');
const pageSize = signal(25);

// Object values — MUST create new references for changes to propagate
const selectedUser = signal<User | null>(null);

// Reading
const loading = isLoading(); // → false

// Writing
isLoading.set(true);                         // Replace value
searchTerm.update(prev => prev.trim());      // Transform based on current value

// Objects — create new reference
selectedUser.update(user =>
  user ? { ...user, status: 'active' } : null
);
```

### 🔹 Common Interview Traps

1. **"signal.set() doesn't trigger if the value is the same"** — Actually, by default `signal.set(5)` when value is already 5 WILL mark consumers as dirty. Angular uses `Object.is()` for equality. Use custom `equal` option to optimize: `signal(0, { equal: (a, b) => Math.abs(a - b) < 0.01 })`.
2. **"Mutating signal objects works"** — No. `user().name = 'John'` mutates the existing object. Consumers won't be notified because the signal still holds the same reference. Always create a new object.

---

## Question 26: computed()

### 🔹 What
A **computed signal** derives its value from other signals. It's automatically recalculated ONLY when its dependencies change. Think of it as a formula cell in a spreadsheet.

### 🔹 How

```typescript
const price = signal(100);
const quantity = signal(3);
const taxRate = signal(0.18);

// Computed — recalculates when price, quantity, or taxRate changes
const subtotal = computed(() => price() * quantity());
const tax = computed(() => subtotal() * taxRate());
const total = computed(() => subtotal() + tax());

// Read it
console.log(total()); // → 354

// Change a dependency
quantity.set(5);
console.log(total()); // → 590 — all computeds recalculated automatically
```

### 🔹 Why
Avoids manual synchronization of derived data. In the old world:
```typescript
// ❌ Old way — manual synchronization
this.subtotal = this.price * this.quantity; // Must recalculate everywhere price/quantity changes
```

With `computed`, you declare the relationship ONCE and Angular keeps it in sync.

### 🔹 Key Properties
- **Lazy** — Only recalculated when READ (not when dependencies change).
- **Memoized** — Returns cached value if dependencies haven't changed.
- **Read-only** — You can't `.set()` a computed. Its value is derived.
- **Glitch-free** — If A and B both change before a computed(A+B) is read, it reads both new values. No intermediate state.

### 🔹 Common Interview Traps

1. **"computed() runs immediately when a dependency changes"** — No. It's LAZY. It marks itself dirty but only recalculates when someone reads it.
2. **"computed signals are read-write"** — No. They are READ-ONLY. You change a computed by changing its source signals.

---

## Question 27: effect()

### 🔹 What
An **effect** runs a side-effect function whenever any signal it reads changes. It's for actions that need to happen when state changes: logging, analytics, localStorage sync, DOM manipulation.

### 🔹 How

```typescript
@Component({ ... })
export class SettingsComponent {
  theme = signal<'light' | 'dark'>('light');
  fontSize = signal(14);

  constructor() {
    // Effect runs whenever theme or fontSize changes
    effect(() => {
      const currentTheme = this.theme();
      const size = this.fontSize();
      document.body.classList.toggle('dark-theme', currentTheme === 'dark');
      document.body.style.fontSize = `${size}px`;
      console.log(`Theme: ${currentTheme}, Font: ${size}px`);
    });

    // Effect for persisting to localStorage
    effect(() => {
      localStorage.setItem('user-prefs', JSON.stringify({
        theme: this.theme(),
        fontSize: this.fontSize()
      }));
    });
  }
}
```

### 🔹 When
- **Sync to external systems** — localStorage, analytics, DOM API.
- **Logging/debugging** — Log signal changes during development.
- **NOT for setting other signals** — That's what `computed` is for.

### 🔹 Common Interview Traps

1. **"Use effect to update other signals"** — Anti-pattern. Angular warns against it. Use `computed()` for derived state. Effects are for side effects outside Angular (DOM, localStorage, network).
2. **"Effects run on every CD cycle"** — No. Effects run only when a signal they READ changes. Unrelated signals don't trigger the effect.
3. **"Effects must be manually cleaned up"** — Effects created in an injection context (constructor, or with `inject()`) are automatically cleaned up when the component is destroyed. Effects created outside need manual cleanup via the returned `EffectRef`.

---

## Question 28: Signal-Based State Management

### 🔹 What
For small-to-medium apps, signals replace the need for NgRx or other state management libraries. A simple service with signals works.

### 🔹 How — State Service Pattern

```typescript
// auth.state.ts — Singleton state service
@Injectable({ providedIn: 'root' })
export class AuthState {
  // Private writable signals
  private _currentUser = signal<User | null>(null);
  private _isLoading = signal(false);

  // Public read-only signals
  readonly currentUser = this._currentUser.asReadonly();
  readonly isLoading = this._isLoading.asReadonly();
  readonly isAuthenticated = computed(() => this._currentUser() !== null);
  readonly userRole = computed(() => this._currentUser()?.role ?? 'guest');

  private http = inject(HttpClient);

  login(credentials: LoginRequest): Observable<User> {
    this._isLoading.set(true);
    return this.http.post<User>('/api/auth/login', credentials).pipe(
      tap(user => {
        this._currentUser.set(user);
        this._isLoading.set(false);
      }),
      catchError(err => {
        this._isLoading.set(false);
        return throwError(() => err);
      })
    );
  }

  logout() {
    this._currentUser.set(null);
  }
}
```

```typescript
// Used in any component — no subscriptions needed
@Component({
  template: `
    @if (auth.isAuthenticated()) {
      <p>Welcome, {{ auth.currentUser()!.name }}</p>
      <button (click)="auth.logout()">Logout</button>
    } @else {
      <app-login-form />
    }
  `
})
export class HeaderComponent {
  auth = inject(AuthState);
}
```

### 🔹 Common Interview Traps

1. **"You always need NgRx"** — No. For most apps with 2-3 developers, signal-based services are sufficient. NgRx adds complexity (actions, reducers, effects, selectors) that's only justified for large teams with complex state interactions.
2. **"asReadonly() prevents mutation of objects inside"** — `asReadonly()` makes the signal read-only (no `.set()` or `.update()`). But if the value is an object, the object itself can still be mutated. Use immutable patterns.

---

## Question 29: Converting Observable to Signal

### 🔹 What
`toSignal()` converts an Observable into a Signal. `toObservable()` does the reverse.

### 🔹 How

```typescript
import { toSignal, toObservable } from '@angular/core/rxjs-interop';

@Component({ ... })
export class UserListComponent {
  private http = inject(HttpClient);

  // Convert Observable → Signal
  users = toSignal(
    this.http.get<User[]>('/api/users'),
    { initialValue: [] } // Required — signals must always have a value
  );

  // Use in template directly — no async pipe needed
  // {{ users().length }}

  // Convert Signal → Observable (when you need operators)
  searchTerm = signal('');
  searchTerm$ = toObservable(this.searchTerm);

  searchResults = toSignal(
    this.searchTerm$.pipe(
      debounceTime(300),
      distinctUntilChanged(),
      switchMap(term => this.http.get<User[]>(`/api/users?q=${term}`))
    ),
    { initialValue: [] }
  );
}
```

### 🔹 When

| Scenario | Use |
|----------|-----|
| Display API data in template | `toSignal(http.get(...))` |
| Need RxJS operators for complex streams | Keep as Observable, use `async` pipe or `toSignal` at the end |
| State that both signals and observables need | Mix: signal for state, `toObservable` for reactive streams |

### 🔹 Common Interview Traps

1. **"toSignal subscribes automatically"** — Yes! It subscribes immediately and unsubscribes when the component is destroyed (if called in injection context). No manual subscribe/unsubscribe.
2. **"toSignal always needs initialValue"** — Without `initialValue`, the signal type is `T | undefined`. With `initialValue`, it's `T`. Most of the time, provide an initial value to avoid undefined checks.

---

## Question 30: When NOT to Use Signals

### 🔹 What
Signals aren't always the answer:

1. **Complex async pipelines** — Debounce + switchMap + retry + error recovery → RxJS is designed for this. Signals have no operators.
2. **WebSocket / event streams** — Continuous streams of events are naturally Observable. Signals are for discrete state.
3. **Orchestrating multiple async sources** — `forkJoin`, `combineLatest`, `race` — these are RxJS primitives with no signal equivalent.
4. **One-shot async operations** — HTTP calls that don't need to be reactive state. Just subscribe, process, done.

### 🔹 Decision Framework

```
 Is it state that the template reads?
 ├── YES → signal() or computed()
 │   └── Does it need async operators (debounce, switchMap)?
 │       ├── YES → Observable → toSignal() at the end
 │       └── NO → Pure signal
 └── NO → Observable (fire-and-forget HTTP, background processing)
```

### 🔹 Common Interview Traps

1. **"Replace all Observables with Signals"** — Overkill. Replace BehaviorSubject-style state with signals. Keep complex async flows as Observables.
2. **"Signals are better than RxJS"** — Different tools for different problems. Signals = synchronous state. RxJS = async streams. They complement each other.

# Part 6 — RxJS & Async

> **Rapid Fire Angular Interview Handbook — Fullstack Developer (2-3 YOE)**
> Angular 18/19 · Standalone · Signals · Modern Control Flow

---

## Question 44: What Is RxJS Really?

### 🔹 What
RxJS is a library for composing **asynchronous event streams** using Observables. Think of it as LINQ for async events.

In .NET terms: `IObservable<T>` + a massive operator library. An Observable is a stream of values over time — clicks, HTTP responses, WebSocket messages, timer ticks.

### 🔹 Why Angular Uses It
- **HttpClient** returns Observables (not Promises).
- **Router events** are Observables.
- **Form value changes** are Observables.
- **Component communication** via Subjects.

### 🔹 How — Mental Model

```
 Observable is a STREAM:
 ─── value1 ──── value2 ─── value3 ──── complete ──→

 Like a conveyor belt:
 Items appear over time → each item is processed → belt ends

 Observer subscribes and receives:
 next(value1) → next(value2) → next(value3) → complete()
                                              or error(err)
```

### 🔹 Common Interview Traps

1. **"Observables are like Promises"** — Promises emit ONE value. Observables emit ZERO or MORE values over time. Promises are eager (start immediately). Observables are lazy (start on subscribe).
2. **"RxJS is required for everything"** — With Signals, many RxJS use cases (simple state management) are simpler without RxJS. RxJS shines for complex async flows.

---

## Question 45: Cold vs Hot Observables

### 🔹 What

| Type | Behavior | Example |
|------|----------|---------|
| **Cold** | Each subscriber gets its OWN execution. Subscribing 3 times = 3 HTTP calls. | `http.get()`, `of()`, `from()` |
| **Hot** | All subscribers share ONE execution. The source emits regardless of subscribers. | `Subject`, `fromEvent(button, 'click')`, WebSocket |

### 🔹 How

```typescript
// COLD — each subscribe triggers a new HTTP request
const users$ = this.http.get<User[]>('/api/users');
users$.subscribe(console.log); // HTTP call #1
users$.subscribe(console.log); // HTTP call #2 (separate!)

// HOT — all subscribers get the same values
const clicks$ = fromEvent(document, 'click');
clicks$.subscribe(e => console.log('Subscriber A', e));
clicks$.subscribe(e => console.log('Subscriber B', e));
// Both receive the SAME click events

// Make cold → hot with shareReplay
const sharedUsers$ = this.http.get<User[]>('/api/users').pipe(
  shareReplay(1) // Cache the last result, share with all subscribers
);
sharedUsers$.subscribe(console.log); // HTTP call #1
sharedUsers$.subscribe(console.log); // Uses cached result — NO new request
```

### 🔹 Common Interview Traps

1. **"http.get() only fires once"** — Only if subscribed once. Each `.subscribe()` fires a new request. Use `shareReplay(1)` to share.
2. **"shareReplay prevents memory leaks"** — `shareReplay(1)` keeps a reference to the source. Use `shareReplay({ bufferSize: 1, refCount: true })` to auto-unsubscribe when no subscribers remain.

---

## Question 46: Subject Types

### 🔹 What

| Subject | Behavior | Use Case |
|---------|----------|----------|
| **Subject** | No initial value. Subscribers only get values emitted AFTER they subscribe. | Event bus, notifications |
| **BehaviorSubject** | Has an initial value. New subscribers immediately get the CURRENT value. | State management (being replaced by Signals) |
| **ReplaySubject** | No required initial value. Replays last N values to new subscribers. | Caching, audit log |
| **AsyncSubject** | Only emits the LAST value, and only when complete. | Rarely used. One-shot results. |

### 🔹 How

```typescript
// BehaviorSubject — always has a current value (like Signal!)
const currentUser$ = new BehaviorSubject<User | null>(null);
currentUser$.next(loggedInUser); // Set value
currentUser$.getValue();         // Get current value synchronously

// In Modern Angular — replace with Signal:
const currentUser = signal<User | null>(null);
currentUser.set(loggedInUser);
currentUser();                   // Same thing, cleaner
```

### 🔹 Common Interview Traps

1. **"Use BehaviorSubject for all state"** — In Angular 18+, Signals are simpler for synchronous state. BehaviorSubject requires `.subscribe()` and cleanup. Signals don't.
2. **"Subjects are multicast automatically"** — Yes. Unlike regular Observables (cold), Subjects are hot and multicast by default.

---

## Question 47: Essential Operators

### 🔹 What — The Operators You Must Know

**map** — Transform each value:
```typescript
this.http.get<UserResponse>('/api/user').pipe(
  map(response => response.data.name) // Extract name from response
);
```

**switchMap** — Cancel previous, use latest:
```typescript
// SEARCH: User types → cancel previous search → new search
this.searchControl.valueChanges.pipe(
  debounceTime(300),
  distinctUntilChanged(),
  switchMap(term => this.searchService.search(term)) // Previous HTTP canceled!
);
```

**mergeMap** — Run in parallel (don't cancel):
```typescript
// BULK DELETE: Delete each item concurrently
from(selectedIds).pipe(
  mergeMap(id => this.orderService.delete(id)) // All run in parallel
);
```

**concatMap** — Run sequentially (order matters):
```typescript
// SEQUENTIAL UPLOADS: Upload one at a time, in order
from(files).pipe(
  concatMap(file => this.uploadService.upload(file)) // One at a time, in order
);
```

**debounceTime** — Wait for pause in emissions:
```typescript
// INPUT: Wait 300ms after user stops typing
searchInput.valueChanges.pipe(
  debounceTime(300) // Only emit when 300ms has passed with no new value
);
```

**distinctUntilChanged** — Skip consecutive duplicates:
```typescript
// Don't search again if the term is the same
searchInput.valueChanges.pipe(
  distinctUntilChanged() // "abc" → "abc" → skipped
);
```

### 🔹 The switchMap/mergeMap/concatMap Decision

```
 Need to cancel previous?
 ├── YES → switchMap   (search, autocomplete, route param changes)
 └── NO
     ├── Must maintain order?
     │   ├── YES → concatMap  (sequential uploads, ordered processing)
     │   └── NO → mergeMap    (parallel bulk operations, fire-and-forget)
     └── exhaustMap → ignore new while previous is running (form submit)
```

### 🔹 Common Interview Traps

1. **"switchMap cancels the Observable"** — It cancels the INNER Observable (the HTTP call). The outer Observable (valueChanges) stays alive.
2. **"mergeMap is the default choice"** — No. `switchMap` is safer for most cases because it prevents race conditions. Use `mergeMap` only when you truly want parallel execution.

---

## Question 48: Subscription Management & Memory Leaks

### 🔹 What
Every `.subscribe()` creates a subscription. If you don't clean up, the callback runs even after the component is destroyed — memory leak, stale state, ghost API calls.

### 🔹 How — Modern Cleanup Strategies

**Strategy 1: takeUntilDestroyed (Angular 16+) — Recommended**
```typescript
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';

@Component({ ... })
export class OrderListComponent {
  private destroyRef = inject(DestroyRef);

  ngOnInit() {
    this.orderService.getOrders().pipe(
      takeUntilDestroyed(this.destroyRef)
    ).subscribe(orders => this.orders.set(orders));
  }
}
```

**Strategy 2: async pipe — Auto-subscribes and auto-unsubscribes**
```html
@if (orders$ | async; as orders) {
  @for (order of orders; track order.id) {
    <app-order-card [order]="order" />
  }
}
```

**Strategy 3: toSignal — Converts Observable to Signal (auto-cleanup)**
```typescript
orders = toSignal(this.orderService.getOrders(), { initialValue: [] });
// Auto-subscribes, auto-unsubscribes, no cleanup needed
```

**Strategy 4: takeUntil pattern (pre-Angular 16)**
```typescript
private destroy$ = new Subject<void>();

ngOnInit() {
  this.source$.pipe(takeUntil(this.destroy$)).subscribe(...);
}

ngOnDestroy() {
  this.destroy$.next();
  this.destroy$.complete();
}
```

### 🔹 Common Interview Traps

1. **"HTTP Observables don't need unsubscribing"** — Mostly true (they auto-complete). But if the component is destroyed before the response arrives, the callback still fires. Best practice: always use `takeUntilDestroyed` or `async` pipe.
2. **"Memory leaks only happen with intervals"** — Any long-lived Observable (WebSocket, form valueChanges, router events, interval) leaks without cleanup.

---

## Question 49: Async Pipe Internals

### 🔹 What
The `async` pipe subscribes to an Observable (or Promise), unwraps the value for the template, and automatically unsubscribes when the component is destroyed.

### 🔹 How

```html
<!-- async pipe auto-subscribes and auto-unsubscribes -->
@if (users$ | async; as users) {
  <p>{{ users.length }} users loaded</p>
  @for (user of users; track user.id) {
    <span>{{ user.name }}</span>
  }
}

<!-- Multiple uses of same Observable? Use shareReplay to avoid duplicate subscriptions -->
```

### 🔹 Why It's Better Than Manual Subscribe

| Manual Subscribe | Async Pipe |
|-----------------|------------|
| Must unsubscribe manually | Auto-unsubscribes |
| Data stored in component property | Data flows directly to template |
| Risk of memory leak | No memory leak |
| Doesn't trigger OnPush CD | Triggers `markForCheck()` → OnPush friendly |

### 🔹 Common Interview Traps

1. **"Multiple async pipes = multiple subscriptions"** — Yes! `{{ data$ | async }}` used 3 times = 3 subscriptions. Use `shareReplay(1)` on the source or assign once with `@if(data$ | async; as data)`.
2. **"async pipe works with Signals"** — No. Signals are already reactive in templates. Just use `{{ mySignal() }}`. Async pipe is for Observables/Promises only.

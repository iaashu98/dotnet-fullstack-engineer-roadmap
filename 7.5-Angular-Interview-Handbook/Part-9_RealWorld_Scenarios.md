# Part 9 — Real-World Interview Scenarios

> **Rapid Fire Angular Interview Handbook — Fullstack Developer (2-3 YOE)**
> Angular 18/19 · Standalone · Signals · Modern Control Flow

---

## Question 63: Designing Scalable Angular Architecture

### 🔹 What
*"You're starting a new Angular project for a large admin dashboard. 5 developers will work on it. How do you structure it?"*

### 🔹 How — Senior Answer

```
src/app/
├── core/                          # SINGLETON — loaded once
│   ├── auth/                      # AuthService, AuthGuard, AuthInterceptor
│   ├── api/                       # ErrorInterceptor, LoadingInterceptor
│   ├── layout/                    # MainLayout, AuthLayout (shell components)
│   └── core.providers.ts          # All core providers
│
├── shared/                        # REUSABLE UI — imported by features
│   ├── components/                # DataTable, ConfirmDialog, SearchInput
│   ├── directives/                # ClickOutside, InfiniteScroll
│   ├── pipes/                     # TimeAgo, Truncate, StatusBadge
│   └── models/                    # Shared interfaces, DTOs
│
├── features/                      # FEATURE MODULES — lazy loaded
│   ├── dashboard/                 # Standalone, own routes
│   ├── orders/                    # Standalone, own routes
│   ├── users/                     # Standalone, own routes
│   └── settings/                  # Standalone, own routes
│
├── app.component.ts               # Root component (just router-outlet)
├── app.routes.ts                  # Top-level routes
└── app.config.ts                  # Bootstrap configuration
```

**Key decisions:**
- Every feature is **lazy-loaded** — individual route files per feature.
- **core/** is for singletons — never imported twice.
- **shared/** is for UI building blocks — imported by whichever feature needs them.
- Each component is **standalone** + **OnPush**.
- State management via **signal-based services** in core/.

### 🔹 Why This Works
- **Team isolation** — Each developer owns a feature folder.
- **Bundle optimization** — Features load on-demand.
- **No circular dependencies** — core → shared → features (one direction).
- **Easy to find code** — "Where's the order form?" → `features/orders/order-form/`.

---

## Question 64: Fixing Performance Bottleneck in Dashboard

### 🔹 What
*"Your dashboard page takes 3 seconds to become interactive. The page has 8 widgets: charts, tables, stats cards. What's your approach?"*

### 🔹 How — Systematic Diagnosis

**Step 1: Profile with Angular DevTools**
- Open CD Profiler → Record page load → See which components take longest.
- Look for components checked multiple times per cycle.

**Step 2: Profile with Chrome DevTools**
- Performance tab → Identify long JS tasks.
- Network tab → Are there 20+ sequential API calls? (Could be parallelized.)

**Step 3: Common fixes (in order of impact):**

| Fix | Impact | Effort |
|-----|--------|--------|
| 1. Add `OnPush` to all widget components | 60-80% fewer CD checks | Low |
| 2. Use `@defer` for below-fold widgets | Defer loading until visible | Low |
| 3. Parallelize API calls with `forkJoin` | Reduce loading time | Low |
| 4. Use signals instead of Observable + subscribe | Eliminate subscription overhead | Medium |
| 5. Virtual scrolling for data tables | Handle large datasets | Medium |
| 6. Lazy load widgets as separate chunks | Smaller initial bundle | Medium |

**Step 4: @defer (Angular 17+) — Game changer for dashboards:**
```html
<!-- Only load and render when the element enters the viewport -->
@defer (on viewport) {
  <app-sales-chart [data]="salesData()" />
} @placeholder {
  <div class="skeleton-chart"></div>
} @loading (minimum 500ms) {
  <app-loading-spinner />
}

@defer (on viewport) {
  <app-recent-orders />
} @placeholder {
  <div class="skeleton-table"></div>
}
```

`@defer` creates a separate chunk for each deferred component. When the placeholder scrolls into view, Angular loads and renders the component. Components below the fold never load if the user doesn't scroll.

---

## Question 65: Preventing Memory Leaks in Large App

### 🔹 What
*"Your app has 50+ components. After navigating back and forth, memory keeps growing. How do you find and fix the leak?"*

### 🔹 How — Diagnosis

**Step 1: Chrome DevTools → Memory tab**
- Take heap snapshot before navigating.
- Navigate to the leaking page and back.
- Take another snapshot.
- Compare snapshots → Look for objects that should have been garbage collected.

**Step 2: Look for these common leak sources:**

| Leak Source | Example | Fix |
|------------|---------|-----|
| Forgotten `.subscribe()` | `interval(1000).subscribe(...)` without cleanup | `takeUntilDestroyed()` |
| Event listeners | `document.addEventListener` without `removeEventListener` | `@HostListener` or `renderer.listen` with cleanup |
| `setInterval` | Polling that continues after component is destroyed | Store ref, clear in `ngOnDestroy` |
| WebSocket | Socket stays open after navigating away | Close in `ngOnDestroy` |
| Large cached data | Service caches 10MB of data that's never cleared | Add eviction strategy or use `WeakMap` |
| `BehaviorSubject` with large payload | Service emits arrays that grow over time | Clear subject on navigation or page refresh |

**Step 3: Prevention pattern:**
```typescript
@Component({ ... })
export class LiveDataComponent {
  private destroyRef = inject(DestroyRef);

  ngOnInit() {
    // All subscriptions auto-cleaned
    this.dataStream$.pipe(
      takeUntilDestroyed(this.destroyRef)
    ).subscribe(data => this.data.set(data));

    // Or use toSignal — no subscription management needed
    this.data = toSignal(this.dataStream$, { initialValue: [] });
  }
}
```

---

## Question 66: Designing Reusable Form Component Library

### 🔹 What
*"You need to build a reusable form input component that works with Reactive Forms and supports validation. How?"*

### 🔹 How — ControlValueAccessor

```typescript
@Component({
  selector: 'app-text-input',
  standalone: true,
  imports: [ReactiveFormsModule],
  providers: [{
    provide: NG_VALUE_ACCESSOR,
    useExisting: TextInputComponent,
    multi: true,
  }],
  template: `
    <div class="form-field" [class.error]="showError">
      <label>{{ label }}</label>
      <input
        [type]="type"
        [value]="value"
        [placeholder]="placeholder"
        (input)="onInputChange($event)"
        (blur)="onTouched()"
      />
      @if (showError) {
        <span class="error-text">{{ errorMessage }}</span>
      }
    </div>
  `
})
export class TextInputComponent implements ControlValueAccessor {
  @Input() label = '';
  @Input() type = 'text';
  @Input() placeholder = '';
  @Input() errorMessage = 'This field is invalid';

  value = '';
  showError = false;
  onChange: (value: string) => void = () => {};
  onTouched: () => void = () => {};

  writeValue(value: string) {
    this.value = value ?? '';
  }

  registerOnChange(fn: (value: string) => void) {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void) {
    this.onTouched = fn;
  }

  onInputChange(event: Event) {
    const value = (event.target as HTMLInputElement).value;
    this.value = value;
    this.onChange(value);
  }
}
```

```html
<!-- Usage — works with formControlName! -->
<app-text-input
  label="Customer Name"
  formControlName="customerName"
  errorMessage="Name is required"
/>
```

### 🔹 Why ControlValueAccessor
It's the bridge between Angular's form system and your custom component. Without it, `formControlName` can't communicate with your component.

---

## Question 67: Token Refresh in Interceptor

### 🔹 What
*"Your API uses JWT tokens. The access token expires in 15 minutes. The refresh token is valid for 7 days. How do you handle token refresh without logging the user out?"*

### 🔹 How

```typescript
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  // Skip token for auth endpoints
  if (req.url.includes('/auth/login') || req.url.includes('/auth/refresh')) {
    return next(req);
  }

  const token = auth.getAccessToken();
  const authReq = token
    ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } })
    : req;

  return next(authReq).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status === 401 && auth.getRefreshToken()) {
        // Token expired → refresh
        return auth.refreshAccessToken().pipe(
          switchMap(newToken => {
            // Retry original request with new token
            const retryReq = req.clone({
              setHeaders: { Authorization: `Bearer ${newToken}` }
            });
            return next(retryReq);
          }),
          catchError(refreshErr => {
            // Refresh also failed → logout
            auth.logout();
            router.navigate(['/login']);
            return throwError(() => refreshErr);
          })
        );
      }
      return throwError(() => error);
    })
  );
};
```

### 🔹 Edge Case — Multiple Concurrent 401s
If 5 requests fail with 401 simultaneously, you don't want 5 refresh calls. Use `shareReplay` to deduplicate:

```typescript
@Injectable({ providedIn: 'root' })
export class AuthService {
  private refreshInFlight$: Observable<string> | null = null;

  refreshAccessToken(): Observable<string> {
    if (!this.refreshInFlight$) {
      this.refreshInFlight$ = this.http.post<TokenResponse>(
        '/auth/refresh', { refreshToken: this.getRefreshToken() }
      ).pipe(
        map(res => {
          this.setTokens(res.accessToken, res.refreshToken);
          return res.accessToken;
        }),
        shareReplay(1),
        finalize(() => this.refreshInFlight$ = null) // Reset after completion
      );
    }
    return this.refreshInFlight$;
  }
}
```

---

## Question 68: Migrating Module-Based App to Standalone

### 🔹 What
*"You have a 2-year-old Angular 15 app with 12 NgModules. How do you migrate to standalone?"*

### 🔹 How — Incremental Strategy

```
 Phase 1: Prepare (1 day)
 ├── Update to Angular 19
 ├── Enable strictTemplates in tsconfig
 └── Fix all template type errors

 Phase 2: Leaf components first (1 week)
 ├── Start with shared components (they have no children importing them)
 ├── Add standalone: true
 ├── Move imports from module to component
 └── Remove from module declarations (but keep module alive)

 Phase 3: Feature components (2 weeks)
 ├── Convert feature components one at a time
 ├── Create standalone route files
 └── Use importProvidersFrom() for module-based providers

 Phase 4: Remove modules (1 day)
 ├── Delete empty NgModules
 ├── Migrate to standalone bootstrap
 └── Run ng generate @angular/core:standalone for any stragglers

 Phase 5: Cleanup (1 day)
 ├── Remove CommonModule imports (use new control flow)
 ├── Replace *ngIf/*ngFor with @if/@for
 └── Run migration schematics
```

### 🔹 Common Interview Traps

1. **"You must migrate all at once"** — No. Standalone and NgModule components coexist perfectly. Migrate incrementally.

---

## Question 69: Angular + .NET Integration Best Practices

### 🔹 What
*"You're a .NET backend developer building an Angular frontend. What patterns work best?"*

### 🔹 How — Integration Patterns

**API layer:**
```typescript
// Typed service matching .NET API contracts
@Injectable({ providedIn: 'root' })
export class OrderService {
  private http = inject(HttpClient);

  // Match .NET response shapes
  getOrders(params: OrderQuery): Observable<PagedResult<Order>> {
    return this.http.get<PagedResult<Order>>('/api/orders', {
      params: {
        page: params.page.toString(),
        pageSize: params.pageSize.toString(),
        sortBy: params.sortBy,
      }
    });
  }
}

// Shared types matching .NET DTOs
interface PagedResult<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}
```

**Error handling matching ProblemDetails:**
```typescript
// .NET returns ProblemDetails on errors
interface ProblemDetails {
  type: string;
  title: string;
  status: number;
  detail: string;
  errors?: Record<string, string[]>; // Validation errors
}

// Error interceptor
export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  return next(req).pipe(
    catchError((error: HttpErrorResponse) => {
      const problem = error.error as ProblemDetails;
      if (problem?.errors) {
        // Map .NET validation errors to Angular form errors
        console.error('Validation errors:', problem.errors);
      }
      return throwError(() => error);
    })
  );
};
```

**Dev proxy for CORS-free development:**
```json
// proxy.conf.json
{
  "/api/*": {
    "target": "https://localhost:5001",
    "secure": false,
    "changeOrigin": true
  }
}
```
```bash
ng serve --proxy-config proxy.conf.json
```

---

## Question 70: Debugging Unexpected Change Detection Loops

### 🔹 What
*"Your app is slow. Angular DevTools shows components being checked 50+ times per second. How do you debug?"*

### 🔹 How — Step by Step

**Step 1: Identify the source**
```typescript
// Add this to the suspect component
ngDoCheck() {
  console.log('CD check triggered for', this.constructor.name);
  console.trace(); // Stack trace shows WHO triggered it
}
```

**Step 2: Common causes:**

| Cause | Example | Fix |
|-------|---------|-----|
| Function call in template | `{{ getTotal() }}` | Use computed signal or pure pipe |
| setInterval inside Zone | `setInterval(() => ..., 100)` | `runOutsideAngular` |
| Observable emitting rapidly | `valueChanges` without debounce | `debounceTime(300)` |
| Animation library | Chart.js animation loop | Run outside Angular zone |
| Object creation in template | `[options]="{ key: value }"` | Create in component, reference in template |

**Step 3: The template function trap:**
```html
<!-- ❌ TERRIBLE — getTotal() runs on EVERY change detection cycle -->
<p>Total: {{ getTotal() }}</p>

<!-- ✅ FIX — use computed signal (runs only when dependencies change) -->
<p>Total: {{ total() }}</p>
```

```typescript
// ✅ Computed — memoized, only recalculates when orders change
total = computed(() =>
  this.orders().reduce((sum, o) => sum + o.amount, 0)
);
```

**Step 4: The object creation trap:**
```html
<!-- ❌ Creates new object on EVERY CD cycle → child sees new reference → re-renders -->
<app-chart [options]="{ color: 'blue', animate: true }"></app-chart>

<!-- ✅ Create once in component -->
<app-chart [options]="chartOptions"></app-chart>
```

```typescript
// ✅ Created once — same reference, no unnecessary re-renders
readonly chartOptions = { color: 'blue', animate: true };
```

### 🔹 Common Interview Traps

1. **"Functions in templates are fine for simple operations"** — Even `{{ something.length }}` is fine. The problem is expensive functions that trigger side effects or create new objects. Accessor reads are fine.
2. **"OnPush prevents all CD loops"** — OnPush reduces checks but can't prevent loops caused by `markForCheck()` being called in cycles.
